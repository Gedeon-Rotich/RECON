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

    [Fact]
    public async Task ProgressionLedgerAwardsMatchXpOnlyOnce()
    {
        var connectionString = Environment.GetEnvironmentVariable("RECON_TEST_DATABASE");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));
        await using var dataSource = NpgsqlDataSource.Create(connectionString!);
        await using var connection = await dataSource.OpenConnectionAsync();
        var schemaPath = Path.Combine(AppContext.BaseDirectory, "schema.sql");
        await using (var schema = new NpgsqlCommand(await File.ReadAllTextAsync(schemaPath), connection))
            await schema.ExecuteNonQueryAsync();

        string matchId = "progression_" + Guid.NewGuid().ToString("N");
        const string environmentId = "test";
        const string playerId = "progression-player";
        try
        {
            await using (var match = new NpgsqlCommand("""
                INSERT INTO recon_matches
                  (match_id, environment_id, state, active_generation, active_instance_id,
                   public_ip, external_port, last_heartbeat_utc, updated_at_utc)
                VALUES (@m,@e,'closed',1,'server-progress','127.0.0.1',7979,now(),now())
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
                VALUES (@m,@e,'server-progress',1,1,@p,1,1,@hash,now())
                """, connection))
            {
                batch.Parameters.AddWithValue("m", matchId);
                batch.Parameters.AddWithValue("e", environmentId);
                batch.Parameters.AddWithValue("p", playerId);
                batch.Parameters.AddWithValue("hash", new string('b',64));
                await batch.ExecuteNonQueryAsync();
            }
            await using (var participant = new NpgsqlCommand("""
                INSERT INTO recon_match_participant_results
                  (match_id, environment_id, player_id, squad_id, network_id, kills,
                   damage_dealt, damage_received, elimination_sequence, was_eliminated,
                   was_connected, is_winner, placement)
                VALUES (@m,@e,@p,0,44,4,800,200,0,false,true,true,1)
                """, connection))
            {
                participant.Parameters.AddWithValue("m", matchId);
                participant.Parameters.AddWithValue("e", environmentId);
                participant.Parameters.AddWithValue("p", playerId);
                await participant.ExecuteNonQueryAsync();
            }

            async Task<bool> ApplyAward()
            {
                await using var tx = await connection.BeginTransactionAsync();
                await using var ledger = new NpgsqlCommand("""
                    INSERT INTO recon_player_progression_awards
                      (match_id, environment_id, player_id, participation_xp, kill_xp,
                       placement_xp, xp_awarded, awarded_at_utc)
                    VALUES (@m,@e,@p,100,200,250,550,now())
                    ON CONFLICT (match_id, environment_id, player_id) DO NOTHING
                    RETURNING xp_awarded
                    """, connection, tx);
                ledger.Parameters.AddWithValue("m", matchId);
                ledger.Parameters.AddWithValue("e", environmentId);
                ledger.Parameters.AddWithValue("p", playerId);
                bool inserted = await ledger.ExecuteScalarAsync() is not null;
                if (inserted)
                {
                    await using var account = new NpgsqlCommand("""
                        INSERT INTO recon_player_progression
                          (player_id,total_xp,account_level,updated_at_utc)
                        VALUES (@p,550,2,now())
                        ON CONFLICT (player_id) DO UPDATE
                          SET total_xp=recon_player_progression.total_xp+EXCLUDED.total_xp,
                              updated_at_utc=now()
                        """, connection, tx);
                    account.Parameters.AddWithValue("p", playerId);
                    await account.ExecuteNonQueryAsync();
                }
                await tx.CommitAsync();
                return inserted;
            }

            Assert.True(await ApplyAward());
            Assert.False(await ApplyAward());
            await using var verify = new NpgsqlCommand("""
                SELECT total_xp, account_level,
                  (SELECT count(*) FROM recon_player_progression_awards
                   WHERE match_id=@m AND environment_id=@e AND player_id=@p)
                FROM recon_player_progression WHERE player_id=@p
                """, connection);
            verify.Parameters.AddWithValue("m", matchId);
            verify.Parameters.AddWithValue("e", environmentId);
            verify.Parameters.AddWithValue("p", playerId);
            await using var reader = await verify.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(550L, reader.GetInt64(0));
            Assert.Equal(2, reader.GetInt32(1));
            Assert.Equal(1L, reader.GetInt64(2));
        }
        finally
        {
            await using var cleanup = new NpgsqlCommand(
                "DELETE FROM recon_matches WHERE match_id=@m AND environment_id=@e", connection);
            cleanup.Parameters.AddWithValue("m", matchId);
            cleanup.Parameters.AddWithValue("e", environmentId);
            await cleanup.ExecuteNonQueryAsync();
            await using var deleteAccount = new NpgsqlCommand(
                "DELETE FROM recon_player_progression WHERE player_id=@p", connection);
            deleteAccount.Parameters.AddWithValue("p", playerId);
            await deleteAccount.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task PlayerMedalsAndCosmeticOwnershipPersistAndEquipBySlot()
    {
        var cs=Environment.GetEnvironmentVariable("RECON_TEST_DATABASE");Assert.False(string.IsNullOrWhiteSpace(cs));
        await using var ds=NpgsqlDataSource.Create(cs!);await using var c=await ds.OpenConnectionAsync();
        await using(var schema=new NpgsqlCommand(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory,"schema.sql")),c))await schema.ExecuteNonQueryAsync();
        const string p="medal-inventory-test";
        try{
          await using(var q=new NpgsqlCommand("INSERT INTO recon_player_career_stats(player_id,matches_played,victories,total_kills,total_damage_dealt,updated_at_utc) VALUES(@p,10,1,100,12000,now())",c)){q.Parameters.AddWithValue("p",p);await q.ExecuteNonQueryAsync();}
          await using(var q=new NpgsqlCommand("INSERT INTO recon_player_achievements(player_id,achievement_code,highest_tier,progress,next_target,unlocked_at_utc,updated_at_utc) VALUES(@p,'confirmed_eliminations',2,100,500,now(),now())",c)){q.Parameters.AddWithValue("p",p);await q.ExecuteNonQueryAsync();}
          await using(var q=new NpgsqlCommand("INSERT INTO recon_player_cosmetics(player_id,item_id,grant_source,granted_at_utc) SELECT @p,item_id,'account-level',now() FROM recon_cosmetic_catalog WHERE item_id='operator_field_standard'",c)){q.Parameters.AddWithValue("p",p);Assert.Equal(1,await q.ExecuteNonQueryAsync());}
          await using(var q=new NpgsqlCommand("INSERT INTO recon_player_equipped_cosmetics(player_id,slot,item_id,equipped_at_utc) VALUES(@p,'operator_skin','operator_field_standard',now())",c)){q.Parameters.AddWithValue("p",p);await q.ExecuteNonQueryAsync();}
          await using var verify=new NpgsqlCommand("""
            SELECT s.matches_played,a.highest_tier,o.item_id,e.slot FROM recon_player_career_stats s
            JOIN recon_player_achievements a ON a.player_id=s.player_id
            JOIN recon_player_cosmetics o ON o.player_id=s.player_id
            JOIN recon_player_equipped_cosmetics e ON e.player_id=o.player_id AND e.item_id=o.item_id WHERE s.player_id=@p
            """,c);verify.Parameters.AddWithValue("p",p);await using var r=await verify.ExecuteReaderAsync();
          Assert.True(await r.ReadAsync());Assert.Equal(10L,r.GetInt64(0));Assert.Equal(2,r.GetInt32(1));
          Assert.Equal("operator_field_standard",r.GetString(2));Assert.Equal("operator_skin",r.GetString(3));
        }finally{
          await using var q=new NpgsqlCommand("""
            DELETE FROM recon_player_equipped_cosmetics WHERE player_id=@p;
            DELETE FROM recon_player_cosmetics WHERE player_id=@p;
            DELETE FROM recon_player_achievements WHERE player_id=@p;
            DELETE FROM recon_player_career_stats WHERE player_id=@p;
            """,c);q.Parameters.AddWithValue("p",p);await q.ExecuteNonQueryAsync();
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
