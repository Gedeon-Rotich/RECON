using System.Net;
using System.Linq;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using System.Net.Http.Json;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<CoordinatorConfig>();
builder.Services.AddSingleton(sp => NpgsqlDataSource.Create(sp.GetRequiredService<CoordinatorConfig>().Database));
builder.Services.AddHttpClient<EdgegapClient>();
builder.Services.AddHostedService<RecoveryWorker>();
var app = builder.Build();
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));

app.MapGet("/readyz", async (NpgsqlDataSource db, CancellationToken ct) =>
{
    try
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("SELECT 1", connection);
        await command.ExecuteScalarAsync(ct);
        return Results.Ok(new { status = "ready", database = "reachable" });
    }
    catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
    {
        return Results.Json(new { status = "not_ready", database = "unavailable" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapPost("/v1/matchmaking/reservations/{action}", async (
    string action, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.MatchmakingToken)) return Results.Unauthorized();
    var body = await JsonSerializer.DeserializeAsync<MatchmakingReservationRequest>(request.Body, jsonOptions, ct);
    if (body is null || !SafeId(body.environmentId) || !SafeId(body.hostPlayerId) ||
        !SafeId(body.partySessionId) || string.IsNullOrWhiteSpace(body.rosterCanonical) ||
        body.rosterCanonical.Length > 16384)
        return Results.BadRequest(new { error = "Invalid reservation identity or canonical roster." });
    body.rosterHash = Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(body.rosterCanonical))).ToLowerInvariant();

    await using var conn = await db.OpenConnectionAsync(ct);
    await using var tx = await conn.BeginTransactionAsync(ct);
    if (action == "status")
    {
        await using var statusRead = new NpgsqlCommand("""
            SELECT reservation_id, party_session_id, roster_hash, status, lease_token, ticket_id
            FROM recon_matchmaking_reservations
            WHERE environment_id=@e AND host_player_id=@h
              AND status IN ('reserved','creating','uncertain','created')
            FOR UPDATE
            """, conn, tx);
        statusRead.Parameters.AddWithValue("e", body.environmentId);
        statusRead.Parameters.AddWithValue("h", body.hostPlayerId);
        await using var statusReader = await statusRead.ExecuteReaderAsync(ct);
        if (!await statusReader.ReadAsync(ct))
        {
            await statusReader.CloseAsync();
            await tx.CommitAsync(ct);
            return Results.Ok(new { status = "none", reservationId = (Guid?)null, reservationToken = (string?)null, ticketId = (string?)null });
        }
        var statusParty = statusReader.GetString(1);
        var statusState = statusReader.GetString(3);
        var statusId = statusReader.GetGuid(0);
        var statusToken = statusReader.IsDBNull(4) ? null : statusReader.GetString(4);
        var statusTicket = statusReader.IsDBNull(5) ? null : statusReader.GetString(5);
        await statusReader.CloseAsync();
        if (statusParty != body.partySessionId)
            return Results.Conflict(new { error = "The active reservation belongs to a different party session." });
        await tx.CommitAsync(ct);
        return Results.Ok(new { reservationId = statusId, status = statusState,
            reservationToken = statusState == "reserved" ? statusToken : null, ticketId = statusTicket });
    }
    if (action == "reserve")
    {
        // Serialize reservations for this authenticated host. The Cloud Code service token
        // is never exposed to the client; Lobby membership/host checks happen before this call.
        await using (var hostLock = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", conn, tx))
        {
            hostLock.Parameters.AddWithValue("key", body.environmentId + ":" + body.hostPlayerId);
            await hostLock.ExecuteNonQueryAsync(ct);
        }
        await using (var read = new NpgsqlCommand("""
            SELECT reservation_id, party_session_id, roster_hash, status, lease_token,
                   lease_expires_at_utc, ticket_id
            FROM recon_matchmaking_reservations
            WHERE environment_id=@e AND host_player_id=@h
              AND status IN ('reserved','creating','uncertain','created')
            FOR UPDATE
            """, conn, tx))
        {
            read.Parameters.AddWithValue("e", body.environmentId);
            read.Parameters.AddWithValue("h", body.hostPlayerId);
            await using var reader = await read.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                var existingId = reader.GetGuid(0);
                var existingParty = reader.GetString(1);
                var existingHash = reader.GetString(2);
                var existingStatus = reader.GetString(3);
                var token = reader.IsDBNull(4) ? null : reader.GetString(4);
                var expires = reader.IsDBNull(5) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(5);
                var ticket = reader.IsDBNull(6) ? null : reader.GetString(6);
                await reader.CloseAsync();
                if (existingParty != body.partySessionId || existingHash != body.rosterHash)
                    return Results.Conflict(new { error = "This party leader already has an active reservation for a different party or roster." });
                if (existingStatus == "reserved" && expires <= DateTimeOffset.UtcNow)
                {
                    token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                    await using var renew = new NpgsqlCommand("""
                        UPDATE recon_matchmaking_reservations
                        SET lease_token=@t, lease_expires_at_utc=now()+interval '30 seconds', updated_at_utc=now()
                        WHERE reservation_id=@id AND status='reserved'
                        """, conn, tx);
                    renew.Parameters.AddWithValue("t", token);
                    renew.Parameters.AddWithValue("id", existingId);
                    await renew.ExecuteNonQueryAsync(ct);
                }
                await tx.CommitAsync(ct);
                return Results.Ok(new { reservationId = existingId, status = existingStatus,
                    reservationToken = existingStatus == "reserved" ? token : null, ticketId = ticket });
            }
        }

        await using (var insert = new NpgsqlCommand("""
            INSERT INTO recon_matchmaking_reservations
              (environment_id, host_player_id, party_session_id, roster_hash, status,
               lease_token, lease_expires_at_utc, created_at_utc, updated_at_utc)
            VALUES (@e,@h,@p,@r,'reserved',@t,now()+interval '30 seconds',now(),now())
            RETURNING reservation_id
            """, conn, tx))
        {
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            insert.Parameters.AddWithValue("e", body.environmentId);
            insert.Parameters.AddWithValue("h", body.hostPlayerId);
            insert.Parameters.AddWithValue("p", body.partySessionId);
            insert.Parameters.AddWithValue("r", body.rosterHash.ToLowerInvariant());
            insert.Parameters.AddWithValue("t", token);
            try
            {
                var id = (Guid)(await insert.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException("Reservation insert returned no ID."));
                await tx.CommitAsync(ct);
                return Results.Ok(new { reservationId = id, status = "reserved", reservationToken = token, ticketId = (string?)null });
            }
            catch (PostgresException ex) when (ex.SqlState == "23505")
            {
                return Results.Conflict(new { error = "An active party reservation already exists." });
            }
        }
    }

    if (body.reservationId == Guid.Empty)
        return Results.BadRequest(new { error = "Reservation ID is required." });
    if (action == "release")
    {
        if (string.IsNullOrWhiteSpace(body.ticketId))
            return Results.BadRequest(new { error = "The exact deleted Matchmaker ticket ID is required." });
        await using var releaseCreated = new NpgsqlCommand("""
            UPDATE recon_matchmaking_reservations SET status='released',
              updated_at_utc=now()
            WHERE reservation_id=@id AND environment_id=@e AND host_player_id=@h
              AND party_session_id=@p AND status='created' AND ticket_id=@ticket
            """, conn, tx);
        releaseCreated.Parameters.AddWithValue("id", body.reservationId);
        releaseCreated.Parameters.AddWithValue("e", body.environmentId);
        releaseCreated.Parameters.AddWithValue("h", body.hostPlayerId);
        releaseCreated.Parameters.AddWithValue("p", body.partySessionId);
        releaseCreated.Parameters.AddWithValue("ticket", body.ticketId);
        if (await releaseCreated.ExecuteNonQueryAsync(ct) != 1)
            return Results.Conflict(new { error = "Created reservation did not match the confirmed deleted ticket." });
        await tx.CommitAsync(ct);
        return Results.Ok(new { reservationId = body.reservationId, status = "released" });
    }
    if (string.IsNullOrWhiteSpace(body.reservationToken))
        return Results.BadRequest(new { error = "Reservation token is required." });

    string targetStatus = action switch
    {
        "begin" => "creating",
        "complete" => "created",
        "uncertain" => "uncertain",
        "reject" => "released",
        _ => ""
    };
    if (targetStatus.Length == 0) return Results.BadRequest(new { error = "Unsupported reservation action." });
    if (action == "complete" && string.IsNullOrWhiteSpace(body.ticketId))
        return Results.BadRequest(new { error = "A Matchmaker ticket ID is required." });

    var sql = action switch
    {
        "begin" => """
            UPDATE recon_matchmaking_reservations SET status='creating', updated_at_utc=now()
            WHERE reservation_id=@id AND environment_id=@e AND host_player_id=@h
              AND party_session_id=@p AND status='reserved' AND lease_token=@t
              AND lease_expires_at_utc > now()
            """,
        "complete" => """
            UPDATE recon_matchmaking_reservations SET status='created', ticket_id=@ticket,
              lease_token=NULL, lease_expires_at_utc=NULL, updated_at_utc=now()
            WHERE reservation_id=@id AND environment_id=@e AND host_player_id=@h
              AND party_session_id=@p AND status='creating' AND lease_token=@t
            """,
        "uncertain" => """
            UPDATE recon_matchmaking_reservations SET status='uncertain',
              lease_token=NULL, lease_expires_at_utc=NULL, updated_at_utc=now()
            WHERE reservation_id=@id AND environment_id=@e AND host_player_id=@h
              AND party_session_id=@p AND status='creating' AND lease_token=@t
            """,
        _ => """
            UPDATE recon_matchmaking_reservations SET status='released',
              lease_token=NULL, lease_expires_at_utc=NULL, updated_at_utc=now()
            WHERE reservation_id=@id AND environment_id=@e AND host_player_id=@h
              AND party_session_id=@p AND status IN ('reserved','creating') AND lease_token=@t
            """
    };
    await using var update = new NpgsqlCommand(sql, conn, tx);
    update.Parameters.AddWithValue("id", body.reservationId);
    update.Parameters.AddWithValue("e", body.environmentId);
    update.Parameters.AddWithValue("h", body.hostPlayerId);
    update.Parameters.AddWithValue("p", body.partySessionId);
    update.Parameters.AddWithValue("t", body.reservationToken);
    if (action == "complete") update.Parameters.AddWithValue("ticket", body.ticketId!);
    if (await update.ExecuteNonQueryAsync(ct) != 1)
        return Results.Conflict(new { error = "Reservation state or ownership changed; no transition was applied." });
    await tx.CommitAsync(ct);
    return Results.Ok(new { reservationId = body.reservationId, status = targetStatus,
        ticketId = action == "complete" ? body.ticketId : null });
});

