using Npgsql;
using Xunit;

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
        }
        finally
        {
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
}
