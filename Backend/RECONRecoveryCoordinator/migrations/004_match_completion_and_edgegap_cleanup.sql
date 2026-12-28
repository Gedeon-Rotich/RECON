-- Authoritative match completion and durable Edgegap deployment cleanup.
CREATE TABLE IF NOT EXISTS recon_match_results (
  match_id text NOT NULL,
  environment_id text NOT NULL,
  server_instance_id text NOT NULL,
  server_generation integer NOT NULL CHECK (server_generation > 0),
  match_sequence integer NOT NULL CHECK (match_sequence >= 0),
  winner_network_id integer NOT NULL CHECK (winner_network_id >= 0),
  alive_players integer NOT NULL CHECK (alive_players BETWEEN 0 AND 100),
  participants_at_start integer NOT NULL CHECK (participants_at_start BETWEEN 0 AND 100),
  completed_at_utc timestamptz NOT NULL,
  PRIMARY KEY (match_id, environment_id),
  FOREIGN KEY (match_id, environment_id)
    REFERENCES recon_matches(match_id, environment_id)
);

CREATE TABLE IF NOT EXISTS recon_edgegap_stop_queue (
  deployment_id text PRIMARY KEY,
  match_id text NOT NULL,
  environment_id text NOT NULL,
  reason text NOT NULL CHECK (reason IN ('match-completed','server-aborted')),
  status text NOT NULL CHECK (status IN ('pending','stopped')),
  attempts integer NOT NULL DEFAULT 0 CHECK (attempts >= 0),
  last_error text NULL,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  next_attempt_at_utc timestamptz NOT NULL DEFAULT now(),
  stopped_at_utc timestamptz NULL,
  CHECK ((status = 'stopped') = (stopped_at_utc IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_stop_queue_pending
  ON recon_edgegap_stop_queue(status, created_at_utc);