app.MapPost("/v1/edgegap/allocations/{action}", async (
    string action, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.EdgegapJournalToken)) return Results.Unauthorized();
    var body = await JsonSerializer.DeserializeAsync<EdgegapAllocationJournalRequest>(request.Body, jsonOptions, ct);
    if (body is null || !SafeId(body.matchId) || string.IsNullOrWhiteSpace(body.rosterHash) || body.rosterHash.Length != 64 ||
        !body.rosterHash.All(Uri.IsHexDigit))
        return Results.BadRequest(new { error = "A valid match ID and SHA-256 roster hash are required." });

    await using var conn = await db.OpenConnectionAsync(ct);
    await using var tx = await conn.BeginTransactionAsync(ct);
    await using (var matchLock = new NpgsqlCommand(
        "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", conn, tx))
    {
        matchLock.Parameters.AddWithValue("key", "edgegap-allocation:" + body.matchId);
        await matchLock.ExecuteNonQueryAsync(ct);
    }

    if (action == "begin")
    {
        await using var read = new NpgsqlCommand("""
            SELECT roster_hash, status, provider_request_id
            FROM recon_edgegap_allocations WHERE match_id=@m FOR UPDATE
            """, conn, tx);
        read.Parameters.AddWithValue("m", body.matchId);
        await using var reader = await read.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            var hash = reader.GetString(0);
            var state = reader.GetString(1);
            var requestId = reader.IsDBNull(2) ? null : reader.GetString(2);
            await reader.CloseAsync();
            if (!string.Equals(hash, body.rosterHash, StringComparison.OrdinalIgnoreCase))
                return Results.Conflict(new { error = "This Matchmaker match ID is already journaled with a different roster." });
            await tx.CommitAsync(ct);
            if (state == "created" && !string.IsNullOrWhiteSpace(requestId))
                return Results.Ok(new { status = state, requestId, started = false });
            return Results.Conflict(new { status = state, error = "An allocation attempt already exists; do not create another Edgegap deployment." });
        }
        await reader.CloseAsync();
        await using var insert = new NpgsqlCommand("""
            INSERT INTO recon_edgegap_allocations
              (match_id, roster_hash, status, created_at_utc, updated_at_utc)
            VALUES (@m,@r,'creating',now(),now())
            """, conn, tx);
        insert.Parameters.AddWithValue("m", body.matchId);
        insert.Parameters.AddWithValue("r", body.rosterHash.ToLowerInvariant());
        await insert.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new { status = "creating", started = true, requestId = (string?)null });
    }

    if (action == "status")
    {
        await using var read = new NpgsqlCommand("""
            SELECT roster_hash, status, provider_request_id
            FROM recon_edgegap_allocations WHERE match_id=@m
            """, conn, tx);
        read.Parameters.AddWithValue("m", body.matchId);
        await using var reader = await read.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            await reader.CloseAsync();
            await tx.CommitAsync(ct);
            return Results.Ok(new { status = "none", requestId = (string?)null });
        }
        var hash = reader.GetString(0);
        var state = reader.GetString(1);
        var requestId = reader.IsDBNull(2) ? null : reader.GetString(2);
        await reader.CloseAsync();
        if (!string.Equals(hash, body.rosterHash, StringComparison.OrdinalIgnoreCase))
            return Results.Conflict(new { error = "Match ID roster hash does not match its allocation journal." });
        await tx.CommitAsync(ct);
        return Results.Ok(new { status = state, requestId });
    }

    if (action is not ("complete" or "uncertain" or "reject"))
        return Results.BadRequest(new { error = "Unsupported Edgegap allocation journal action." });
    if (action == "complete" && (string.IsNullOrWhiteSpace(body.providerRequestId) ||
        !SafeId(body.providerRequestId)))
        return Results.BadRequest(new { error = "A valid Edgegap request ID is required." });

    string target = action switch { "complete" => "created", "uncertain" => "uncertain", _ => "rejected" };
    await using var update = new NpgsqlCommand("""
        UPDATE recon_edgegap_allocations SET status=@s,
          provider_request_id=CASE WHEN @s='created' THEN @id ELSE provider_request_id END,
          updated_at_utc=now()
        WHERE match_id=@m AND roster_hash=@r AND status='creating'
        """, conn, tx);
    update.Parameters.AddWithValue("s", target);
    update.Parameters.AddWithValue("id", (object?)body.providerRequestId ?? DBNull.Value);
    update.Parameters.AddWithValue("m", body.matchId);
    update.Parameters.AddWithValue("r", body.rosterHash.ToLowerInvariant());
    if (await update.ExecuteNonQueryAsync(ct) != 1)
    {
        await using var verify = new NpgsqlCommand("""
            SELECT status, provider_request_id FROM recon_edgegap_allocations
            WHERE match_id=@m AND roster_hash=@r
            """, conn, tx);
        verify.Parameters.AddWithValue("m", body.matchId);
        verify.Parameters.AddWithValue("r", body.rosterHash.ToLowerInvariant());
        await using var reader = await verify.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            var state = reader.GetString(0);
            var requestId = reader.IsDBNull(1) ? null : reader.GetString(1);
            await reader.CloseAsync();
            if (action == "complete" && state == "created" && requestId == body.providerRequestId)
            {
                await tx.CommitAsync(ct);
                return Results.Ok(new { status = state, requestId });
            }
            return Results.Conflict(new { status = state, error = "Allocation journal state changed; no transition was applied." });
        }
        return Results.NotFound(new { error = "Allocation journal record was not found." });
    }
    await tx.CommitAsync(ct);
    return Results.Ok(new { status = target, requestId = action == "complete" ? body.providerRequestId : null });
});

app.MapGet("/v1/edgegap/allocations/reconciliation/pending", async (
    HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.EdgegapReconciliationToken)) return Results.Unauthorized();
    await using var conn = await db.OpenConnectionAsync(ct);
    await using var cmd = new NpgsqlCommand("""
        SELECT match_id, roster_hash, status, created_at_utc, updated_at_utc
        FROM recon_edgegap_allocations
        WHERE status IN ('creating','uncertain')
        ORDER BY created_at_utc
        LIMIT 100
        """, conn);
    var items = new List<object>();
    await using var reader = await cmd.ExecuteReaderAsync(ct);
    while (await reader.ReadAsync(ct))
        items.Add(new { matchId = reader.GetString(0), rosterHash = reader.GetString(1).Trim(),
            status = reader.GetString(2), createdAtUtc = reader.GetFieldValue<DateTimeOffset>(3),
            updatedAtUtc = reader.GetFieldValue<DateTimeOffset>(4) });
    return Results.Ok(items);
});

app.MapPost("/v1/edgegap/allocations/reconciliation/resolve", async (
    HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.EdgegapReconciliationToken)) return Results.Unauthorized();
    var body = await JsonSerializer.DeserializeAsync<EdgegapAllocationReconciliationRequest>(request.Body, jsonOptions, ct);
    if (body is null || !SafeId(body.matchId) || !SafeId(body.operatorId) ||
        string.IsNullOrWhiteSpace(body.rosterHash) || body.rosterHash.Length != 64 ||
        !body.rosterHash.All(Uri.IsHexDigit) ||
        string.IsNullOrWhiteSpace(body.evidenceReference) || body.evidenceReference.Length > 512 ||
        body.resolution is not ("deployment-found" or "no-deployment-confirmed"))
        return Results.BadRequest(new { error = "Invalid operator reconciliation request." });
    if (body.resolution == "deployment-found" &&
        (string.IsNullOrWhiteSpace(body.providerRequestId) || !SafeId(body.providerRequestId)))
        return Results.BadRequest(new { error = "A verified Edgegap request ID is required when a deployment was found." });
    if (body.resolution == "no-deployment-confirmed" && !string.IsNullOrWhiteSpace(body.providerRequestId))
        return Results.BadRequest(new { error = "Do not supply a provider request ID when no deployment was confirmed." });

    var target = body.resolution == "deployment-found" ? "created" : "rejected";
    await using var conn = await db.OpenConnectionAsync(ct);
    await using var tx = await conn.BeginTransactionAsync(ct);
    await using (var matchLock = new NpgsqlCommand(
        "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", conn, tx))
    {
        matchLock.Parameters.AddWithValue("key", "edgegap-allocation:" + body.matchId);
        await matchLock.ExecuteNonQueryAsync(ct);
    }
    await using var update = new NpgsqlCommand("""
        UPDATE recon_edgegap_allocations SET status=@s, provider_request_id=@id, updated_at_utc=now()
        WHERE match_id=@m AND roster_hash=@r AND status IN ('creating','uncertain')
        """, conn, tx);
    update.Parameters.AddWithValue("s", target);
    update.Parameters.AddWithValue("id", (object?)body.providerRequestId ?? DBNull.Value);
    update.Parameters.AddWithValue("m", body.matchId);
    update.Parameters.AddWithValue("r", body.rosterHash.ToLowerInvariant());
    if (await update.ExecuteNonQueryAsync(ct) != 1)
        return Results.Conflict(new { error = "Allocation is not pending or the match/roster identity does not match." });

    await using var audit = new NpgsqlCommand("""
        INSERT INTO recon_edgegap_allocation_audit
          (match_id, operator_id, resolution, provider_request_id, evidence_reference, created_at_utc)
        VALUES (@m,@o,@r,@id,@e,now())
        """, conn, tx);
    audit.Parameters.AddWithValue("m", body.matchId);
    audit.Parameters.AddWithValue("o", body.operatorId);
    audit.Parameters.AddWithValue("r", body.resolution);
    audit.Parameters.AddWithValue("id", (object?)body.providerRequestId ?? DBNull.Value);
    audit.Parameters.AddWithValue("e", body.evidenceReference);
    await audit.ExecuteNonQueryAsync(ct);
    await tx.CommitAsync(ct);
    return Results.Ok(new { matchId = body.matchId, status = target, requestId = body.providerRequestId });
});

app.MapGet("/v1/matchmaking/reservations/reconciliation/pending", async (
    HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.MatchmakingReconciliationToken)) return Results.Unauthorized();
    await using var conn = await db.OpenConnectionAsync(ct);
    await using var cmd = new NpgsqlCommand("""
        SELECT reservation_id, environment_id, host_player_id, party_session_id,
               status, created_at_utc, updated_at_utc
        FROM recon_matchmaking_reservations
        WHERE status IN ('creating','uncertain')
        ORDER BY created_at_utc
        LIMIT 100
        """, conn);
    var items = new List<object>();
    await using var reader = await cmd.ExecuteReaderAsync(ct);
    while (await reader.ReadAsync(ct))
        items.Add(new {
            reservationId = reader.GetGuid(0),
            environmentId = reader.GetString(1),
            hostPlayerId = reader.GetString(2),
            partySessionId = reader.GetString(3),
            status = reader.GetString(4),
            createdAtUtc = reader.GetFieldValue<DateTimeOffset>(5),
            updatedAtUtc = reader.GetFieldValue<DateTimeOffset>(6)
        });
    return Results.Ok(new { items, limit = 100 });
});

app.MapPost("/v1/matchmaking/reservations/reconciliation/resolve", async (
    HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.MatchmakingReconciliationToken)) return Results.Unauthorized();
    var body = await JsonSerializer.DeserializeAsync<MatchmakingReconciliationRequest>(request.Body, jsonOptions, ct);
    if (body is null || !SafeId(body.environmentId) || !SafeId(body.hostPlayerId) ||
        !SafeId(body.partySessionId) || body.reservationId == Guid.Empty ||
        !SafeId(body.operatorId) || string.IsNullOrWhiteSpace(body.evidenceReference) ||
        body.evidenceReference.Length > 512 ||
        (body.resolution != "ticket-found" && body.resolution != "no-ticket-confirmed") ||
        (body.resolution == "ticket-found" && (string.IsNullOrWhiteSpace(body.ticketId) || body.ticketId.Length > 256)) ||
        (body.resolution == "no-ticket-confirmed" && !string.IsNullOrWhiteSpace(body.ticketId)))
        return Results.BadRequest(new { error = "Invalid reconciliation request. Supply an operator ID, evidence reference and a valid resolution." });

    var targetStatus = body.resolution == "ticket-found" ? "created" : "released";
    await using var conn = await db.OpenConnectionAsync(ct);
    await using var tx = await conn.BeginTransactionAsync(ct);
    await using (var update = new NpgsqlCommand("""
        UPDATE recon_matchmaking_reservations
        SET status=@target, ticket_id=@ticket, lease_token=NULL,
            lease_expires_at_utc=NULL, updated_at_utc=now()
        WHERE reservation_id=@id AND environment_id=@e AND host_player_id=@h
          AND party_session_id=@p AND status IN ('creating','uncertain')
        """, conn, tx))
    {
        update.Parameters.AddWithValue("target", targetStatus);
        update.Parameters.AddWithValue("ticket", (object?)body.ticketId ?? DBNull.Value);
        update.Parameters.AddWithValue("id", body.reservationId);
        update.Parameters.AddWithValue("e", body.environmentId);
        update.Parameters.AddWithValue("h", body.hostPlayerId);
        update.Parameters.AddWithValue("p", body.partySessionId);
        if (await update.ExecuteNonQueryAsync(ct) != 1)
            return Results.Conflict(new { error = "Reservation not found, ownership mismatch, or it is no longer awaiting reconciliation." });
    }

    await using (var audit = new NpgsqlCommand("""
        INSERT INTO recon_matchmaking_reconciliation_audit
          (reservation_id, environment_id, host_player_id, party_session_id,
           operator_id, resolution, ticket_id, evidence_reference, created_at_utc)
        VALUES (@id,@e,@h,@p,@operator,@resolution,@ticket,@evidence,now())
        """, conn, tx))
    {
        audit.Parameters.AddWithValue("id", body.reservationId);
        audit.Parameters.AddWithValue("e", body.environmentId);
        audit.Parameters.AddWithValue("h", body.hostPlayerId);
        audit.Parameters.AddWithValue("p", body.partySessionId);
        audit.Parameters.AddWithValue("operator", body.operatorId);
        audit.Parameters.AddWithValue("resolution", body.resolution);
        audit.Parameters.AddWithValue("ticket", (object?)body.ticketId ?? DBNull.Value);
        audit.Parameters.AddWithValue("evidence", body.evidenceReference);
        await audit.ExecuteNonQueryAsync(ct);
    }
    await tx.CommitAsync(ct);
    return Results.Ok(new { reservationId = body.reservationId, status = targetStatus,
        ticketId = body.ticketId, audited = true });
});

