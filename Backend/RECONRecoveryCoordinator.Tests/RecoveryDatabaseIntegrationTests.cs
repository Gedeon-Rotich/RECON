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
        }
        finally
        {
            await using var cleanup = new NpgsqlCommand(
                "DELETE FROM recon_matches WHERE match_id=@m AND environment_id=@e", connection);
            cleanup.Parameters.AddWithValue("m", matchId);
            cleanup.Parameters.AddWithValue("e", environmentId);
            await cleanup.ExecuteNonQueryAsync();
        }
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
