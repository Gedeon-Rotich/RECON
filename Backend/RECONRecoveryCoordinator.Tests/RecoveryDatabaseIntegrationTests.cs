using Npgsql;
using Xunit;

[CollectionDefinition("RECON PostgreSQL", DisableParallelization = true)]
public sealed class RECONPostgreSqlCollection { }

[Collection("RECON PostgreSQL")]
public sealed class RecoveryDatabaseIntegrationTests
{
    [Fact]
    public async Task SchemaEnforcesCheckpointOrderingAndGenerationFencing()
    {
        var connectionString = Environment.GetEnvironmentVariable("RECON_TEST_DATABASE");
        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "RECON_TEST_DATABASE must point to an isolated PostgreSQL test database.");

        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        await using var connection = await dataSource.OpenConnectionAsync();

        var schemaPath = Path.Combine(AppContext.BaseDirectory, "schema.sql");
        Assert.True(File.Exists(schemaPath), $"Database schema not found at {schemaPath}.");
        await using (var schema = new NpgsqlCommand(await File.ReadAllTextAsync(schemaPath), connection))
            await schema.ExecuteNonQueryAsync();

        var matchId = "test_match_" + Guid.NewGuid().ToString("N");
        var concurrentMatchId = "test_recovery_race_" + Guid.NewGuid().ToString("N");
        const string environmentId = "test";
        try
        {
            await using (var insertMatch = new NpgsqlCommand("""
                INSERT INTO recon_matches
                (match_id, environment_id, state, active_generation, active_instance_id,
                 public_ip, external_port, last_heartbeat_utc, updated_at_utc)
                VALUES (@m,@e,'active',1,'server-old','127.0.0.1',7979,now(),now())
                """, connection))
            {
                insertMatch.Parameters.AddWithValue("m", matchId);
                insertMatch.Parameters.AddWithValue("e", environmentId);
                Assert.Equal(1, await insertMatch.ExecuteNonQueryAsync());
            }

            Assert.Equal(1, await WriteCheckpoint(connection, matchId, environmentId, 10));
            Assert.Equal(0, await WriteCheckpoint(connection, matchId, environmentId, 9));
            Assert.Equal(0, await WriteCheckpoint(connection, matchId, environmentId, 10));

            await using (var promote = new NpgsqlCommand("""
                UPDATE recon_matches
                SET state='active', active_generation=2, active_instance_id='server-new'
                WHERE match_id=@m AND environment_id=@e
                  AND state='active' AND active_generation=1 AND active_instance_id='server-old'
                """, connection))
            {
                promote.Parameters.AddWithValue("m", matchId);
                promote.Parameters.AddWithValue("e", environmentId);
                Assert.Equal(1, await promote.ExecuteNonQueryAsync());
            }

            await using (var staleServerWrite = new NpgsqlCommand("""
                UPDATE recon_matches SET last_heartbeat_utc=now()
                WHERE match_id=@m AND environment_id=@e
                  AND state='active' AND active_generation=1 AND active_instance_id='server-old'
                """, connection))
            {
                staleServerWrite.Parameters.AddWithValue("m", matchId);
                staleServerWrite.Parameters.AddWithValue("e", environmentId);
                Assert.Equal(0, await staleServerWrite.ExecuteNonQueryAsync());
            }

            await using (var read = new NpgsqlCommand("""
                SELECT sequence, active_generation, active_instance_id
                FROM recon_checkpoints JOIN recon_matches USING(match_id, environment_id)
                WHERE match_id=@m AND environment_id=@e
                """, connection))
            {
                read.Parameters.AddWithValue("m", matchId);
                read.Parameters.AddWithValue("e", environmentId);
                await using var reader = await read.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal(10, reader.GetInt32(0));
                Assert.Equal(2, reader.GetInt32(1));
                Assert.Equal("server-new", reader.GetString(2));
            }

            // Two recovery workers may observe the same stale match. The conditional
            // UPDATE must reserve exactly one next generation.
            await using (var insertRace = new NpgsqlCommand("""
                INSERT INTO recon_matches
                (match_id, environment_id, state, active_generation, active_instance_id,
                 public_ip, external_port, last_heartbeat_utc, updated_at_utc)
                VALUES (@m,@e,'active',7,'server-race-old','127.0.0.1',7979,
                        now() - interval '1 minute',now())
                """, connection))
            {
                insertRace.Parameters.AddWithValue("m", concurrentMatchId);
                insertRace.Parameters.AddWithValue("e", environmentId);
                Assert.Equal(1, await insertRace.ExecuteNonQueryAsync());
            }

            var reservations = await Task.WhenAll(
                TryReserveRecovery(dataSource, concurrentMatchId, environmentId, 7),
                TryReserveRecovery(dataSource, concurrentMatchId, environmentId, 7));
            Assert.Equal(1, reservations.Count(reserved => reserved));
            await using (var verifyReservation = new NpgsqlCommand("""
                SELECT state, pending_generation, pending_instance_id, allocation_attempts
                FROM recon_matches WHERE match_id=@m AND environment_id=@e
                """, connection))
            {
                verifyReservation.Parameters.AddWithValue("m", concurrentMatchId);
                verifyReservation.Parameters.AddWithValue("e", environmentId);
                await using var reader = await verifyReservation.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal("recovering", reader.GetString(0));
                Assert.Equal(8, reader.GetInt32(1));
                Assert.Equal("allocating", reader.GetString(2));
                Assert.Equal(1, reader.GetInt32(3));
            }

            // A transient provider failure releases the reservation for a bounded retry.
            await using (var release = new NpgsqlCommand("""
                UPDATE recon_matches SET state='active', pending_generation=NULL,
                  pending_instance_id=NULL, recovery_started_at_utc=NULL, updated_at_utc=now()
                WHERE match_id=@m AND environment_id=@e AND state='recovering'
                  AND allocation_attempts=1
                """, connection))
            {
                release.Parameters.AddWithValue("m", concurrentMatchId);
                release.Parameters.AddWithValue("e", environmentId);
                Assert.Equal(1, await release.ExecuteNonQueryAsync());
            }
            var retry = await TryReserveRecovery(dataSource, concurrentMatchId, environmentId, 7);
            Assert.True(retry);
            await using (var verifyRetry = new NpgsqlCommand("""
                SELECT state, allocation_attempts, pending_generation
                FROM recon_matches WHERE match_id=@m AND environment_id=@e
                """, connection))
            {
                verifyRetry.Parameters.AddWithValue("m", concurrentMatchId);
                verifyRetry.Parameters.AddWithValue("e", environmentId);
                await using var reader = await verifyRetry.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal("recovering", reader.GetString(0));
                Assert.Equal(2, reader.GetInt32(1));
                Assert.Equal(8, reader.GetInt32(2));
            }

            // Concurrent Cloud Code invocations for the same host/party must create
            // exactly one durable reservation, even across separate database connections.
            var partyReservations = await Task.WhenAll(
                TryReserveParty(dataSource, environmentId, "host-race", "party-race"),
                TryReserveParty(dataSource, environmentId, "host-race", "party-race"));
            Assert.Equal(1, partyReservations.Count(reserved => reserved));
            await using (var verifyParty = new NpgsqlCommand("""
                SELECT count(*) FROM recon_matchmaking_reservations
                WHERE environment_id=@e AND host_player_id='host-race'
                  AND status IN ('reserved','creating','uncertain','created')
                """, connection))
            {
                verifyParty.Parameters.AddWithValue("e", environmentId);
                Assert.Equal(1L, (long)(await verifyParty.ExecuteScalarAsync())!);
            }

            // A second party cannot reserve while the first reservation is uncertain:
            // uncertain is intentionally still an active lock, not an auto-expiring lease.
            var competingParty = await TryReserveParty(dataSource, environmentId, "host-race", "party-other");
            Assert.False(competingParty);

            // Manual reconciliation must atomically resolve a stuck reservation and
            // persist operator/evidence metadata in the audit table.
            var foundReservation = await CreatePartyReservation(
                dataSource, environmentId, "host-reconcile-found", "party-reconcile-found");
            var noneReservation = await CreatePartyReservation(
                dataSource, environmentId, "host-reconcile-none", "party-reconcile-none");
            var reconciliationIds = new[] { foundReservation, noneReservation };
            await MarkReservationUncertain(dataSource, foundReservation);
            await MarkReservationUncertain(dataSource, noneReservation);
            await ResolveReservationForTest(dataSource, foundReservation, environmentId,
                "host-reconcile-found", "party-reconcile-found", "created", "ticket-verified-123",
                "ticket-found", "operator-test", "matchmaker-ticket-inspection-123");
            await ResolveReservationForTest(dataSource, noneReservation, environmentId,
                "host-reconcile-none", "party-reconcile-none", "released", null,
                "no-ticket-confirmed", "operator-test", "incident-no-ticket-456");

            await using (var verifyAudit = new NpgsqlCommand("""
                SELECT r.status, r.ticket_id, a.resolution, a.operator_id, a.evidence_reference
                FROM recon_matchmaking_reservations r
                JOIN recon_matchmaking_reconciliation_audit a USING(reservation_id)
                WHERE r.reservation_id=@id
                """, connection))
            {
                verifyAudit.Parameters.AddWithValue("id", foundReservation);
                await using var reader = await verifyAudit.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal("created", reader.GetString(0));
                Assert.Equal("ticket-verified-123", reader.GetString(1));
                Assert.Equal("ticket-found", reader.GetString(2));
                Assert.Equal("operator-test", reader.GetString(3));
                Assert.Equal("matchmaker-ticket-inspection-123", reader.GetString(4));
            }
            await using (var verifyNoTicket = new NpgsqlCommand("""
                SELECT r.status, r.ticket_id, a.resolution
                FROM recon_matchmaking_reservations r
                JOIN recon_matchmaking_reconciliation_audit a USING(reservation_id)
                WHERE r.reservation_id=@id
                """, connection))
            {
                verifyNoTicket.Parameters.AddWithValue("id", noneReservation);
                await using var reader = await verifyNoTicket.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal("released", reader.GetString(0));
                Assert.True(reader.IsDBNull(1));
                Assert.Equal("no-ticket-confirmed", reader.GetString(2));
            }

            await using (var mutationAttempt = new NpgsqlCommand("""
                UPDATE recon_matchmaking_reconciliation_audit
                SET evidence_reference='tampered'
                WHERE reservation_id=@id
                """, connection))
            {
                mutationAttempt.Parameters.AddWithValue("id", foundReservation);
                await Assert.ThrowsAsync<PostgresException>(
                    async () => await mutationAttempt.ExecuteNonQueryAsync());
            }
        }
        finally
        {
            // Audit rows reference reservations; remove audit rows first.
            await using (var dropAuditTrigger = new NpgsqlCommand("""
                DROP TRIGGER IF EXISTS trg_recon_mm_reconciliation_audit_immutable
                  ON recon_matchmaking_reconciliation_audit
                """, connection))
                await dropAuditTrigger.ExecuteNonQueryAsync();
            try
            {
                await using var auditCleanup = new NpgsqlCommand("""
                    DELETE FROM recon_matchmaking_reconciliation_audit
                    WHERE reservation_id IN (
                        SELECT reservation_id FROM recon_matchmaking_reservations
                        WHERE environment_id=@e AND host_player_id IN
                          ('host-reconcile-found','host-reconcile-none'))
                    """, connection);
                auditCleanup.Parameters.AddWithValue("e", environmentId);
                await auditCleanup.ExecuteNonQueryAsync();
            }
            finally
            {
                await using var restoreAuditTrigger = new NpgsqlCommand("""
                    CREATE TRIGGER trg_recon_mm_reconciliation_audit_immutable
                      BEFORE UPDATE OR DELETE ON recon_matchmaking_reconciliation_audit
                      FOR EACH ROW EXECUTE FUNCTION recon_prevent_reconciliation_audit_mutation()
                    """, connection);
                await restoreAuditTrigger.ExecuteNonQueryAsync();
            }
            await using (var reconciliationCleanup = new NpgsqlCommand("""
                DELETE FROM recon_matchmaking_reservations
                WHERE environment_id=@e AND host_player_id IN
                  ('host-reconcile-found','host-reconcile-none')
                """, connection))
            {
                reconciliationCleanup.Parameters.AddWithValue("e", environmentId);
                await reconciliationCleanup.ExecuteNonQueryAsync();
            }
            await using var cleanup = new NpgsqlCommand(
                "DELETE FROM recon_matches WHERE match_id=@m AND environment_id=@e", connection);
            cleanup.Parameters.AddWithValue("m", matchId);
            cleanup.Parameters.AddWithValue("e", environmentId);
            await cleanup.ExecuteNonQueryAsync();
            await using (var reservationCleanup = new NpgsqlCommand(
                "DELETE FROM recon_matchmaking_reservations WHERE environment_id=@e AND host_player_id='host-race'", connection))
            {
                reservationCleanup.Parameters.AddWithValue("e", environmentId);
                await reservationCleanup.ExecuteNonQueryAsync();
            }
            await using var raceCleanup = new NpgsqlCommand(
                "DELETE FROM recon_matches WHERE match_id=@m AND environment_id=@e", connection);
            raceCleanup.Parameters.AddWithValue("m", concurrentMatchId);
            raceCleanup.Parameters.AddWithValue("e", environmentId);
            await raceCleanup.ExecuteNonQueryAsync();
        }
    }

    private static async Task<Guid> CreatePartyReservation(
        NpgsqlDataSource dataSource, string environmentId, string hostPlayerId, string partySessionId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO recon_matchmaking_reservations
              (environment_id, host_player_id, party_session_id, roster_hash, status,
               lease_token, lease_expires_at_utc, created_at_utc, updated_at_utc)
            VALUES (@e,@h,@p,repeat('b',64),'reserved','reservation-token',
                    now()+interval '30 seconds',now(),now())
            RETURNING reservation_id
            """, connection);
        command.Parameters.AddWithValue("e", environmentId);
        command.Parameters.AddWithValue("h", hostPlayerId);
        command.Parameters.AddWithValue("p", partySessionId);
        return (Guid)(await command.ExecuteScalarAsync())!;
    }

    private static async Task MarkReservationUncertain(NpgsqlDataSource dataSource, Guid reservationId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE recon_matchmaking_reservations
            SET status='uncertain', lease_token=NULL, lease_expires_at_utc=NULL, updated_at_utc=now()
            WHERE reservation_id=@id AND status='reserved'
            """, connection);
        command.Parameters.AddWithValue("id", reservationId);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private static async Task ResolveReservationForTest(
        NpgsqlDataSource dataSource, Guid reservationId, string environmentId,
        string hostPlayerId, string partySessionId, string targetStatus, string? ticketId,
        string resolution, string operatorId, string evidenceReference)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await using (var update = new NpgsqlCommand("""
            UPDATE recon_matchmaking_reservations
            SET status=@target, ticket_id=@ticket, updated_at_utc=now()
            WHERE reservation_id=@id AND environment_id=@e AND host_player_id=@h
              AND party_session_id=@p AND status IN ('creating','uncertain')
            """, connection, tx))
        {
            update.Parameters.AddWithValue("target", targetStatus);
            update.Parameters.AddWithValue("ticket", (object?)ticketId ?? DBNull.Value);
            update.Parameters.AddWithValue("id", reservationId);
            update.Parameters.AddWithValue("e", environmentId);
            update.Parameters.AddWithValue("h", hostPlayerId);
            update.Parameters.AddWithValue("p", partySessionId);
            Assert.Equal(1, await update.ExecuteNonQueryAsync());
        }
        await using (var audit = new NpgsqlCommand("""
            INSERT INTO recon_matchmaking_reconciliation_audit
              (reservation_id, environment_id, host_player_id, party_session_id,
               operator_id, resolution, ticket_id, evidence_reference, created_at_utc)
            VALUES (@id,@e,@h,@p,@operator,@resolution,@ticket,@evidence,now())
            """, connection, tx))
        {
            audit.Parameters.AddWithValue("id", reservationId);
            audit.Parameters.AddWithValue("e", environmentId);
            audit.Parameters.AddWithValue("h", hostPlayerId);
            audit.Parameters.AddWithValue("p", partySessionId);
            audit.Parameters.AddWithValue("operator", operatorId);
            audit.Parameters.AddWithValue("resolution", resolution);
            audit.Parameters.AddWithValue("ticket", (object?)ticketId ?? DBNull.Value);
            audit.Parameters.AddWithValue("evidence", evidenceReference);
            Assert.Equal(1, await audit.ExecuteNonQueryAsync());
        }
        await tx.CommitAsync();
    }

    private static async Task<bool> TryReserveParty(
        NpgsqlDataSource dataSource, string environmentId, string hostPlayerId, string partySessionId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO recon_matchmaking_reservations
              (environment_id, host_player_id, party_session_id, roster_hash, status,
               lease_token, lease_expires_at_utc, created_at_utc, updated_at_utc)
            VALUES (@e,@h,@p,repeat('a',64),'reserved','reservation-token',
                    now()+interval '30 seconds',now(),now())
            ON CONFLICT DO NOTHING
            RETURNING reservation_id
            """, connection);
        command.Parameters.AddWithValue("e", environmentId);
        command.Parameters.AddWithValue("h", hostPlayerId);
        command.Parameters.AddWithValue("p", partySessionId);
        return await command.ExecuteScalarAsync() is not null;
    }

    private static async Task<bool> TryReserveRecovery(
        NpgsqlDataSource dataSource, string matchId, string environmentId, int activeGeneration)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE recon_matches SET state='recovering', pending_generation=@next,
              pending_instance_id='allocating', allocation_attempts=allocation_attempts+1,
              recovery_started_at_utc=now(), updated_at_utc=now()
            WHERE match_id=@m AND environment_id=@e AND state='active'
              AND allocation_attempts < 3 AND active_generation=@current
              AND last_heartbeat_utc < now() - interval '15 seconds'
            RETURNING match_id
            """, connection);
        command.Parameters.AddWithValue("next", activeGeneration + 1);
        command.Parameters.AddWithValue("m", matchId);
        command.Parameters.AddWithValue("e", environmentId);
        command.Parameters.AddWithValue("current", activeGeneration);
        return await command.ExecuteScalarAsync() is not null;
    }

    private static async Task<int> WriteCheckpoint(
        NpgsqlConnection connection, string matchId, string environmentId, int sequence)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO recon_checkpoints(match_id, environment_id, sequence, envelope, updated_at_utc)
            VALUES (@m,@e,@s,@b,now())
            ON CONFLICT (match_id, environment_id) DO UPDATE
            SET sequence=EXCLUDED.sequence, envelope=EXCLUDED.envelope, updated_at_utc=now()
            WHERE recon_checkpoints.sequence < EXCLUDED.sequence
            """, connection);
        command.Parameters.AddWithValue("m", matchId);
        command.Parameters.AddWithValue("e", environmentId);
        command.Parameters.AddWithValue("s", sequence);
        command.Parameters.AddWithValue("b", System.Text.Encoding.UTF8.GetBytes("{}"));
        return await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task EdgegapAllocationJournalBlocksDuplicatesAndAuditsOperatorResolution()
    {
        var connectionString = Environment.GetEnvironmentVariable("RECON_TEST_DATABASE");
        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "RECON_TEST_DATABASE must point to an isolated PostgreSQL test database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        await using var connection = await dataSource.OpenConnectionAsync();
        var schemaPath = Path.Combine(AppContext.BaseDirectory, "schema.sql");
        await using (var schema = new NpgsqlCommand(await File.ReadAllTextAsync(schemaPath), connection))
            await schema.ExecuteNonQueryAsync();

        var foundMatch = "edgegap_found_" + Guid.NewGuid().ToString("N");
        var noneMatch = "edgegap_none_" + Guid.NewGuid().ToString("N");
        const string rosterHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

        foreach (var match in new[] { foundMatch, noneMatch })
            {
                await using var insert = new NpgsqlCommand("""
                    INSERT INTO recon_edgegap_allocations
                      (match_id, roster_hash, status, created_at_utc, updated_at_utc)
                    VALUES (@m,@r,'creating',now(),now())
                    """, connection);
                insert.Parameters.AddWithValue("m", match);
                insert.Parameters.AddWithValue("r", rosterHash);
                Assert.Equal(1, await insert.ExecuteNonQueryAsync());
            }

            await using (var duplicate = new NpgsqlCommand("""
                INSERT INTO recon_edgegap_allocations
                  (match_id, roster_hash, status, created_at_utc, updated_at_utc)
                VALUES (@m,@r,'creating',now(),now())
                ON CONFLICT (match_id) DO NOTHING
                """, connection))
            {
                duplicate.Parameters.AddWithValue("m", foundMatch);
                duplicate.Parameters.AddWithValue("r", rosterHash);
                Assert.Equal(0, await duplicate.ExecuteNonQueryAsync());
            }

            await using (var markUncertain = new NpgsqlCommand("""
                UPDATE recon_edgegap_allocations SET status='uncertain', updated_at_utc=now()
                WHERE match_id=@m AND status='creating'
                """, connection))
            {
                markUncertain.Parameters.AddWithValue("m", foundMatch);
                Assert.Equal(1, await markUncertain.ExecuteNonQueryAsync());
            }

            await using (var resolveFound = new NpgsqlCommand("""
                UPDATE recon_edgegap_allocations SET status='created',
                  provider_request_id='edgegap-request-' || @suffix, updated_at_utc=now()
                WHERE match_id=@m AND roster_hash=@r AND status='uncertain'
                """, connection))
            {
                resolveFound.Parameters.AddWithValue("suffix", Guid.NewGuid().ToString("N"));
                resolveFound.Parameters.AddWithValue("m", foundMatch);
                resolveFound.Parameters.AddWithValue("r", rosterHash);
                Assert.Equal(1, await resolveFound.ExecuteNonQueryAsync());
            }

            var requestId = "";
            await using (var read = new NpgsqlCommand("""
                SELECT provider_request_id FROM recon_edgegap_allocations WHERE match_id=@m
                """, connection))
            {
                read.Parameters.AddWithValue("m", foundMatch);
                requestId = (string)(await read.ExecuteScalarAsync())!;
            }

            await using (var audit = new NpgsqlCommand("""
                INSERT INTO recon_edgegap_allocation_audit
                  (match_id, operator_id, resolution, provider_request_id, evidence_reference, created_at_utc)
                VALUES (@m,'operator-test','deployment-found',@id,'edgegap-dashboard-check',now())
                """, connection))
            {
                audit.Parameters.AddWithValue("m", foundMatch);
                audit.Parameters.AddWithValue("id", requestId);
                Assert.Equal(1, await audit.ExecuteNonQueryAsync());
            }

            await using (var markNoneUncertain = new NpgsqlCommand("""
                UPDATE recon_edgegap_allocations SET status='uncertain', updated_at_utc=now()
                WHERE match_id=@m AND status='creating'
                """, connection))
            {
                markNoneUncertain.Parameters.AddWithValue("m", noneMatch);
                Assert.Equal(1, await markNoneUncertain.ExecuteNonQueryAsync());
            }
            await using (var resolveNone = new NpgsqlCommand("""
                UPDATE recon_edgegap_allocations SET status='rejected', updated_at_utc=now()
                WHERE match_id=@m AND status='uncertain'
                """, connection))
            {
                resolveNone.Parameters.AddWithValue("m", noneMatch);
                Assert.Equal(1, await resolveNone.ExecuteNonQueryAsync());
            }
            await using (var auditNone = new NpgsqlCommand("""
                INSERT INTO recon_edgegap_allocation_audit
                  (match_id, operator_id, resolution, provider_request_id, evidence_reference, created_at_utc)
                VALUES (@m,'operator-test','no-deployment-confirmed',NULL,'edgegap-dashboard-no-deployment',now())
                """, connection))
            {
                auditNone.Parameters.AddWithValue("m", noneMatch);
                Assert.Equal(1, await auditNone.ExecuteNonQueryAsync());
            }

            await using (var mutation = new NpgsqlCommand("""
                UPDATE recon_edgegap_allocation_audit SET evidence_reference='tampered'
                WHERE match_id=@m
                """, connection))
            {
                mutation.Parameters.AddWithValue("m", foundMatch);
                await Assert.ThrowsAsync<PostgresException>(async () => await mutation.ExecuteNonQueryAsync());
            }

            await using (var verify = new NpgsqlCommand("""
                SELECT
                  (SELECT status FROM recon_edgegap_allocations WHERE match_id=@found),
                  (SELECT status FROM recon_edgegap_allocations WHERE match_id=@none),
                  (SELECT count(*) FROM recon_edgegap_allocation_audit WHERE match_id IN (@found,@none))
                """, connection))
            {
                verify.Parameters.AddWithValue("found", foundMatch);
                verify.Parameters.AddWithValue("none", noneMatch);
                await using var reader = await verify.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal("created", reader.GetString(0));
                Assert.Equal("rejected", reader.GetString(1));
                Assert.Equal(2L, reader.GetInt64(2));
            }
    }

    [Fact]
    public async Task MatchCompletionResultIsUniqueAndEdgegapStopQueueRetriesDurably()
    {
        var connectionString = Environment.GetEnvironmentVariable("RECON_TEST_DATABASE");
        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "RECON_TEST_DATABASE must point to an isolated PostgreSQL test database.");

        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        await using var connection = await dataSource.OpenConnectionAsync();
        var schemaPath = Path.Combine(AppContext.BaseDirectory, "schema.sql");
        await using (var schema = new NpgsqlCommand(await File.ReadAllTextAsync(schemaPath), connection))
            await schema.ExecuteNonQueryAsync();

        var matchId = "test_complete_" + Guid.NewGuid().ToString("N");
        var deploymentId = "test_deploy_" + Guid.NewGuid().ToString("N");
        const string environmentId = "test";
        await using (var match = new NpgsqlCommand("""
            INSERT INTO recon_matches
              (match_id, environment_id, state, active_generation, active_instance_id,
               public_ip, external_port, last_heartbeat_utc, updated_at_utc)
            VALUES (@m,@e,'active',1,@d,'127.0.0.1',7979,now(),now())
            """, connection))
        {
            match.Parameters.AddWithValue("m", matchId);
            match.Parameters.AddWithValue("e", environmentId);
            match.Parameters.AddWithValue("d", deploymentId);
            Assert.Equal(1, await match.ExecuteNonQueryAsync());
        }

        await using (var result = new NpgsqlCommand("""
            INSERT INTO recon_match_results
              (match_id, environment_id, server_instance_id, server_generation, match_sequence,
               winner_network_id, alive_players, participants_at_start, completed_at_utc)
            VALUES (@m,@e,@d,1,3,42,1,12,now())
            """, connection))
        {
            result.Parameters.AddWithValue("m", matchId);
            result.Parameters.AddWithValue("e", environmentId);
            result.Parameters.AddWithValue("d", deploymentId);
            Assert.Equal(1, await result.ExecuteNonQueryAsync());
        }

        await using (var duplicate = new NpgsqlCommand("""
            INSERT INTO recon_match_results
              (match_id, environment_id, server_instance_id, server_generation, match_sequence,
               winner_network_id, alive_players, participants_at_start, completed_at_utc)
            VALUES (@m,@e,@d,1,3,42,1,12,now())
            """, connection))
        {
            duplicate.Parameters.AddWithValue("m", matchId);
            duplicate.Parameters.AddWithValue("e", environmentId);
            duplicate.Parameters.AddWithValue("d", deploymentId);
            await Assert.ThrowsAsync<PostgresException>(() => duplicate.ExecuteNonQueryAsync());
        }

        await using (var enqueue = new NpgsqlCommand("""
            INSERT INTO recon_edgegap_stop_queue
              (deployment_id, match_id, environment_id, reason, status, attempts, created_at_utc, updated_at_utc)
            VALUES (@d,@m,@e,'match-completed','pending',0,now(),now())
            ON CONFLICT (deployment_id) DO NOTHING
            """, connection))
        {
            enqueue.Parameters.AddWithValue("d", deploymentId);
            enqueue.Parameters.AddWithValue("m", matchId);
            enqueue.Parameters.AddWithValue("e", environmentId);
            Assert.Equal(1, await enqueue.ExecuteNonQueryAsync());
            Assert.Equal(0, await enqueue.ExecuteNonQueryAsync());
        }

        await using (var retry = new NpgsqlCommand("""
            UPDATE recon_edgegap_stop_queue SET attempts=attempts+1, last_error='temporary provider error', next_attempt_at_utc=now() + make_interval(secs => LEAST(300, 3 * (1 << LEAST(attempts,7))))
            WHERE deployment_id=@d AND status='pending'
            """, connection))
        {
            retry.Parameters.AddWithValue("d", deploymentId);
            Assert.Equal(1, await retry.ExecuteNonQueryAsync());
        }

        await using (var stopped = new NpgsqlCommand("""
            UPDATE recon_edgegap_stop_queue SET status='stopped', stopped_at_utc=now(), last_error=NULL
            WHERE deployment_id=@d AND status='pending' AND attempts=1
            """, connection))
        {
            stopped.Parameters.AddWithValue("d", deploymentId);
            Assert.Equal(1, await stopped.ExecuteNonQueryAsync());
        }

        await using var verify = new NpgsqlCommand("""
            SELECT r.winner_network_id, q.status, q.attempts, q.stopped_at_utc IS NOT NULL, q.next_attempt_at_utc > q.created_at_utc
            FROM recon_match_results r JOIN recon_edgegap_stop_queue q
              ON q.match_id=r.match_id AND q.environment_id=r.environment_id
            WHERE r.match_id=@m AND r.environment_id=@e
            """, connection);
        verify.Parameters.AddWithValue("m", matchId);
        verify.Parameters.AddWithValue("e", environmentId);
        await using var reader = await verify.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(42, reader.GetInt32(0));
        Assert.Equal("stopped", reader.GetString(1));
        Assert.Equal(1, reader.GetInt32(2));
        Assert.True(reader.GetBoolean(3));
        Assert.True(reader.GetBoolean(4));
    }

}