app.MapPost("/v1/matches/{matchId}/server/heartbeat", async (
    string matchId, HttpRequest request, NpgsqlDataSource db, EdgegapClient edgegap,
    CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.ServerToken)) return Results.Unauthorized();
    var body = await JsonSerializer.DeserializeAsync<Heartbeat>(request.Body, jsonOptions, ct);
    if (body is null || !SafeId(matchId) || body.matchId != matchId ||
        string.IsNullOrWhiteSpace(body.environmentId) ||
        !string.Equals(request.Query["environmentId"], body.environmentId, StringComparison.Ordinal) ||
        string.IsNullOrWhiteSpace(body.serverInstanceId) ||
        body.serverGeneration < 1 || body.externalUdpPort is < 1 or > 65535 ||
        !IPAddress.TryParse(body.publicIp, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        return Results.BadRequest(new { error = "Invalid heartbeat identity or endpoint." });

    var instanceHeader = request.Headers["X-RECON-Server-Instance"].ToString();
    var generationHeader = request.Headers["X-RECON-Server-Generation"].ToString();
    if (instanceHeader != body.serverInstanceId ||
        !int.TryParse(generationHeader, out var headerGeneration) ||
        headerGeneration != body.serverGeneration)
        return Results.Unauthorized();

    if (body.sentAtUnixSeconds < DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 30 ||
        body.sentAtUnixSeconds > DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 30)
        return Results.BadRequest(new { error = "Heartbeat timestamp is outside the accepted clock-skew window." });

    await using var conn = await db.OpenConnectionAsync(ct);
    await using var tx = await conn.BeginTransactionAsync(ct);
    var row = await ReadMatchAsync(conn, tx, matchId, body.environmentId, ct);
    var now = DateTimeOffset.UtcNow;
    ProviderDeployment? deployment = null;
    string? oldInstanceToStop = null;

    bool isFirstGeneration = row is null;
    bool isPendingReplacement = row is not null &&
        row.PendingGeneration == body.serverGeneration && row.PendingInstanceId == body.serverInstanceId;
    if (isFirstGeneration || isPendingReplacement)
    {
        try { deployment = await edgegap.GetDeploymentAsync(body.serverInstanceId, ct); }
        catch { return Results.StatusCode(503); }
        if (deployment is null || deployment.App != config.EdgegapApplication ||
            deployment.Version != config.EdgegapVersion ||
            deployment.PublicIp != body.publicIp || deployment.ExternalPort != body.externalUdpPort ||
            !deployment.Ready)
            return Results.Conflict(new { error = "Heartbeat endpoint does not match a ready Edgegap deployment." });
    }

    if (row is null)
    {
        if (body.serverGeneration != 1) return Results.Conflict(new { error = "First server generation must be 1." });
        await using var insert = new NpgsqlCommand("""
            INSERT INTO recon_matches
            (match_id, environment_id, state, active_generation, active_instance_id,
             edgegap_request_id, public_ip, external_port, last_heartbeat_utc,
             latitude, longitude, updated_at_utc)
            VALUES (@m,@e,'active',@g,@i,@i,@ip,@p,@h,@lat,@lon,@h)
            """, conn, tx);
        AddMatchParams(insert, matchId, body.environmentId, body.serverGeneration,
            body.serverInstanceId, body.publicIp, body.externalUdpPort, now, deployment!.Latitude, deployment.Longitude);
        await insert.ExecuteNonQueryAsync(ct);
    }
    else if (row.State == "closed")
        return Results.Conflict(new { error = "Match is closed." });
    else if (isPendingReplacement)
    {
        oldInstanceToStop = row.ActiveInstanceId;
        await using var promote = new NpgsqlCommand("""
            UPDATE recon_matches SET state='active', active_generation=@g, active_instance_id=@i,
              edgegap_request_id=@i, public_ip=@ip, external_port=@p, last_heartbeat_utc=@h,
              latitude=@lat, longitude=@lon, pending_generation=NULL, pending_instance_id=NULL, edgegap_pending_request_id=NULL,
              recovery_started_at_utc=NULL, allocation_attempts=0, updated_at_utc=@h
            WHERE match_id=@m AND environment_id=@e AND pending_generation=@g AND pending_instance_id=@i
            """, conn, tx);
        AddMatchParams(promote, matchId, body.environmentId, body.serverGeneration,
            body.serverInstanceId, body.publicIp, body.externalUdpPort, now, deployment!.Latitude, deployment.Longitude);
        if (await promote.ExecuteNonQueryAsync(ct) != 1)
            return Results.Conflict(new { error = "Replacement generation was not promoted." });
    }
    else if (row.ActiveGeneration == body.serverGeneration &&
             row.ActiveInstanceId == body.serverInstanceId &&
             row.PublicIp == body.publicIp && row.ExternalPort == body.externalUdpPort)
    {
        await using var update = new NpgsqlCommand("""
            UPDATE recon_matches SET last_heartbeat_utc=@h, public_ip=@ip, external_port=@p,
              latitude=@lat, longitude=@lon, updated_at_utc=@h
            WHERE match_id=@m AND environment_id=@e AND active_generation=@g AND active_instance_id=@i AND state='active'
            """, conn, tx);
        AddMatchParams(update, matchId, body.environmentId, body.serverGeneration,
            body.serverInstanceId, body.publicIp, body.externalUdpPort, now, row.Latitude, row.Longitude);
        await update.ExecuteNonQueryAsync(ct);
    }
    else
        return Results.Conflict(new { error = "This server generation has been fenced." });

    await tx.CommitAsync(ct);
    if (!string.IsNullOrWhiteSpace(oldInstanceToStop))
    {
        try { await edgegap.StopDeploymentAsync(oldInstanceToStop, ct); }
        catch
        {
            await EdgegapStopQueue.EnqueueAsync(db, oldInstanceToStop, matchId, body.environmentId,
                "server-aborted", ct);
        }
    }
    return Results.Ok(new { accepted = true, serverGeneration = body.serverGeneration });
});


app.MapPost("/v1/matches/{matchId}/complete", async (
    string matchId, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.ServerToken)) return Results.Unauthorized();
    var body = await JsonSerializer.DeserializeAsync<MatchCompletionRequest>(request.Body, jsonOptions, ct);
    if (body is null || !SafeId(matchId) || body.matchId != matchId ||
        !SafeId(body.environmentId) ||
        !string.Equals(request.Query["environmentId"], body.environmentId, StringComparison.Ordinal) ||
        !TryServerIdentity(request, out var instance, out var generation) ||
        body.serverInstanceId != instance || body.serverGeneration != generation ||
        body.matchSequence < 0 || body.winnerNetworkId < 0 ||
        body.alivePlayers < 0 || body.alivePlayers > 100 ||
        body.participantsAtStart < 0 || body.participantsAtStart > 100 ||
        body.sentAtUnixSeconds < DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60 ||
        body.sentAtUnixSeconds > DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60)
        return Results.BadRequest(new { error = "Invalid match completion identity or result." });

    await using var conn = await db.OpenConnectionAsync(ct);
    await using var tx = await conn.BeginTransactionAsync(ct);
    await using (var matchLock = new NpgsqlCommand(
        "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", conn, tx))
    {
        matchLock.Parameters.AddWithValue("key", body.environmentId + ":" + matchId);
        await matchLock.ExecuteNonQueryAsync(ct);
    }

    await using (var existing = new NpgsqlCommand("""
        SELECT server_instance_id, server_generation, match_sequence, winner_network_id,
               alive_players, participants_at_start
        FROM recon_match_results WHERE match_id=@m AND environment_id=@e
        """, conn, tx))
    {
        existing.Parameters.AddWithValue("m", matchId);
        existing.Parameters.AddWithValue("e", body.environmentId);
        await using var reader = await existing.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            bool same = reader.GetString(0) == instance && reader.GetInt32(1) == generation &&
                reader.GetInt32(2) == body.matchSequence && reader.GetInt32(3) == body.winnerNetworkId &&
                reader.GetInt32(4) == body.alivePlayers && reader.GetInt32(5) == body.participantsAtStart;
            await reader.CloseAsync();
            if (!same) return Results.Conflict(new { error = "A different completion result is already recorded for this match." });
            await tx.CommitAsync(ct);
            return Results.Ok(new { accepted = true, alreadyCompleted = true });
        }
    }

    var row = await ReadMatchAsync(conn, tx, matchId, body.environmentId, ct, true);
    if (row is null || (row.State != "active" && row.State != "recovering") ||
        row.ActiveGeneration != generation || row.ActiveInstanceId != instance)
        return Results.Conflict(new { error = "This server instance is not the current authoritative match generation." });

    // Require a complete participant batch before closing a non-empty match.
    // Pre-match aborts with zero participants do not receive progression.
    if (body.participantsAtStart > 0)
    {
        await using var participantGate = new NpgsqlCommand("""
            SELECT COUNT(p.player_id), b.participants_at_start, b.match_sequence, b.alive_players
            FROM recon_match_participant_batches b
            LEFT JOIN recon_match_participant_results p
              ON p.match_id=b.match_id AND p.environment_id=b.environment_id
            WHERE b.match_id=@m AND b.environment_id=@e
              AND b.server_instance_id=@i AND b.server_generation=@g
            GROUP BY b.participants_at_start, b.match_sequence, b.alive_players
            """, conn, tx);
        participantGate.Parameters.AddWithValue("m", matchId);
        participantGate.Parameters.AddWithValue("e", body.environmentId);
        participantGate.Parameters.AddWithValue("i", instance);
        participantGate.Parameters.AddWithValue("g", generation);
        await using var gateReader = await participantGate.ExecuteReaderAsync(ct);
        bool validBatch = await gateReader.ReadAsync(ct) &&
            gateReader.GetInt64(0) == body.participantsAtStart &&
            gateReader.GetInt32(1) == body.participantsAtStart &&
            gateReader.GetInt32(2) == body.matchSequence &&
            gateReader.GetInt32(3) == body.alivePlayers;
        await gateReader.CloseAsync();
        if (!validBatch)
            return Results.Conflict(new { error = "The authoritative participant batch is missing or does not match this completion report." });
    }

    await using (var result = new NpgsqlCommand("""
        INSERT INTO recon_match_results
          (match_id, environment_id, server_instance_id, server_generation, match_sequence,
           winner_network_id, alive_players, participants_at_start, completed_at_utc)
        VALUES (@m,@e,@i,@g,@s,@w,@a,@p,now())
        """, conn, tx))
    {
        result.Parameters.AddWithValue("m", matchId);
        result.Parameters.AddWithValue("e", body.environmentId);
        result.Parameters.AddWithValue("i", instance);
        result.Parameters.AddWithValue("g", generation);
        result.Parameters.AddWithValue("s", body.matchSequence);
        result.Parameters.AddWithValue("w", body.winnerNetworkId);
        result.Parameters.AddWithValue("a", body.alivePlayers);
        result.Parameters.AddWithValue("p", body.participantsAtStart);
        await result.ExecuteNonQueryAsync(ct);
    }

    int progressionAwardsApplied = 0;
    if (body.participantsAtStart > 0)
        progressionAwardsApplied = await AwardMatchProgressionAsync(conn, tx, matchId, body.environmentId, ct);

    var deployments = new[] { row.ActiveInstanceId, row.PendingInstanceId }
        .Where(value => !string.IsNullOrWhiteSpace(value) && value != "allocating")
        .Distinct(StringComparer.Ordinal);
    foreach (var deployment in deployments)
    {
        await using var enqueue = new NpgsqlCommand("""
            INSERT INTO recon_edgegap_stop_queue
              (deployment_id, match_id, environment_id, reason, status, attempts, created_at_utc, updated_at_utc)
            VALUES (@d,@m,@e,'match-completed','pending',0,now(),now())
            ON CONFLICT (deployment_id) DO NOTHING
            """, conn, tx);
        enqueue.Parameters.AddWithValue("d", deployment!);
        enqueue.Parameters.AddWithValue("m", matchId);
        enqueue.Parameters.AddWithValue("e", body.environmentId);
        await enqueue.ExecuteNonQueryAsync(ct);
    }

    await using (var close = new NpgsqlCommand("""
        UPDATE recon_matches SET state='closed', pending_generation=NULL, pending_instance_id=NULL,
          edgegap_pending_request_id=NULL, updated_at_utc=now()
        WHERE match_id=@m AND environment_id=@e AND active_generation=@g AND active_instance_id=@i
          AND state IN ('active','recovering')
        """, conn, tx))
    {
        close.Parameters.AddWithValue("m", matchId);
        close.Parameters.AddWithValue("e", body.environmentId);
        close.Parameters.AddWithValue("g", generation);
        close.Parameters.AddWithValue("i", instance);
        if (await close.ExecuteNonQueryAsync(ct) != 1)
            return Results.Conflict(new { error = "Match state changed before completion could be committed." });
    }
    await using (var clear = new NpgsqlCommand(
        "DELETE FROM recon_checkpoints WHERE match_id=@m AND environment_id=@e", conn, tx))
    {
        clear.Parameters.AddWithValue("m", matchId);
        clear.Parameters.AddWithValue("e", body.environmentId);
        await clear.ExecuteNonQueryAsync(ct);
    }
    await tx.CommitAsync(ct);
    return Results.Ok(new { accepted = true, alreadyCompleted = false, cleanupQueued = true, progressionAwardsApplied });
});


