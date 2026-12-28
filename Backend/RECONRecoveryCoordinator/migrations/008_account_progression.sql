-- Persistent account XP and immutable per-match award ledger.
CREATE TABLE IF NOT EXISTS recon_player_progression (
  player_id text PRIMARY KEY CHECK (length(player_id) BETWEEN 1 AND 64),
  total_xp bigint NOT NULL DEFAULT 0 CHECK (total_xp >= 0),
  account_level integer NOT NULL DEFAULT 1 CHECK (account_level BETWEEN 1 AND 100),
  updated_at_utc timestamptz NOT NULL
);

CREATE TABLE IF NOT EXISTS recon_player_progression_awards (
  match_id text NOT NULL,
  environment_id text NOT NULL,
  player_id text NOT NULL,
  participation_xp integer NOT NULL CHECK (participation_xp >= 0),
  kill_xp integer NOT NULL CHECK (kill_xp >= 0),
  placement_xp integer NOT NULL CHECK (placement_xp >= 0),
  xp_awarded integer NOT NULL CHECK (xp_awarded = participation_xp + kill_xp + placement_xp),
  awarded_at_utc timestamptz NOT NULL,
  PRIMARY KEY (match_id, environment_id, player_id),
  FOREIGN KEY (match_id, environment_id, player_id)
    REFERENCES recon_match_participant_results(match_id, environment_id, player_id) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ix_recon_progression_awards_player
  ON recon_player_progression_awards(player_id, awarded_at_utc DESC);
