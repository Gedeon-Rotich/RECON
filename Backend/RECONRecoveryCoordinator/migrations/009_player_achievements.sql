CREATE TABLE IF NOT EXISTS recon_player_career_stats(
 player_id text PRIMARY KEY CHECK(length(player_id) BETWEEN 1 AND 64),
 matches_played bigint NOT NULL DEFAULT 0 CHECK(matches_played>=0),
 victories bigint NOT NULL DEFAULT 0 CHECK(victories>=0),
 total_kills bigint NOT NULL DEFAULT 0 CHECK(total_kills>=0),
 total_damage_dealt double precision NOT NULL DEFAULT 0 CHECK(total_damage_dealt>=0),
 updated_at_utc timestamptz NOT NULL
);
CREATE TABLE IF NOT EXISTS recon_player_achievements(
 player_id text NOT NULL CHECK(length(player_id) BETWEEN 1 AND 64),
 achievement_code text NOT NULL CHECK(achievement_code IN('combat_veteran','confirmed_eliminations','battle_champion','damage_dealer')),
 highest_tier integer NOT NULL DEFAULT 0 CHECK(highest_tier BETWEEN 0 AND 3),
 progress bigint NOT NULL DEFAULT 0 CHECK(progress>=0),next_target bigint NOT NULL DEFAULT 0 CHECK(next_target>=0),
 unlocked_at_utc timestamptz NULL,updated_at_utc timestamptz NOT NULL,
 PRIMARY KEY(player_id,achievement_code),CHECK((highest_tier=0)=(unlocked_at_utc IS NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_player_achievements_player ON recon_player_achievements(player_id,highest_tier DESC,achievement_code);