app.MapPost("/v1/matches/{matchId}/participants", async (
    string matchId, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.ServerToken)) return Results.Unauthorized();
    var body = await JsonSerializer.DeserializeAsync<MatchParticipantBatchRequest>(request.Body, jsonOptions, ct);
    if (body is null || !SafeId(matchId) || body.matchId != matchId ||
        !SafeId(body.environmentId) ||
        !string.Equals(request.Query["environmentId"], body.environmentId, StringComparison.Ordinal) ||
        !TryServerIdentity(request, out var instance, out var generation) ||
        body.serverInstanceId != instance || body.serverGeneration != generation ||
        body.matchSequence < 0 || body.alivePlayers < 0 || body.alivePlayers > 100 ||
        body.participantsAtStart is < 1 or > 100 ||
        body.sentAtUnixSeconds < DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 300 ||
        body.sentAtUnixSeconds > DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60 ||
        body.participants is null || body.participants.Count != body.participantsAtStart ||
        body.participants.Count is < 1 or > 100)
        return Results.BadRequest(new { error = "Invalid participant batch identity, timestamp or roster size." });

    if (body.participants.Any(p => p is null))
        return Results.BadRequest(new { error = "Participant rows cannot be null." });
    var ordered = body.participants.OrderBy(p => p.playerId, StringComparer.Ordinal).ToArray();
    if (ordered.Any(p => !SafeId(p.playerId) || p.squadId < 0 || p.squadId > 100 ||
        p.networkId < 0 || p.kills < 0 || p.kills > 100 ||
        !double.IsFinite(p.damageDealt) || p.damageDealt < 0 || p.damageDealt > 100000000 ||
        !double.IsFinite(p.damageReceived) || p.damageReceived < 0 || p.damageReceived > 100000000 ||
        p.eliminationSequence < 0 || p.placement < 1 || p.placement > body.participantsAtStart ||
        (p.wasEliminated && p.eliminationSequence < 1) || (!p.wasEliminated && p.eliminationSequence != 0) ||
        (p.isWinner && p.placement != 1)) ||
        ordered.Select(p => p.playerId).Distinct(StringComparer.Ordinal).Count() != ordered.Length ||
        ordered.Where(p => p.networkId > 0).Select(p => p.networkId).Distinct().Count() != ordered.Count(p => p.networkId > 0))
        return Results.BadRequest(new { error = "Participant identities must be unique and all statistics must be within server limits." });

    var winners = ordered.Where(p => p.isWinner).ToArray();
    string? winnerPlayerId = string.IsNullOrWhiteSpace(body.winnerUnityPlayerId) ? null : body.winnerUnityPlayerId;
    if ((winnerPlayerId is null && winners.Length != 0) ||
        (winnerPlayerId is not null && (winners.Length != 1 || winners[0].playerId != winnerPlayerId)))
        return Results.BadRequest(new { error = "Winner identity must map to exactly one participant record." });
    if (winnerPlayerId is not null && !SafeId(winnerPlayerId))
        return Results.BadRequest(new { error = "Winner player identity is invalid." });

    var rankingGroups = ordered.GroupBy(p => p.squadId > 0 ? "squad:" + p.squadId : "player:" + p.playerId).ToArray();
    if (rankingGroups.Any(group => group.Select(p => p.placement).Distinct().Count() != 1) ||
        rankingGroups.Select(group => group.First().placement).Distinct().Count() != rankingGroups.Length ||
        !rankingGroups.Select(group => group.First().placement).OrderBy(value => value)
            .SequenceEqual(Enumerable.Range(1, rankingGroups.Length)))
        return Results.BadRequest(new { error = "Squad placements must be shared and form a contiguous server-ranked order." });

    var canonical = JsonSerializer.Serialize(new
    {
        body.matchSequence, winnerPlayerId, body.alivePlayers, body.participantsAtStart,
        participants = ordered
    }, jsonOptions);
    var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();

    await using var conn = await db.OpenConnectionAsync(ct);
    await using var tx = await conn.BeginTransactionAsync(ct);
    await using (var matchLock = new NpgsqlCommand(
        "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", conn, tx))
    {
        matchLock.Parameters.AddWithValue("key", body.environmentId + ":" + matchId);
        await matchLock.ExecuteNonQueryAsync(ct);
    }

    await using (var existing = new NpgsqlCommand("""
        SELECT server_instance_id, server_generation, payload_sha256
        FROM recon_match_participant_batches WHERE match_id=@m AND environment_id=@e
        """, conn, tx))
    {
        existing.Parameters.AddWithValue("m", matchId);
        existing.Parameters.AddWithValue("e", body.environmentId);
        await using var reader = await existing.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            bool same = reader.GetString(0) == instance && reader.GetInt32(1) == generation &&
                reader.GetString(2) == payloadHash;
            await reader.CloseAsync();
            if (!same) return Results.Conflict(new { error = "A different participant result batch is already recorded for this match." });
            await tx.CommitAsync(ct);
            return Results.Ok(new { accepted = true, alreadySubmitted = true });
        }
    }

    var match = await ReadMatchAsync(conn, tx, matchId, body.environmentId, ct, true);
    if (match is null || match.State != "active" ||
        match.ActiveGeneration != generation || match.ActiveInstanceId != instance)
        return Results.Conflict(new { error = "Only the current authoritative server generation may submit participant results." });

    await using (var batch = new NpgsqlCommand("""
        INSERT INTO recon_match_participant_batches
          (match_id, environment_id, server_instance_id, server_generation, match_sequence,
           winner_player_id, alive_players, participants_at_start, payload_sha256, submitted_at_utc)
        VALUES (@m,@e,@i,@g,@s,@w,@a,@p,@h,now())
        """, conn, tx))
    {
        batch.Parameters.AddWithValue("m", matchId);
        batch.Parameters.AddWithValue("e", body.environmentId);
        batch.Parameters.AddWithValue("i", instance);
        batch.Parameters.AddWithValue("g", generation);
        batch.Parameters.AddWithValue("s", body.matchSequence);
        batch.Parameters.AddWithValue("w", (object?)winnerPlayerId ?? DBNull.Value);
        batch.Parameters.AddWithValue("a", body.alivePlayers);
        batch.Parameters.AddWithValue("p", body.participantsAtStart);
        batch.Parameters.AddWithValue("h", payloadHash);
        await batch.ExecuteNonQueryAsync(ct);
    }

    foreach (var participant in ordered)
    {
        await using var insert = new NpgsqlCommand("""
            INSERT INTO recon_match_participant_results
              (match_id, environment_id, player_id, squad_id, network_id, kills,
               damage_dealt, damage_received, elimination_sequence, was_eliminated,
               was_connected, is_winner, placement)
            VALUES (@m,@e,@player,@squad,@network,@kills,@dealt,@received,@sequence,
                    @eliminated,@connected,@winner,@placement)
            """, conn, tx);
        insert.Parameters.AddWithValue("m", matchId);
        insert.Parameters.AddWithValue("e", body.environmentId);
        insert.Parameters.AddWithValue("player", participant.playerId);
        insert.Parameters.AddWithValue("squad", participant.squadId);
        insert.Parameters.AddWithValue("network", participant.networkId);
        insert.Parameters.AddWithValue("kills", participant.kills);
        insert.Parameters.AddWithValue("dealt", participant.damageDealt);
        insert.Parameters.AddWithValue("received", participant.damageReceived);
        insert.Parameters.AddWithValue("sequence", participant.eliminationSequence);
        insert.Parameters.AddWithValue("eliminated", participant.wasEliminated);
        insert.Parameters.AddWithValue("connected", participant.wasConnected);
        insert.Parameters.AddWithValue("winner", participant.isWinner);
        insert.Parameters.AddWithValue("placement", participant.placement);
        await insert.ExecuteNonQueryAsync(ct);
    }

    await tx.CommitAsync(ct);
    return Results.Ok(new { accepted = true, alreadySubmitted = false, participantCount = ordered.Length });
});


app.MapGet("/v1/profiles/{playerId}", async (
    string playerId, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.LookupToken)) return Results.Unauthorized();
    if (!SafeId(playerId)) return Results.BadRequest(new { error = "Invalid player identity." });
    await using var conn = await db.OpenConnectionAsync(ct);
    await using var query = new NpgsqlCommand("""
        SELECT profile.username, profile.created_at_utc, profile.updated_at_utc,
               COALESCE(progression.total_xp,0), COALESCE(progression.account_level,1)
        FROM (SELECT @player::text AS player_id) requested
        LEFT JOIN recon_player_profiles profile ON profile.player_id=requested.player_id
        LEFT JOIN recon_player_progression progression ON progression.player_id=requested.player_id
        """, conn);
    query.Parameters.AddWithValue("player", playerId);
    await using var reader = await query.ExecuteReaderAsync(ct);
    if (!await reader.ReadAsync(ct))
        return Results.Problem("Account progression could not be loaded.");
    bool hasCallsign = !reader.IsDBNull(0);
    long totalXp = reader.GetInt64(3);
    int accountLevel = reader.GetInt32(4);
    long levelFloor = XpThresholdForLevel(accountLevel);
    long nextLevelFloor = accountLevel >= 100 ? levelFloor : XpThresholdForLevel(accountLevel + 1);
    return Results.Ok(new {
        exists = hasCallsign, playerId, username = hasCallsign ? reader.GetString(0) : null,
        createdAtUnixSeconds = hasCallsign ? reader.GetFieldValue<DateTimeOffset>(1).ToUnixTimeSeconds() : 0L,
        updatedAtUnixSeconds = hasCallsign ? reader.GetFieldValue<DateTimeOffset>(2).ToUnixTimeSeconds() : 0L,
        totalXp, accountLevel, xpIntoLevel = totalXp - levelFloor,
        xpForNextLevel = accountLevel >= 100 ? 0L : nextLevelFloor - levelFloor
    });
});

app.MapGet("/v1/profiles/{playerId}/achievements",async(string playerId,HttpRequest request,NpgsqlDataSource db,CoordinatorConfig config,CancellationToken ct)=>{
 if(!Auth(request,config.LookupToken))return Results.Unauthorized();if(!SafeId(playerId))return Results.BadRequest(new{error="Invalid player identity."});
 await using var conn=await db.OpenConnectionAsync(ct);long matches,wins,kills;double damage;
 await using(var q=new NpgsqlCommand("SELECT COALESCE(matches_played,0),COALESCE(victories,0),COALESCE(total_kills,0),COALESCE(total_damage_dealt,0) FROM (SELECT @p::text player_id) requested LEFT JOIN recon_player_career_stats c ON c.player_id=requested.player_id",conn)){
 q.Parameters.AddWithValue("p",playerId);await using var r=await q.ExecuteReaderAsync(ct);if(!await r.ReadAsync(ct))return Results.Problem("Career statistics unavailable.");
 matches=r.GetInt64(0);wins=r.GetInt64(1);kills=r.GetInt64(2);damage=r.GetDouble(3);}
 var medals=new List<object>();
 await using(var q=new NpgsqlCommand("""
 WITH catalog(code,title,description,b,s,g) AS (VALUES
 ('combat_veteran','Combat Veteran','Complete matches and build your career.',1::bigint,10::bigint,50::bigint),
 ('confirmed_eliminations','Confirmed Eliminations','Earn eliminations across completed matches.',10::bigint,100::bigint,500::bigint),
 ('battle_champion','Battle Champion','Win matches against other operators.',1::bigint,5::bigint,25::bigint),
 ('damage_dealer','Damage Dealer','Deal damage across completed matches.',1000::bigint,10000::bigint,50000::bigint))
 SELECT c.code,c.title,c.description,COALESCE(a.highest_tier,0),COALESCE(a.progress,0),
 CASE COALESCE(a.highest_tier,0) WHEN 0 THEN c.b WHEN 1 THEN c.s WHEN 2 THEN c.g ELSE 0 END,a.unlocked_at_utc
 FROM catalog c LEFT JOIN recon_player_achievements a ON a.player_id=@p AND a.achievement_code=c.code ORDER BY c.code
 """,conn)){q.Parameters.AddWithValue("p",playerId);await using var r=await q.ExecuteReaderAsync(ct);
 while(await r.ReadAsync(ct))medals.Add(new{code=r.GetString(0),title=r.GetString(1),description=r.GetString(2),highestTier=r.GetInt32(3),progress=r.GetInt64(4),nextTarget=r.GetInt64(5),unlockedAtUnixSeconds=r.IsDBNull(6)?0L:r.GetFieldValue<DateTimeOffset>(6).ToUnixTimeSeconds()});}
 return Results.Ok(new{playerId,matchesPlayed=matches,victories=wins,winRate=matches>0?(double)wins/matches*100:0,totalKills=kills,totalDamageDealt=damage,achievements=medals});
});
app.MapGet("/v1/profiles/{playerId}/cosmetics",async(string playerId,HttpRequest request,NpgsqlDataSource db,CoordinatorConfig config,CancellationToken ct)=>{
 if(!Auth(request,config.LookupToken))return Results.Unauthorized();if(!SafeId(playerId))return Results.BadRequest(new{error="Invalid player identity."});
 await using var conn=await db.OpenConnectionAsync(ct);
 await using(var grant=new NpgsqlCommand("""
 INSERT INTO recon_player_cosmetics(player_id,item_id,grant_source,granted_at_utc)
 SELECT @p,item_id,'account-level',now() FROM recon_cosmetic_catalog
 WHERE enabled AND required_level<=COALESCE((SELECT account_level FROM recon_player_progression WHERE player_id=@p),1)
 ON CONFLICT(player_id,item_id) DO NOTHING
 """,conn)){grant.Parameters.AddWithValue("p",playerId);await grant.ExecuteNonQueryAsync(ct);}
 var items=new List<object>();
 await using(var q=new NpgsqlCommand("""
 SELECT c.item_id,c.slot,c.display_name,c.description,c.rarity,c.required_level,c.asset_key,(o.item_id IS NOT NULL),(e.item_id IS NOT NULL)
 FROM recon_cosmetic_catalog c LEFT JOIN recon_player_cosmetics o ON o.player_id=@p AND o.item_id=c.item_id
 LEFT JOIN recon_player_equipped_cosmetics e ON e.player_id=@p AND e.item_id=c.item_id
 WHERE c.enabled ORDER BY c.required_level,c.slot,c.item_id
 """,conn)){q.Parameters.AddWithValue("p",playerId);await using var r=await q.ExecuteReaderAsync(ct);
 while(await r.ReadAsync(ct))items.Add(new{itemId=r.GetString(0),slot=r.GetString(1),displayName=r.GetString(2),description=r.GetString(3),rarity=r.GetString(4),requiredLevel=r.GetInt32(5),assetKey=r.GetString(6),owned=r.GetBoolean(7),equipped=r.GetBoolean(8)});}
 return Results.Ok(new{playerId,items});
});
app.MapPost("/v1/profiles/{playerId}/cosmetics/{itemId}/equip",async(string playerId,string itemId,HttpRequest request,NpgsqlDataSource db,CoordinatorConfig config,CancellationToken ct)=>{
 if(!Auth(request,config.LookupToken))return Results.Unauthorized();if(!SafeId(playerId)||!SafeId(itemId))return Results.BadRequest(new{error="Invalid player or cosmetic identity."});
 await using var conn=await db.OpenConnectionAsync(ct);
 await using var q=new NpgsqlCommand("""
 INSERT INTO recon_player_equipped_cosmetics(player_id,slot,item_id,equipped_at_utc)
 SELECT @p,c.slot,c.item_id,now() FROM recon_cosmetic_catalog c JOIN recon_player_cosmetics o ON o.item_id=c.item_id AND o.player_id=@p
 WHERE c.item_id=@item AND c.enabled ON CONFLICT(player_id,slot) DO UPDATE SET item_id=EXCLUDED.item_id,equipped_at_utc=now()
 RETURNING slot,item_id
 """,conn);q.Parameters.AddWithValue("p",playerId);q.Parameters.AddWithValue("item",itemId);
 await using var r=await q.ExecuteReaderAsync(ct);if(!await r.ReadAsync(ct))return Results.Conflict(new{error="Cosmetic is not owned or unavailable."});
 return Results.Ok(new{equipped=true,playerId,slot=r.GetString(0),itemId=r.GetString(1)});
});

