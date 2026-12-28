using Npgsql;
using Xunit;

[Collection("RECON PostgreSQL")]
public sealed class MatchParticipantResultDatabaseTests
{
    [Fact]
    public async Task ParticipantBatchEnforcesUniquePlayerAndNetworkIdentity()
    {
        var connectionString = Environment.GetEnvironmentVariable("RECON_TEST_DATABASE");
        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "RECON_TEST_DATABASE must point to an isolated PostgreSQL test database.");
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        await using var connection = await dataSource.OpenConnectionAsync();
        var schemaPath = Path.Combine(AppContext.BaseDirectory, "schema.sql");
        await using (var schema = new NpgsqlCommand(await File.ReadAllTextAsync(schemaPath), connection))
            await schema.ExecuteNonQueryAsync();

        string matchId = "participant_" + Guid.NewGuid().ToString("N");
        const string environmentId = "test";
        try
        {
            await using (var match = new NpgsqlCommand("""
                INSERT INTO recon_matches
                  (match_id, environment_id, state, active_generation, active_instance_id,
                   public_ip, external_port, last_heartbeat_utc, updated_at_utc)
                VALUES (@m,@e,'active',3,'server-current','127.0.0.1',7979,now(),now())
                """, connection))
            {
                match.Parameters.AddWithValue("m", matchId);
                match.Parameters.AddWithValue("e", environmentId);
                await match.ExecuteNonQueryAsync();
            }
            await using (var batch = new NpgsqlCommand("""
                INSERT INTO recon_match_participant_batches
                  (match_id, environment_id, server_instance_id, server_generation,
                   match_sequence, winner_player_id, alive_players, participants_at_start,
                   payload_sha256, submitted_at_utc)
                VALUES (@m,@e,'server-current',3,1,'player-a',1,2,@hash,now())
                """, connection))
            {
                batch.Parameters.AddWithValue("m", matchId);
                batch.Parameters.AddWithValue("e", environmentId);
                batch.Parameters.AddWithValue("hash", new string('a', 64));
                await batch.ExecuteNonQueryAsync();
            }
            await InsertParticipant(connection, matchId, environmentId, "player-a", 11, true);
            await InsertParticipant(connection, matchId, environmentId, "player-b", 12, false);
            await using (var history = new NpgsqlCommand("""
                SELECT count(*) FROM recon_match_participant_results
                WHERE match_id=@m AND environment_id=@e
                """, connection))
            {
                history.Parameters.AddWithValue("m", matchId);
                history.Parameters.AddWithValue("e", environmentId);
                Assert.Equal(2L, (long)(await history.ExecuteScalarAsync())!);
            }
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertParticipant(connection, matchId, environmentId, "player-a", 13, false));
            await Assert.ThrowsAsync<PostgresException>(() =>
                InsertParticipant(connection, matchId, environmentId, "player-c", 11, false));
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

    private static async Task InsertParticipant(NpgsqlConnection connection, string matchId,
        string environmentId, string playerId, int networkId, bool winner)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO recon_match_participant_results
              (match_id, environment_id, player_id, squad_id, network_id, kills,
               damage_dealt, damage_received, elimination_sequence, was_eliminated,
               was_connected, is_winner, placement)
            VALUES (@m,@e,@player,1,@network,0,0,0,0,false,true,@winner,0)
            """, connection);
        command.Parameters.AddWithValue("m", matchId);
        command.Parameters.AddWithValue("e", environmentId);
        command.Parameters.AddWithValue("player", playerId);
        command.Parameters.AddWithValue("network", networkId);
        command.Parameters.AddWithValue("winner", winner);
        await command.ExecuteNonQueryAsync();
    }
}
