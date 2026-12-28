-- Durable per-player match results and authenticated-player history.

-- Immutable, generation-fenced per-player result batches and account history.
CREATE TABLE IF NOT EXISTS recon_match_participant_batches (
  match_id text NOT NULL,
  environment_id text NOT NULL,
  server_instance_id text NOT NULL,
  server_generation integer NOT NULL CHECK (server_generation > 0),
  match_sequence integer NOT NULL CHECK (match_sequence >= 0),
  winner_player_id text NULL,
  alive_players integer NOT NULL CHECK (alive_players BETWEEN 0 AND 100),
  participants_at_start integer NOT NULL CHECK (participants_at_start BETWEEN 1 AND 100),
  payload_sha256 char(64) NOT NULL CHECK (payload_sha256 ~ '^[0-9a-f]{64}$'),
  submitted_at_utc timestamptz NOT NULL,
  PRIMARY KEY (match_id, environment_id),
  FOREIGN KEY (match_id, environment_id)
    REFERENCES recon_matches(match_id, environment_id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS recon_match_participant_results (
  match_id text NOT NULL,
  environment_id text NOT NULL,
  player_id text NOT NULL CHECK (length(player_id) BETWEEN 1 AND 64),
  squad_id integer NOT NULL CHECK (squad_id BETWEEN 0 AND 100),
  network_id integer NOT NULL CHECK (network_id >= 0),
  kills integer NOT NULL CHECK (kills BETWEEN 0 AND 100),
  damage_dealt double precision NOT NULL CHECK (damage_dealt >= 0 AND damage_dealt <= 100000000),
  damage_received double precision NOT NULL CHECK (damage_received >= 0 AND damage_received <= 100000000),
  elimination_sequence integer NOT NULL CHECK (elimination_sequence >= 0),
  was_eliminated boolean NOT NULL,
  was_connected boolean NOT NULL,
  is_winner boolean NOT NULL,
  placement integer NOT NULL CHECK (placement BETWEEN 0 AND 100),
  PRIMARY KEY (match_id, environment_id, player_id),
  FOREIGN KEY (match_id, environment_id)
    REFERENCES recon_match_participant_batches(match_id, environment_id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_match_participant_network
  ON recon_match_participant_results(match_id, environment_id, network_id)
  WHERE network_id > 0;
CREATE INDEX IF NOT EXISTS ix_recon_player_match_history
  ON recon_match_participant_results(player_id, match_id, environment_id);