app.MapPost("/v1/matches/{matchId}/cosmetic-loadouts", async (
 string matchId,HttpRequest request,NpgsqlDataSource db,CoordinatorConfig config,CancellationToken ct)=>{
 if(!Auth(request,config.ServerToken))return Results.Unauthorized();
 var body=await JsonSerializer.DeserializeAsync<CosmeticLoadoutRequest>(request.Body,jsonOptions,ct);
 string environmentId=request.Query["environmentId"].ToString();
 if(!SafeId(matchId)||!SafeId(environmentId)||body?.playerIds is null||body.playerIds.Length<1||body.playerIds.Length>100||
 body.playerIds.Any(id=>!SafeId(id))||body.playerIds.Distinct(StringComparer.Ordinal).Count()!=body.playerIds.Length||
 !TryServerIdentity(request,out var instanceId,out var generation))return Results.BadRequest(new{error="Invalid match, server or roster identity."});
 await using var conn=await db.OpenConnectionAsync(ct);
 var match=await ReadMatchAsync(conn,null,matchId,environmentId,ct);
 if((match is null && generation!=1)||(match!=null&&(match.State!="active"||match.ActiveGeneration!=generation||!string.Equals(match.ActiveInstanceId,instanceId,StringComparison.Ordinal))))
  return Results.Conflict(new{error="This server generation is not the active match owner."});
 var loadouts=new Dictionary<string,Dictionary<string,string>>(StringComparer.Ordinal);
 foreach(var id in body.playerIds)loadouts[id]=new Dictionary<string,string>(StringComparer.Ordinal);
 await using(var q=new NpgsqlCommand("""
 SELECT e.player_id,c.slot,c.item_id FROM recon_player_equipped_cosmetics e
 JOIN recon_cosmetic_catalog c ON c.item_id=e.item_id AND c.enabled
 JOIN recon_player_cosmetics o ON o.player_id=e.player_id AND o.item_id=e.item_id
 WHERE e.player_id=ANY(@players)
 """,conn)){
 q.Parameters.AddWithValue("players",body.playerIds);
 await using var r=await q.ExecuteReaderAsync(ct);
 while(await r.ReadAsync(ct)){if(loadouts.TryGetValue(r.GetString(0),out var slots))slots[r.GetString(1)]=r.GetString(2);}
 }
 return Results.Ok(new{matchId,generation,loadouts=loadouts.Select(x=>new{
 playerId=x.Key,operatorSkinId=x.Value.GetValueOrDefault("operator_skin"),weaponSkinId=x.Value.GetValueOrDefault("weapon_skin"),
 parachuteId=x.Value.GetValueOrDefault("parachute"),bannerId=x.Value.GetValueOrDefault("banner"),emblemId=x.Value.GetValueOrDefault("emblem")}).ToArray()});
});

app.MapGet("/v1/usernames/{username}/availability", async (
    string username, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.LookupToken)) return Results.Unauthorized();
    if (!ValidUsername(username))
        return Results.Ok(new { valid = false, available = false, reason = "Use 3-16 letters, numbers or underscores; start with a letter or number." });
    await using var conn = await db.OpenConnectionAsync(ct);
    await using var query = new NpgsqlCommand(
        "SELECT EXISTS(SELECT 1 FROM recon_player_profiles WHERE username_normalized=@name)", conn);
    query.Parameters.AddWithValue("name", username.ToLowerInvariant());
    bool taken = (bool)(await query.ExecuteScalarAsync(ct) ?? true);
    return Results.Ok(new { valid = true, available = !taken,
        reason = taken ? "That callsign is already taken." : "Available." });
});

app.MapPost("/v1/profiles/{playerId}/username", async (
    string playerId, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.LookupToken)) return Results.Unauthorized();
    if (!SafeId(playerId)) return Results.BadRequest(new { error = "Invalid player identity." });
    using var document = await JsonDocument.ParseAsync(request.Body, cancellationToken: ct);
    if (!document.RootElement.TryGetProperty("username", out var usernameValue) ||
        usernameValue.ValueKind != JsonValueKind.String)
        return Results.BadRequest(new { error = "A username is required." });
    string username = usernameValue.GetString()?.Trim() ?? "";
    if (!ValidUsername(username))
        return Results.BadRequest(new { error = "Use 3-16 letters, numbers or underscores; start with a letter or number." });
    await using var conn = await db.OpenConnectionAsync(ct);
    try
    {
        await using var insert = new NpgsqlCommand("""
            INSERT INTO recon_player_profiles
              (player_id, username, username_normalized, created_at_utc, updated_at_utc)
            VALUES (@player,@username,@normalized,now(),now())
            ON CONFLICT (player_id) DO NOTHING
            RETURNING username
            """, conn);
        insert.Parameters.AddWithValue("player", playerId);
        insert.Parameters.AddWithValue("username", username);
        insert.Parameters.AddWithValue("normalized", username.ToLowerInvariant());
        var claimed = await insert.ExecuteScalarAsync(ct) as string;
        if (claimed == null)
            return Results.Conflict(new { error = "This account already has a permanent callsign." });
        return Results.Ok(new { claimed = true, playerId, username = claimed });
    }
    catch (PostgresException exception) when (exception.SqlState == "23505")
    {
        return Results.Conflict(new { error = "That callsign is already taken. Choose another." });
    }
});

app.MapGet("/v1/players/{playerId}/matches", async (
    string playerId, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    // This is a service-to-service route: Cloud Code must authenticate the caller and
    // pass that caller's own Unity Player ID. Never expose LookupToken to game clients.
    if (!Auth(request, config.LookupToken)) return Results.Unauthorized();
    if (!SafeId(playerId)) return Results.BadRequest(new { error = "Invalid player identity." });
    var environmentId = request.Query["environmentId"].ToString();
    if (!string.IsNullOrWhiteSpace(environmentId) && !SafeId(environmentId))
        return Results.BadRequest(new { error = "Invalid environment identity." });
    int limit = int.TryParse(request.Query["limit"], out var requestedLimit)
        ? Math.Clamp(requestedLimit, 1, 50) : 20;
    int offset = int.TryParse(request.Query["offset"], out var requestedOffset)
        ? Math.Clamp(requestedOffset, 0, 5000) : 0;

    await using var conn = await db.OpenConnectionAsync(ct);
    await using var query = new NpgsqlCommand("""
        SELECT p.match_id, p.environment_id, b.match_sequence, b.winner_player_id,
               b.alive_players, b.participants_at_start, p.squad_id, p.kills,
               p.damage_dealt, p.damage_received, p.elimination_sequence,
               p.was_eliminated, p.was_connected, p.is_winner, p.placement,
               r.completed_at_utc
        FROM recon_match_participant_results p
        JOIN recon_match_participant_batches b
          ON b.match_id=p.match_id AND b.environment_id=p.environment_id
        JOIN recon_match_results r
          ON r.match_id=p.match_id AND r.environment_id=p.environment_id
        WHERE p.player_id=@player AND (@env='' OR p.environment_id=@env)
        ORDER BY b.submitted_at_utc DESC, p.match_id
        LIMIT @limit OFFSET @offset
        """, conn);
    query.Parameters.AddWithValue("player", playerId);
    query.Parameters.AddWithValue("env", environmentId);
    query.Parameters.AddWithValue("limit", limit);
    query.Parameters.AddWithValue("offset", offset);
    var history = new List<object>();
    await using var reader = await query.ExecuteReaderAsync(ct);
    while (await reader.ReadAsync(ct))
    {
        history.Add(new {
            matchId = reader.GetString(0), environmentId = reader.GetString(1),
            matchSequence = reader.GetInt32(2), winnerPlayerId = reader.IsDBNull(3) ? null : reader.GetString(3),
            alivePlayers = reader.GetInt32(4), participantsAtStart = reader.GetInt32(5),
            squadId = reader.GetInt32(6), kills = reader.GetInt32(7),
            damageDealt = reader.GetDouble(8), damageReceived = reader.GetDouble(9),
            eliminationSequence = reader.GetInt32(10), wasEliminated = reader.GetBoolean(11),
            wasConnected = reader.GetBoolean(12), isWinner = reader.GetBoolean(13),
            placement = reader.GetInt32(14), completedAtUnixSeconds = reader.GetFieldValue<DateTimeOffset>(15).ToUnixTimeSeconds()
        });
    }
    return Results.Ok(new { playerId, matches = history, limit, offset });
});

app.MapGet("/v1/leaderboards/{category}", async (
    string category, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.LookupToken)) return Results.Unauthorized();
    category = category.ToLowerInvariant();
    if (category is not ("solo" or "duo" or "squad"))
        return Results.BadRequest(new { error = "Category must be solo, duo or squad." });
    var environmentId = request.Query["environmentId"].ToString();
    if (!SafeId(environmentId))
        return Results.BadRequest(new { error = "A valid environmentId is required." });
    var season = request.Query["season"].ToString();
    if (string.IsNullOrWhiteSpace(season)) season = DateTimeOffset.UtcNow.ToString("yyyy-MM");
    if (season.Length != 7 || season[4] != '-' ||
        !int.TryParse(season[..4], out var seasonYear) ||
        !int.TryParse(season[5..], out var seasonMonth) ||
        seasonYear < 2026 || seasonMonth is < 1 or > 12 ||
        season != string.Concat(seasonYear.ToString("D4"), "-", seasonMonth.ToString("D2")))
        return Results.BadRequest(new { error = "Season must use UTC YYYY-MM format." });

    await using var conn = await db.OpenConnectionAsync(ct);
    await using var query = new NpgsqlCommand("""
        WITH completed_players AS (
          SELECT p.player_id, p.match_id, p.environment_id, p.squad_id,
                 p.kills, p.damage_dealt, p.placement, p.is_winner,
                 COUNT(*) OVER (
                   PARTITION BY p.match_id, p.environment_id,
                     CASE WHEN p.squad_id = 0 THEN 'player:' || p.player_id
                          ELSE 'squad:' || p.squad_id::text END
                 ) AS group_size
          FROM recon_match_participant_results p
          JOIN recon_match_participant_batches b
            ON b.match_id=p.match_id AND b.environment_id=p.environment_id
          JOIN recon_match_results r
            ON r.match_id=p.match_id AND r.environment_id=p.environment_id
          WHERE p.environment_id=@env
            AND r.completed_at_utc >= make_timestamptz(@year,@month,1,0,0,0,'UTC')
            AND r.completed_at_utc < make_timestamptz(
              CASE WHEN @month=12 THEN @year+1 ELSE @year END,
              CASE WHEN @month=12 THEN 1 ELSE @month+1 END,1,0,0,0,'UTC')
        ),
        categorized AS (
          SELECT *,
            CASE WHEN group_size=1 THEN 'solo'
                 WHEN group_size=2 THEN 'duo'
                 WHEN group_size BETWEEN 3 AND 4 THEN 'squad'
                 ELSE 'unranked' END AS category
          FROM completed_players
        )
        SELECT p.player_id, COALESCE(MAX(profile.username), LEFT(p.player_id,12)) AS display_name,
               COUNT(*)::integer AS matches_played,
               COUNT(*) FILTER (WHERE p.is_winner)::integer AS victories,
               COUNT(*) FILTER (WHERE p.placement <= 5)::integer AS top_five,
               COALESCE(SUM(p.kills),0)::integer AS total_kills,
               ROUND(AVG(p.placement)::numeric,2)::double precision AS average_placement,
               ROUND(COALESCE(SUM(p.damage_dealt),0)::numeric,1)::double precision AS damage_dealt
        FROM categorized p
        LEFT JOIN recon_player_profiles profile ON profile.player_id=p.player_id
        WHERE p.category=@category
        GROUP BY p.player_id
        ORDER BY victories DESC, average_placement ASC, total_kills DESC,
                 damage_dealt DESC, p.player_id ASC
        LIMIT 100
        """, conn);
    query.Parameters.AddWithValue("env", environmentId);
    query.Parameters.AddWithValue("year", seasonYear);
    query.Parameters.AddWithValue("month", seasonMonth);
    query.Parameters.AddWithValue("category", category);
    var entries = new List<object>();
    await using var reader = await query.ExecuteReaderAsync(ct);
    int rank = 0;
    while (await reader.ReadAsync(ct))
    {
        rank++;
        entries.Add(new {
            rank, playerId = reader.GetString(0), displayName = reader.GetString(1),
            matchesPlayed = reader.GetInt32(2), victories = reader.GetInt32(3),
            topFive = reader.GetInt32(4), totalKills = reader.GetInt32(5),
            averagePlacement = reader.GetDouble(6), damageDealt = reader.GetDouble(7)
        });
    }
    return Results.Ok(new { category, environmentId, season,
        rankingPolicy = "wins-then-average-placement-then-kills-then-damage", entries });
});

