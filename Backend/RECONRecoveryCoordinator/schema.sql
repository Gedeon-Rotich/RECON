CREATE TABLE IF NOT EXISTS recon_matches (
  match_id text NOT NULL,
  environment_id text NOT NULL,
  state text NOT NULL CHECK (state IN ('active','recovering','closed')),
  active_generation integer NOT NULL,
  active_instance_id text NOT NULL,
  pending_generation integer NULL,
  pending_instance_id text NULL,
  edgegap_request_id text NULL,
  edgegap_pending_request_id text NULL,
  public_ip text NULL,
  external_port integer NULL,
  latitude double precision NULL,
  longitude double precision NULL,
  last_heartbeat_utc timestamptz NOT NULL,
  recovery_started_at_utc timestamptz NULL,
  allocation_attempts integer NOT NULL DEFAULT 0 CHECK (allocation_attempts BETWEEN 0 AND 3),
  updated_at_utc timestamptz NOT NULL,
  PRIMARY KEY (match_id, environment_id)
);

CREATE TABLE IF NOT EXISTS recon_checkpoints (
  match_id text NOT NULL,
  environment_id text NOT NULL,
  sequence integer NOT NULL CHECK (sequence > 0),
  envelope bytea NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  PRIMARY KEY (match_id, environment_id),
  FOREIGN KEY (match_id, environment_id)
    REFERENCES recon_matches(match_id, environment_id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS ix_recon_matches_heartbeat
  ON recon_matches(state, last_heartbeat_utc);

-- Idempotent migration for databases created before bounded allocation retries.
ALTER TABLE recon_matches ADD COLUMN IF NOT EXISTS allocation_attempts integer NOT NULL DEFAULT 0;
