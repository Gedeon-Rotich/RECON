-- Authenticated RECON account profile and permanent, case-insensitive callsign.
CREATE TABLE IF NOT EXISTS recon_player_profiles (
  player_id text PRIMARY KEY CHECK (length(player_id) BETWEEN 1 AND 64),
  username varchar(16) NOT NULL CHECK (username ~ '^[A-Za-z0-9][A-Za-z0-9_]{2,15}$'),
  username_normalized varchar(16) NOT NULL UNIQUE,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK (username_normalized = lower(username))
);