app.MapGet("/v1/matches/{matchId}/recovery-assignment", async (
    string matchId, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.LookupToken)) return Results.Unauthorized();
    var environmentId = request.Query["environmentId"].ToString();
    if (!SafeId(matchId) || string.IsNullOrWhiteSpace(environmentId)) return Results.BadRequest();
    await using var conn = await db.OpenConnectionAsync(ct);
    var row = await ReadMatchAsync(conn, null, matchId, environmentId, ct);
    if (row is null) return Results.NotFound();
    var status = row.State switch
    {
        "active" when row.LastHeartbeatUtc > DateTimeOffset.UtcNow.AddSeconds(-15) => "active",
        "active" => "recovering",
        "recovering" => "recovering",
        _ => "closed"
    };
    return Results.Ok(new
    {
        matchId, environmentId, status,
        generation = row.ActiveGeneration,
        ip = status == "active" ? row.PublicIp : null,
        port = status == "active" ? row.ExternalPort : 0,
        updatedAtUnixSeconds = row.UpdatedAtUtc.ToUnixTimeSeconds()
    });
});

app.MapGet("/v1/matches/{matchId}/checkpoint", async (
    string matchId, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.ServerToken)) return Results.Unauthorized();
    var environmentId = request.Query["environmentId"].ToString();
    if (!TryServerIdentity(request, out var instance, out var generation) ||
        !SafeId(matchId) || string.IsNullOrWhiteSpace(environmentId)) return Results.Unauthorized();

    await using var conn = await db.OpenConnectionAsync(ct);
    var row = await ReadMatchAsync(conn, null, matchId, environmentId, ct);
    if (row is null)
    {
        // First allocation: allow only generation 1 to initialize its own match record.
        if (generation != 1) return Results.Conflict();
        return Results.NotFound();
    }
    bool active = row.ActiveGeneration == generation && row.ActiveInstanceId == instance && row.State == "active";
    bool pending = row.PendingGeneration == generation && row.PendingInstanceId == instance && row.State == "recovering";
    if (!active && !pending) return Results.Conflict();
    await using var cmd = new NpgsqlCommand("""
        SELECT envelope FROM recon_checkpoints WHERE match_id=@m AND environment_id=@e
        """, conn);
    cmd.Parameters.AddWithValue("m", matchId);
    cmd.Parameters.AddWithValue("e", environmentId);
    var value = await cmd.ExecuteScalarAsync(ct);
    if (value is not byte[] bytes) return Results.NotFound();
    return Results.Text(Encoding.UTF8.GetString(bytes), "application/json");
});

app.MapPut("/v1/matches/{matchId}/checkpoint", async (
    string matchId, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.ServerToken)) return Results.Unauthorized();
    var environmentId = request.Query["environmentId"].ToString();
    if (!TryServerIdentity(request, out var instance, out var generation) ||
        !int.TryParse(request.Headers["X-RECON-Checkpoint-Sequence"], out var sequence) ||
        sequence < 1 || !SafeId(matchId) || string.IsNullOrWhiteSpace(environmentId))
        return Results.BadRequest();
    if (request.ContentLength is > 10_485_760) return Results.StatusCode(413);
    using var reader = new StreamReader(request.Body, Encoding.UTF8);
    var envelope = await reader.ReadToEndAsync(ct);
    if (Encoding.UTF8.GetByteCount(envelope) is 0 or > 10_485_760) return Results.StatusCode(413);
    if (!RECONCheckpointEnvelopeValidator.Verify(envelope, matchId, environmentId, sequence, config.AdmissionSecret))
        return Results.BadRequest(new { error = "Checkpoint signature, age, identity or sequence is invalid." });

    await using var conn = await db.OpenConnectionAsync(ct);
    await using var tx = await conn.BeginTransactionAsync(ct);
    var row = await ReadMatchAsync(conn, tx, matchId, environmentId, ct, true);
    if (row is null || row.State != "active" || row.ActiveGeneration != generation ||
        row.ActiveInstanceId != instance) return Results.Conflict();
    await using var cmd = new NpgsqlCommand("""
        INSERT INTO recon_checkpoints(match_id, environment_id, sequence, envelope, updated_at_utc)
        VALUES (@m,@e,@s,@b,now())
        ON CONFLICT (match_id, environment_id) DO UPDATE
        SET sequence=EXCLUDED.sequence, envelope=EXCLUDED.envelope, updated_at_utc=now()
        WHERE recon_checkpoints.sequence < EXCLUDED.sequence
        """, conn, tx);
    cmd.Parameters.AddWithValue("m", matchId);
    cmd.Parameters.AddWithValue("e", environmentId);
    cmd.Parameters.AddWithValue("s", sequence);
    cmd.Parameters.AddWithValue("b", Encoding.UTF8.GetBytes(envelope));
    if (await cmd.ExecuteNonQueryAsync(ct) != 1) return Results.Conflict();
    await tx.CommitAsync(ct);
    return Results.NoContent();
});

app.MapDelete("/v1/matches/{matchId}/checkpoint", async (
    string matchId, HttpRequest request, NpgsqlDataSource db, CoordinatorConfig config, CancellationToken ct) =>
{
    if (!Auth(request, config.ServerToken)) return Results.Unauthorized();
    var environmentId = request.Query["environmentId"].ToString();
    if (!TryServerIdentity(request, out var instance, out var generation) ||
        !SafeId(matchId) || string.IsNullOrWhiteSpace(environmentId)) return Results.Unauthorized();

    await using var conn = await db.OpenConnectionAsync(ct);
    await using var tx = await conn.BeginTransactionAsync(ct);
    var row = await ReadMatchAsync(conn, tx, matchId, environmentId, ct, true);
    if (row is null || (row.State != "active" && row.State != "recovering") ||
        row.ActiveGeneration != generation || row.ActiveInstanceId != instance)
        return Results.Conflict();

    await using var del = new NpgsqlCommand(
        "DELETE FROM recon_checkpoints WHERE match_id=@m AND environment_id=@e", conn, tx);
    del.Parameters.AddWithValue("m", matchId);
    del.Parameters.AddWithValue("e", environmentId);
    await del.ExecuteNonQueryAsync(ct);
    await tx.CommitAsync(ct);
    // Checkpoint deletion is a durability step, not a match-close command.
    // The separate completion report records results and queues both deployments for stop.
    return Results.NoContent();
});

await app.RunAsync();

static async Task<int> AwardMatchProgressionAsync(NpgsqlConnection conn,NpgsqlTransaction tx,string matchId,string environmentId,CancellationToken ct)
{
 var ps=new List<(string Id,int Kills,int Place,bool Winner,double Damage)>();
 await using(var q=new NpgsqlCommand("SELECT player_id,kills,placement,is_winner,damage_dealt FROM recon_match_participant_results WHERE match_id=@m AND environment_id=@e ORDER BY player_id",conn,tx)){
 q.Parameters.AddWithValue("m",matchId);q.Parameters.AddWithValue("e",environmentId);await using var r=await q.ExecuteReaderAsync(ct);
 while(await r.ReadAsync(ct))ps.Add((r.GetString(0),r.GetInt32(1),r.GetInt32(2),r.GetBoolean(3),r.GetDouble(4)));}
 int applied=0;
 foreach(var p in ps){
  int part=100,kx=Math.Min(p.Kills,20)*50,px=p.Place switch{1=>250,<=3=>175,<=5=>125,<=10=>75,_=>25},total=part+kx+px;
  await using var ledger=new NpgsqlCommand("""
   INSERT INTO recon_player_progression_awards(match_id,environment_id,player_id,participation_xp,kill_xp,placement_xp,xp_awarded,awarded_at_utc)
   VALUES(@m,@e,@p,@part,@kills,@place,@total,now()) ON CONFLICT(match_id,environment_id,player_id) DO NOTHING RETURNING xp_awarded
   """,conn,tx);
  ledger.Parameters.AddWithValue("m",matchId);ledger.Parameters.AddWithValue("e",environmentId);ledger.Parameters.AddWithValue("p",p.Id);
  ledger.Parameters.AddWithValue("part",part);ledger.Parameters.AddWithValue("kills",kx);ledger.Parameters.AddWithValue("place",px);ledger.Parameters.AddWithValue("total",total);
  if(await ledger.ExecuteScalarAsync(ct)is null)continue;
  long xp;
  await using(var q=new NpgsqlCommand("""
   INSERT INTO recon_player_progression(player_id,total_xp,account_level,updated_at_utc) VALUES(@p,@xp,1,now())
   ON CONFLICT(player_id) DO UPDATE SET total_xp=recon_player_progression.total_xp+EXCLUDED.total_xp,updated_at_utc=now() RETURNING total_xp
   """,conn,tx)){q.Parameters.AddWithValue("p",p.Id);q.Parameters.AddWithValue("xp",total);xp=(long)(await q.ExecuteScalarAsync(ct)??throw new InvalidOperationException("XP update failed."));}
  int level=AccountLevelForXp(xp);
  await using(var q=new NpgsqlCommand("UPDATE recon_player_progression SET account_level=@l,updated_at_utc=now() WHERE player_id=@p",conn,tx)){
   q.Parameters.AddWithValue("l",level);q.Parameters.AddWithValue("p",p.Id);await q.ExecuteNonQueryAsync(ct);}
  await using(var q=new NpgsqlCommand("""
   INSERT INTO recon_player_cosmetics(player_id,item_id,grant_source,granted_at_utc)
   SELECT @p,item_id,'account-level',now() FROM recon_cosmetic_catalog WHERE enabled AND required_level<=@l
   ON CONFLICT(player_id,item_id) DO NOTHING
   """,conn,tx)){q.Parameters.AddWithValue("p",p.Id);q.Parameters.AddWithValue("l",level);await q.ExecuteNonQueryAsync(ct);}
  long matches,wins,kills;double damage;
  await using(var q=new NpgsqlCommand("""
   INSERT INTO recon_player_career_stats(player_id,matches_played,victories,total_kills,total_damage_dealt,updated_at_utc)
   VALUES(@p,1,@w,@k,@d,now()) ON CONFLICT(player_id) DO UPDATE SET
   matches_played=recon_player_career_stats.matches_played+1,
   victories=recon_player_career_stats.victories+EXCLUDED.victories,
   total_kills=recon_player_career_stats.total_kills+EXCLUDED.total_kills,
   total_damage_dealt=recon_player_career_stats.total_damage_dealt+EXCLUDED.total_damage_dealt,updated_at_utc=now()
   RETURNING matches_played,victories,total_kills,total_damage_dealt
   """,conn,tx)){
   q.Parameters.AddWithValue("p",p.Id);q.Parameters.AddWithValue("w",p.Winner?1:0);q.Parameters.AddWithValue("k",p.Kills);q.Parameters.AddWithValue("d",p.Damage);
   await using var r=await q.ExecuteReaderAsync(ct);if(!await r.ReadAsync(ct))throw new InvalidOperationException("Career update failed.");
   matches=r.GetInt64(0);wins=r.GetInt64(1);kills=r.GetInt64(2);damage=r.GetDouble(3);}
  await UpdateAchievementAsync(conn,tx,p.Id,"combat_veteran",matches,new long[]{1,10,50},ct);
  await UpdateAchievementAsync(conn,tx,p.Id,"confirmed_eliminations",kills,new long[]{10,100,500},ct);
  await UpdateAchievementAsync(conn,tx,p.Id,"battle_champion",wins,new long[]{1,5,25},ct);
  await UpdateAchievementAsync(conn,tx,p.Id,"damage_dealer",(long)Math.Floor(damage),new long[]{1000,10000,50000},ct);
  applied++;
 }
 return applied;
}
static async Task UpdateAchievementAsync(NpgsqlConnection conn,NpgsqlTransaction tx,string playerId,string code,long progress,long[] targets,CancellationToken ct)
{
 int tier=progress>=targets[2]?3:progress>=targets[1]?2:progress>=targets[0]?1:0;long next=tier>=3?0:targets[tier];
 await using var q=new NpgsqlCommand("""
  INSERT INTO recon_player_achievements(player_id,achievement_code,highest_tier,progress,next_target,unlocked_at_utc,updated_at_utc)
  VALUES(@p,@c,@t,@v,@n,CASE WHEN @t>0 THEN now() ELSE NULL END,now())
  ON CONFLICT(player_id,achievement_code) DO UPDATE SET
  highest_tier=GREATEST(recon_player_achievements.highest_tier,EXCLUDED.highest_tier),
  progress=EXCLUDED.progress,next_target=EXCLUDED.next_target,
  unlocked_at_utc=CASE WHEN GREATEST(recon_player_achievements.highest_tier,EXCLUDED.highest_tier)>0
   THEN COALESCE(recon_player_achievements.unlocked_at_utc,now()) ELSE NULL END,updated_at_utc=now()
  """,conn,tx);
 q.Parameters.AddWithValue("p",playerId);q.Parameters.AddWithValue("c",code);q.Parameters.AddWithValue("t",tier);
 q.Parameters.AddWithValue("v",progress);q.Parameters.AddWithValue("n",next);await q.ExecuteNonQueryAsync(ct);
}

static int AccountLevelForXp(long totalXp)
{
    int level = 1;
    long nextThreshold = 500;
    while (level < 100 && totalXp >= nextThreshold)
    {
        level++;
        nextThreshold += 500L + (level - 2) * 250L;
    }
    return level;
}

static long XpThresholdForLevel(int level)
{
    long threshold = 0;
    for (int current = 1; current < Math.Clamp(level, 1, 100); current++)
        threshold += 500L + (current - 1) * 250L;
    return threshold;
}

static bool Auth(HttpRequest request, string expected)
{
    var value = request.Headers.Authorization.ToString();
    if (!value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;
    var supplied = Encoding.UTF8.GetBytes(value[7..].Trim());
    var known = Encoding.UTF8.GetBytes(expected);
    return supplied.Length == known.Length && CryptographicOperations.FixedTimeEquals(supplied, known);
}

static bool TryServerIdentity(HttpRequest request, out string instance, out int generation)
{
    instance = request.Headers["X-RECON-Server-Instance"].ToString();
    return int.TryParse(request.Headers["X-RECON-Server-Generation"], out generation) &&
           generation > 0 && !string.IsNullOrWhiteSpace(instance) && instance.Length <= 128;
}

static bool SafeId(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 64 &&
    value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_');

static bool ValidUsername(string value)
{
    if (string.IsNullOrWhiteSpace(value) || value.Length is < 3 or > 16 ||
        !char.IsAsciiLetterOrDigit(value[0])) return false;
    foreach (char c in value)
        if (!(char.IsAsciiLetterOrDigit(c) || c == '_')) return false;
    string normalized = value.ToLowerInvariant();
    return normalized is not ("admin" or "administrator" or "moderator" or "support" or
        "system" or "recon" or "official" or "null" or "undefined");
}

static void AddMatchParams(NpgsqlCommand cmd, string match, string env, int gen, string instance,
    string ip, int port, DateTimeOffset now, double? lat, double? lon)
{
    cmd.Parameters.AddWithValue("m", match);
    cmd.Parameters.AddWithValue("e", env);
    cmd.Parameters.AddWithValue("g", gen);
    cmd.Parameters.AddWithValue("i", instance);
    cmd.Parameters.AddWithValue("ip", ip);
    cmd.Parameters.AddWithValue("p", port);
    cmd.Parameters.AddWithValue("h", now);
    cmd.Parameters.Add(new NpgsqlParameter("lat", NpgsqlDbType.Double) { Value = (object?)lat ?? DBNull.Value });
    cmd.Parameters.Add(new NpgsqlParameter("lon", NpgsqlDbType.Double) { Value = (object?)lon ?? DBNull.Value });
}


static async Task<MatchRow?> ReadMatchAsync(NpgsqlConnection conn, NpgsqlTransaction? tx,
    string match, string env, CancellationToken ct, bool forUpdate = false)
{
    await using var cmd = new NpgsqlCommand("""
        SELECT state, active_generation, active_instance_id, pending_generation, pending_instance_id,
               public_ip, external_port, last_heartbeat_utc, updated_at_utc, latitude, longitude
        FROM recon_matches WHERE match_id=@m AND environment_id=@e
        """ + (forUpdate ? " FOR UPDATE" : ""), conn, tx);
    cmd.Parameters.AddWithValue("m", match);
    cmd.Parameters.AddWithValue("e", env);
    await using var reader = await cmd.ExecuteReaderAsync(ct);
    if (!await reader.ReadAsync(ct)) return null;
    return new MatchRow(reader.GetString(0), reader.GetInt32(1), reader.GetString(2),
        reader.IsDBNull(3) ? null : reader.GetInt32(3),
        reader.IsDBNull(4) ? null : reader.GetString(4),
        reader.IsDBNull(5) ? null : reader.GetString(5),
        reader.IsDBNull(6) ? null : reader.GetInt32(6),
        reader.GetFieldValue<DateTimeOffset>(7), reader.GetFieldValue<DateTimeOffset>(8),
        reader.IsDBNull(9) ? null : reader.GetDouble(9), reader.IsDBNull(10) ? null : reader.GetDouble(10));
}

sealed class CosmeticLoadoutRequest { public string[] playerIds { get; set; } = Array.Empty<string>(); }
sealed record MatchRow(string State, int ActiveGeneration, string ActiveInstanceId,
    int? PendingGeneration, string? PendingInstanceId, string? PublicIp, int? ExternalPort,
    DateTimeOffset LastHeartbeatUtc, DateTimeOffset UpdatedAtUtc, double? Latitude, double? Longitude);

sealed class EdgegapAllocationReconciliationRequest
{
    public string matchId { get; set; } = "";
    public string rosterHash { get; set; } = "";
    public string operatorId { get; set; } = "";
    public string resolution { get; set; } = "";
    public string? providerRequestId { get; set; }
    public string evidenceReference { get; set; } = "";
}

sealed class EdgegapAllocationJournalRequest
{
    public string matchId { get; set; } = "";
    public string rosterHash { get; set; } = "";
    public string? providerRequestId { get; set; }
}

sealed class MatchmakingReservationRequest
{
    public string environmentId { get; set; } = "";
    public string hostPlayerId { get; set; } = "";
    public string partySessionId { get; set; } = "";
    public string? rosterHash { get; set; }
    public string? rosterCanonical { get; set; }
    public Guid reservationId { get; set; }
    public string? reservationToken { get; set; }
    public string? ticketId { get; set; }
}

sealed class MatchmakingReconciliationRequest
{
    public string environmentId { get; set; } = "";
    public string hostPlayerId { get; set; } = "";
    public string partySessionId { get; set; } = "";
    public Guid reservationId { get; set; }
    public string operatorId { get; set; } = "";
    public string resolution { get; set; } = "";
    public string? ticketId { get; set; }
    public string evidenceReference { get; set; } = "";
}


sealed class MatchParticipantBatchRequest
{
    public string matchId { get; set; } = "";
    public string environmentId { get; set; } = "";
    public string serverInstanceId { get; set; } = "";
    public int serverGeneration { get; set; }
    public int matchSequence { get; set; }
    public string? winnerUnityPlayerId { get; set; }
    public int alivePlayers { get; set; }
    public int participantsAtStart { get; set; }
    public long sentAtUnixSeconds { get; set; }
    public List<MatchParticipantResultInput> participants { get; set; } = new();
}

sealed class MatchParticipantResultInput
{
    public string playerId { get; set; } = "";
    public int squadId { get; set; }
    public int networkId { get; set; }
    public int kills { get; set; }
    public double damageDealt { get; set; }
    public double damageReceived { get; set; }
    public int eliminationSequence { get; set; }
    public bool wasEliminated { get; set; }
    public bool wasConnected { get; set; }
    public bool isWinner { get; set; }
    public int placement { get; set; }
}

sealed class MatchCompletionRequest
{
    public string matchId { get; set; } = "";
    public string environmentId { get; set; } = "";
    public string serverInstanceId { get; set; } = "";
    public int serverGeneration { get; set; }
    public int matchSequence { get; set; }
    public int winnerNetworkId { get; set; }
    public int alivePlayers { get; set; }
    public int participantsAtStart { get; set; }
    public long sentAtUnixSeconds { get; set; }
}

sealed class Heartbeat
{
    public string matchId { get; set; } = "";
    public string environmentId { get; set; } = "";
    public string serverInstanceId { get; set; } = "";
    public int serverGeneration { get; set; }
    public string publicIp { get; set; } = "";
    public int externalUdpPort { get; set; }
    public int checkpointSequence { get; set; }
    public long sentAtUnixSeconds { get; set; }
}

sealed class CoordinatorConfig
{
    public CoordinatorConfig()
    {
        var apiTokens = new[] { ServerToken, LookupToken, MatchmakingToken, MatchmakingReconciliationToken, EdgegapJournalToken, EdgegapReconciliationToken };
        if (apiTokens.Any(token => Encoding.UTF8.GetByteCount(token) < 32) ||
            apiTokens.Distinct(StringComparer.Ordinal).Count() != apiTokens.Length)
            throw new InvalidOperationException("Coordinator API tokens must be six distinct random values of at least 32 UTF-8 bytes.");
        if (Encoding.UTF8.GetByteCount(AdmissionSecret) < 32)
            throw new InvalidOperationException("RECON_ADMISSION_HMAC_SECRET must contain at least 32 UTF-8 bytes.");
        if (!Uri.TryCreate(CheckpointUrl, UriKind.Absolute, out var checkpointUri) ||
            checkpointUri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("RECON_CHECKPOINT_API_URL must be an absolute HTTPS URL.");
    }

    public string Database { get; } = Required("DATABASE_CONNECTION_STRING");
    public string ServerToken { get; } = Required("RECON_SERVER_API_TOKEN");
    public string LookupToken { get; } = Required("RECON_RECOVERY_LOOKUP_API_TOKEN");
    public string MatchmakingToken { get; } = Required("RECON_MATCHMAKING_API_TOKEN");
    public string MatchmakingReconciliationToken { get; } = Required("RECON_MATCHMAKING_RECONCILIATION_TOKEN");
    public string EdgegapJournalToken { get; } = Required("RECON_EDGEGAP_JOURNAL_API_TOKEN");
    public string EdgegapReconciliationToken { get; } = Required("RECON_EDGEGAP_RECONCILIATION_TOKEN");
    public string EdgegapToken { get; } = Required("EDGEGAP_API_TOKEN");
    public string EdgegapApplication { get; } = Required("EDGEGAP_APPLICATION");
    public string EdgegapVersion { get; } = Required("EDGEGAP_VERSION");
    public string EdgegapPortName { get; } = System.Environment.GetEnvironmentVariable("EDGEGAP_PORT_NAME") ?? "gameport";
    public string CheckpointUrl { get; } = Required("RECON_CHECKPOINT_API_URL");
    public string AdmissionSecret { get; } = Required("RECON_ADMISSION_HMAC_SECRET");
    public string UnityProjectId { get; } = Required("UNITY_PROJECT_ID");
    public string UnityServiceKeyId { get; } = Required("UNITY_SERVICE_ACCOUNT_KEY_ID");
    public string UnityServiceSecret { get; } = Required("UNITY_SERVICE_ACCOUNT_SECRET");
    public static string Required(string key)
    {
        var value = System.Environment.GetEnvironmentVariable(key);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException("Missing environment variable " + key);
        return value;
    }
}

sealed class ProviderDeployment
{
    public string App { get; init; } = "";
    public string Version { get; init; } = "";
    public string PublicIp { get; init; } = "";
    public int ExternalPort { get; init; }
    public bool Ready { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
}

sealed class EdgegapClient(HttpClient http, CoordinatorConfig config)
{
    public async Task<ProviderDeployment?> GetDeploymentAsync(string id, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.edgegap.com/v1/status/" + Uri.EscapeDataString(id));
        req.Headers.Authorization = new AuthenticationHeaderValue("token", config.EdgegapToken);
        using var res = await http.SendAsync(req, ct);
        if (res.StatusCode == HttpStatusCode.NotFound) return null;
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException("Edgegap status lookup failed.");
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        string app = root.TryGetProperty("app_name", out var av) ? av.GetString() ?? "" : "";
        string version = root.TryGetProperty("app_version", out var vv) ? vv.GetString() ?? "" : "";
        string ip = root.TryGetProperty("public_ip", out var ipv) ? ipv.GetString() ?? "" : "";
        string state = root.TryGetProperty("current_status", out var sv) ? sv.GetString() ?? "" : "";
        int port = 0;
        if (root.TryGetProperty("ports", out var ports) && ports.TryGetProperty(config.EdgegapPortName, out var portObj) &&
            portObj.TryGetProperty("external", out var ext)) port = ext.GetInt32();
        double? lat = null, lon = null;
        if (root.TryGetProperty("location", out var location))
        {
            if (location.TryGetProperty("latitude", out var latV)) lat = latV.GetDouble();
            if (location.TryGetProperty("longitude", out var lonV)) lon = lonV.GetDouble();
        }
        return new ProviderDeployment { App = app, Version = version, PublicIp = ip, ExternalPort = port,
            Ready = string.Equals(state, "Ready", StringComparison.OrdinalIgnoreCase), Latitude = lat, Longitude = lon };
    }

    public async Task StopDeploymentAsync(string id, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Delete,
            "https://api.edgegap.com/v1/stop/" + Uri.EscapeDataString(id));
        req.Headers.Authorization = new AuthenticationHeaderValue("token", config.EdgegapToken);
        using var res = await http.SendAsync(req, ct);
        if (res.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return;
        if (!res.IsSuccessStatusCode && res.StatusCode != HttpStatusCode.Accepted)
            throw new InvalidOperationException("Edgegap deployment stop failed (HTTP " + (int)res.StatusCode + ").");
    }

    public async Task<string> DeployReplacementAsync(string matchId, string environmentId, int generation,
        double latitude, double longitude, CancellationToken ct)
    {
        var variables = new[]
        {
            Env("MATCH_ID", matchId), Env("UNITY_PROJECT_ID", config.UnityProjectId),
            Env("UNITY_ENVIRONMENT_ID", environmentId), Env("RECON_SERVER_GENERATION", generation.ToString()),
            Env("RECON_EXPECT_CHECKPOINT", "true"), Env("RECON_CHECKPOINT_API_URL", config.CheckpointUrl),
            Env("RECON_CHECKPOINT_API_TOKEN", config.ServerToken, true),
            Env("RECON_ADMISSION_HMAC_SECRET", config.AdmissionSecret, true),
            Env("UNITY_SERVICE_ACCOUNT_KEY_ID", config.UnityServiceKeyId, true),
            Env("UNITY_SERVICE_ACCOUNT_SECRET", config.UnityServiceSecret, true)
        };
        var body = new
        {
            application = config.EdgegapApplication,
            version = config.EdgegapVersion,
            users = new[] { new { user_type = "geo_coordinates", user_data = new { latitude, longitude } } },
            environment_variables = variables,
            tags = new[] { "recon", "recovery", "match-" + matchId, "generation-" + generation }
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.edgegap.com/v2/deployments");
        req.Headers.Authorization = new AuthenticationHeaderValue("token", config.EdgegapToken);
        req.Content = JsonContent.Create(body);
        using var res = await http.SendAsync(req, ct);
        var responseBody = await res.Content.ReadAsStringAsync(ct);
        if (res.StatusCode != HttpStatusCode.Accepted)
            throw new InvalidOperationException("Edgegap replacement allocation failed (HTTP " + (int)res.StatusCode + "): " + responseBody);
        using var doc = JsonDocument.Parse(responseBody);
        return doc.RootElement.GetProperty("request_id").GetString() ??
            throw new InvalidOperationException("Edgegap did not return a deployment request ID.");
    }

    private static object Env(string key, string value, bool hidden = false) =>
        new { key, value, is_hidden = hidden };
}

sealed class EdgegapStopQueue
{
    public static async Task EnqueueAsync(NpgsqlDataSource db, string deploymentId,
        string matchId, string environmentId, string reason, CancellationToken ct)
    {
        if (!IsSafeId(deploymentId) || !IsSafeId(matchId) || !IsSafeId(environmentId) ||
            (reason != "match-completed" && reason != "server-aborted"))
            throw new InvalidOperationException("Invalid Edgegap stop-queue identity.");
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO recon_edgegap_stop_queue
              (deployment_id, match_id, environment_id, reason, status, attempts, created_at_utc, updated_at_utc)
            VALUES (@d,@m,@e,@r,'pending',0,now(),now())
            ON CONFLICT (deployment_id) DO NOTHING
            """, conn);
        cmd.Parameters.AddWithValue("d", deploymentId);
        cmd.Parameters.AddWithValue("m", matchId);
        cmd.Parameters.AddWithValue("e", environmentId);
        cmd.Parameters.AddWithValue("r", reason);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static bool IsSafeId(string value) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 64 && value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_');
}

sealed class RecoveryWorker(IServiceScopeFactory scopes, ILogger<RecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await ScanAsync(stoppingToken); }
            catch (Exception ex) { logger.LogError(ex, "RECON recovery scan failed"); }
            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }

    private async Task ScanAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var config = scope.ServiceProvider.GetRequiredService<CoordinatorConfig>();
        var db = scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>();
        var edgegap = scope.ServiceProvider.GetRequiredService<EdgegapClient>();
        await using (var conn = await db.OpenConnectionAsync(ct))
        {
            await using var cmd = new NpgsqlCommand("""
                SELECT match_id, environment_id, active_generation, active_instance_id,
                       latitude, longitude, recovery_started_at_utc
                FROM recon_matches
                WHERE state='active' AND allocation_attempts < 3
                  AND last_heartbeat_utc < now() - interval '15 seconds'
                  AND updated_at_utc < now() - interval '10 seconds'
                LIMIT 20
                """, conn);
            var stale = new List<(string Match,string Env,int Gen,string Instance,double? Lat,double? Lon)>();
            await using (var reader = await cmd.ExecuteReaderAsync(ct))
                while (await reader.ReadAsync(ct))
                    stale.Add((reader.GetString(0), reader.GetString(1), reader.GetInt32(2),
                        reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetDouble(4),
                        reader.IsDBNull(5) ? null : reader.GetDouble(5)));

            foreach (var item in stale)
            {
                if (item.Lat is null || item.Lon is null)
                {
                    await using var closeNoLocation = new NpgsqlCommand("""
                        UPDATE recon_matches SET state='closed', updated_at_utc=now()
                        WHERE match_id=@m AND environment_id=@e AND state='active' AND active_generation=@g
                        """, conn);
                    closeNoLocation.Parameters.AddWithValue("m", item.Match);
                    closeNoLocation.Parameters.AddWithValue("e", item.Env);
                    closeNoLocation.Parameters.AddWithValue("g", item.Gen);
                    await closeNoLocation.ExecuteNonQueryAsync(ct);
                    continue;
                }
                int next = item.Gen + 1;
                await using var lockCmd = new NpgsqlCommand("""
                    UPDATE recon_matches SET state='recovering', pending_generation=@g,
                      pending_instance_id='allocating', allocation_attempts=allocation_attempts+1,
                      recovery_started_at_utc=now(), updated_at_utc=now()
                    WHERE match_id=@m AND environment_id=@e AND state='active'
                      AND allocation_attempts < 3 AND active_generation=@old
                      AND last_heartbeat_utc < now() - interval '15 seconds'
                      AND updated_at_utc < now() - interval '10 seconds'
                    RETURNING allocation_attempts
                    """, conn);
                lockCmd.Parameters.AddWithValue("g", next);
                lockCmd.Parameters.AddWithValue("m", item.Match);
                lockCmd.Parameters.AddWithValue("e", item.Env);
                lockCmd.Parameters.AddWithValue("old", item.Gen);
                var attemptValue = await lockCmd.ExecuteScalarAsync(ct);
                if (attemptValue is null) continue;
                int allocationAttempt = Convert.ToInt32(attemptValue);

                string? allocatedRequestId = null;
                try
                {
                    allocatedRequestId = await edgegap.DeployReplacementAsync(item.Match, item.Env,
                        next, item.Lat.Value, item.Lon.Value, ct);
                    await using var save = new NpgsqlCommand("""
                        UPDATE recon_matches SET pending_instance_id=@i, edgegap_pending_request_id=@i,
                          updated_at_utc=now()
                        WHERE match_id=@m AND environment_id=@e AND state='recovering' AND pending_generation=@g
                        """, conn);
                    save.Parameters.AddWithValue("i", allocatedRequestId);
                    save.Parameters.AddWithValue("m", item.Match);
                    save.Parameters.AddWithValue("e", item.Env);
                    save.Parameters.AddWithValue("g", next);
                    int registered = await save.ExecuteNonQueryAsync(ct);
                    if (registered != 1)
                        await EdgegapStopQueue.EnqueueAsync(db, allocatedRequestId, item.Match, item.Env, "server-aborted", ct);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Replacement allocation attempt {Attempt} failed for match {MatchId}",
                        allocationAttempt, item.Match);
                    if (!string.IsNullOrWhiteSpace(allocatedRequestId))
                    {
                        try { await EdgegapStopQueue.EnqueueAsync(db, allocatedRequestId, item.Match, item.Env, "server-aborted", ct); }
                        catch (Exception stopException) { logger.LogError(stopException, "Could not queue unregistered replacement {DeploymentId} for cleanup", allocatedRequestId); }
                    }
                    await using var releaseFailedAllocation = new NpgsqlCommand("""
                        UPDATE recon_matches SET
                          state=CASE WHEN allocation_attempts < 3 THEN 'active' ELSE 'closed' END,
                          pending_generation=NULL, pending_instance_id=NULL,
                          edgegap_pending_request_id=NULL, recovery_started_at_utc=NULL,
                          updated_at_utc=now()
                        WHERE match_id=@m AND environment_id=@e AND state='recovering'
                          AND pending_generation=@g AND allocation_attempts=@attempt
                        """, conn);
                    releaseFailedAllocation.Parameters.AddWithValue("m", item.Match);
                    releaseFailedAllocation.Parameters.AddWithValue("e", item.Env);
                    releaseFailedAllocation.Parameters.AddWithValue("g", next);
                    releaseFailedAllocation.Parameters.AddWithValue("attempt", allocationAttempt);
                    await releaseFailedAllocation.ExecuteNonQueryAsync(ct);
                }
            }

            var expiredIds = new List<(string Match, string Env, string? Deployment)>();
            await using (var expiredRead = new NpgsqlCommand("""
                SELECT match_id, environment_id, pending_instance_id
                FROM recon_matches
                WHERE state='recovering' AND recovery_started_at_utc < now() - interval '60 seconds'
                """, conn))
            await using (var reader = await expiredRead.ExecuteReaderAsync(ct))
                while (await reader.ReadAsync(ct))
                    expiredIds.Add((reader.GetString(0), reader.GetString(1),
                        reader.IsDBNull(2) || reader.GetString(2) == "allocating" ? null : reader.GetString(2)));

            foreach (var expiredMatch in expiredIds)
            {
                await using var closeExpired = new NpgsqlCommand("""
                    UPDATE recon_matches SET state='closed', pending_generation=NULL,
                      pending_instance_id=NULL, updated_at_utc=now()
                    WHERE match_id=@m AND environment_id=@e AND state='recovering'
                      AND recovery_started_at_utc < now() - interval '60 seconds'
                    """, conn);
                closeExpired.Parameters.AddWithValue("m", expiredMatch.Match);
                closeExpired.Parameters.AddWithValue("e", expiredMatch.Env);
                bool closed = await closeExpired.ExecuteNonQueryAsync(ct) == 1;
                if (closed && !string.IsNullOrWhiteSpace(expiredMatch.Deployment))
                {
                    try { await EdgegapStopQueue.EnqueueAsync(db, expiredMatch.Deployment, expiredMatch.Match,
                        expiredMatch.Env, "server-aborted", ct); }
                    catch (Exception ex) { logger.LogError(ex, "Could not queue expired replacement deployment {DeploymentId}", expiredMatch.Deployment); }
                }
            }
        }
        await DrainStopQueueAsync(db, edgegap, ct);
    }

    private async Task DrainStopQueueAsync(NpgsqlDataSource db, EdgegapClient edgegap, CancellationToken ct)
    {
        var pending = new List<(string Deployment, string Match)>();
        await using (var conn = await db.OpenConnectionAsync(ct))
        await using (var cmd = new NpgsqlCommand("""
            SELECT deployment_id, match_id FROM recon_edgegap_stop_queue
            WHERE status='pending' AND next_attempt_at_utc <= now() ORDER BY next_attempt_at_utc LIMIT 20
            """, conn))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct))
                pending.Add((reader.GetString(0), reader.GetString(1)));

        foreach (var item in pending)
        {
            try
            {
                await edgegap.StopDeploymentAsync(item.Deployment, ct);
                await using var conn = await db.OpenConnectionAsync(ct);
                await using var done = new NpgsqlCommand("""
                    UPDATE recon_edgegap_stop_queue SET status='stopped', attempts=attempts+1,
                      last_error=NULL, stopped_at_utc=now(), updated_at_utc=now()
                    WHERE deployment_id=@d AND status='pending'
                    """, conn);
                done.Parameters.AddWithValue("d", item.Deployment);
                await done.ExecuteNonQueryAsync(ct);
                logger.LogInformation("Stopped RECON Edgegap deployment for match {MatchId}", item.Match);
            }
            catch (Exception ex)
            {
                await using var conn = await db.OpenConnectionAsync(ct);
                await using var retry = new NpgsqlCommand("""
                    UPDATE recon_edgegap_stop_queue SET attempts=attempts+1,
                      last_error=left(@error,512),
                      next_attempt_at_utc=now() + make_interval(secs => LEAST(300, 3 * (1 << LEAST(attempts,7)))),
                      updated_at_utc=now()
                    WHERE deployment_id=@d AND status='pending'
                    """, conn);
                retry.Parameters.AddWithValue("error", ex.Message);
                retry.Parameters.AddWithValue("d", item.Deployment);
                await retry.ExecuteNonQueryAsync(ct);
                logger.LogWarning(ex, "Edgegap stop queued for retry for match {MatchId}", item.Match);
            }
        }
    }

}
