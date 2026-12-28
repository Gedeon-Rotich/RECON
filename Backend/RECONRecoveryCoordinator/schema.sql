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


CREATE TABLE IF NOT EXISTS recon_matchmaking_reservations (
  reservation_id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  environment_id text NOT NULL,
  host_player_id text NOT NULL,
  party_session_id text NOT NULL,
  roster_hash text NOT NULL CHECK (roster_hash ~ '^[0-9a-f]{64}
  status text NOT NULL CHECK (status IN ('reserved','creating','uncertain','created','released')),
  lease_token text NULL,
  lease_expires_at_utc timestamptz NULL,
  ticket_id text NULL,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK ((status = 'created') = (ticket_id IS NOT NULL))
);

-- A host can have only one live ticket/reservation, and a party can only be
-- reserved once, even when two Cloud Code invocations race.
CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_active_host
  ON recon_matchmaking_reservations(environment_id, host_player_id)
  WHERE status IN ('reserved','creating','uncertain','created');
CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_active_party
  ON recon_matchmaking_reservations(environment_id, party_session_id)
  WHERE status IN ('reserved','creating','uncertain','created');
CREATE INDEX IF NOT EXISTS ix_recon_mm_party_status
  ON recon_matchmaking_reservations(environment_id, party_session_id, status);


-- Append-only operator audit for manual matchmaking reservation reconciliation.
CREATE TABLE IF NOT EXISTS recon_matchmaking_reconciliation_audit (
  audit_id bigserial PRIMARY KEY,
  reservation_id uuid NOT NULL,
  environment_id text NOT NULL,
  host_player_id text NOT NULL,
  party_session_id text NOT NULL,
  operator_id text NOT NULL,
  resolution text NOT NULL CHECK (resolution IN ('ticket-found','no-ticket-confirmed')),
  ticket_id text NULL,
  evidence_reference text NOT NULL,
  created_at_utc timestamptz NOT NULL,
  CHECK ((resolution = 'ticket-found') = (ticket_id IS NOT NULL)),
  FOREIGN KEY (reservation_id) REFERENCES recon_matchmaking_reservations(reservation_id)
);

CREATE INDEX IF NOT EXISTS ix_recon_mm_reconciliation_audit_reservation
  ON recon_matchmaking_reconciliation_audit(reservation_id, created_at_utc DESC);

CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_ticket_id
  ON recon_matchmaking_reservations(ticket_id) WHERE ticket_id IS NOT NULL;

CREATE OR REPLACE FUNCTION recon_prevent_reconciliation_audit_mutation()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'RECON matchmaking reconciliation audit records are immutable';
END;
$$;

DROP TRIGGER IF EXISTS trg_recon_mm_reconciliation_audit_immutable
  ON recon_matchmaking_reconciliation_audit;
CREATE TRIGGER trg_recon_mm_reconciliation_audit_immutable
  BEFORE UPDATE OR DELETE ON recon_matchmaking_reconciliation_audit
  FOR EACH ROW EXECUTE FUNCTION recon_prevent_reconciliation_audit_mutation();

-- Durable idempotency journal for Matchmaker -> Edgegap deployments.
-- Rows in 'creating' or 'uncertain' are deliberately never auto-retried.
CREATE TABLE IF NOT EXISTS recon_edgegap_allocations (
  match_id text PRIMARY KEY,
  roster_hash text NOT NULL CHECK (roster_hash ~ '^[0-9a-f]{64}
  status text NOT NULL CHECK (status IN ('creating','uncertain','created','rejected')),
  provider_request_id text NULL UNIQUE,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK ((status = 'created') = (provider_request_id IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_allocations_status
  ON recon_edgegap_allocations(status, created_at_utc);
),
  status text NOT NULL CHECK (status IN ('reserved','creating','uncertain','created','released')),
  lease_token text NULL,
  lease_expires_at_utc timestamptz NULL,
  ticket_id text NULL,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK ((status = 'created') = (ticket_id IS NOT NULL))
);

-- A host can have only one live ticket/reservation, and a party can only be
-- reserved once, even when two Cloud Code invocations race.
CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_active_host
  ON recon_matchmaking_reservations(environment_id, host_player_id)
  WHERE status IN ('reserved','creating','uncertain','created');
CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_active_party
  ON recon_matchmaking_reservations(environment_id, party_session_id)
  WHERE status IN ('reserved','creating','uncertain','created');
CREATE INDEX IF NOT EXISTS ix_recon_mm_party_status
  ON recon_matchmaking_reservations(environment_id, party_session_id, status);


-- Append-only operator audit for manual matchmaking reservation reconciliation.
CREATE TABLE IF NOT EXISTS recon_matchmaking_reconciliation_audit (
  audit_id bigserial PRIMARY KEY,
  reservation_id uuid NOT NULL,
  environment_id text NOT NULL,
  host_player_id text NOT NULL,
  party_session_id text NOT NULL,
  operator_id text NOT NULL,
  resolution text NOT NULL CHECK (resolution IN ('ticket-found','no-ticket-confirmed')),
  ticket_id text NULL,
  evidence_reference text NOT NULL,
  created_at_utc timestamptz NOT NULL,
  CHECK ((resolution = 'ticket-found') = (ticket_id IS NOT NULL)),
  FOREIGN KEY (reservation_id) REFERENCES recon_matchmaking_reservations(reservation_id)
);

CREATE INDEX IF NOT EXISTS ix_recon_mm_reconciliation_audit_reservation
  ON recon_matchmaking_reconciliation_audit(reservation_id, created_at_utc DESC);

CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_ticket_id
  ON recon_matchmaking_reservations(ticket_id) WHERE ticket_id IS NOT NULL;

CREATE OR REPLACE FUNCTION recon_prevent_reconciliation_audit_mutation()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'RECON matchmaking reconciliation audit records are immutable';
END;
$$;

DROP TRIGGER IF EXISTS trg_recon_mm_reconciliation_audit_immutable
  ON recon_matchmaking_reconciliation_audit;
CREATE TRIGGER trg_recon_mm_reconciliation_audit_immutable
  BEFORE UPDATE OR DELETE ON recon_matchmaking_reconciliation_audit
  FOR EACH ROW EXECUTE FUNCTION recon_prevent_reconciliation_audit_mutation();

-- Durable idempotency journal for Matchmaker -> Edgegap deployments.
-- Rows in 'creating' or 'uncertain' are deliberately never auto-retried.
CREATE TABLE IF NOT EXISTS recon_edgegap_allocations (
  match_id text PRIMARY KEY,
  roster_hash text NOT NULL CHECK (roster_hash ~ '^[0-9a-f]{64}
  status text NOT NULL CHECK (status IN ('creating','uncertain','created','rejected')),
  provider_request_id text NULL UNIQUE,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK ((status = 'created') = (provider_request_id IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_allocations_status
  ON recon_edgegap_allocations(status, created_at_utc);

CREATE TABLE IF NOT EXISTS recon_edgegap_allocation_audit (
  audit_id bigserial PRIMARY KEY,
  match_id text NOT NULL REFERENCES recon_edgegap_allocations(match_id),
  operator_id text NOT NULL,
  resolution text NOT NULL CHECK (resolution IN ('deployment-found','no-deployment-confirmed')),
  provider_request_id text NULL,
  evidence_reference text NOT NULL,
  created_at_utc timestamptz NOT NULL,
  CHECK ((resolution = 'deployment-found') = (provider_request_id IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_allocation_audit_match
  ON recon_edgegap_allocation_audit(match_id, created_at_utc DESC);
CREATE OR REPLACE FUNCTION recon_prevent_edgegap_allocation_audit_mutation()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'RECON Edgegap allocation audit records are immutable';
END;
$$;
DROP TRIGGER IF EXISTS trg_recon_edgegap_allocation_audit_immutable
  ON recon_edgegap_allocation_audit;
CREATE TRIGGER trg_recon_edgegap_allocation_audit_immutable
  BEFORE UPDATE OR DELETE ON recon_edgegap_allocation_audit
  FOR EACH ROW EXECUTE FUNCTION recon_prevent_edgegap_allocation_audit_mutation();
),
  status text NOT NULL CHECK (status IN ('creating','uncertain','created','rejected')),
  provider_request_id text NULL UNIQUE,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK ((status = 'created') = (provider_request_id IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_allocations_status
  ON recon_edgegap_allocations(status, created_at_utc);
),
  status text NOT NULL CHECK (status IN ('reserved','creating','uncertain','created','released')),
  lease_token text NULL,
  lease_expires_at_utc timestamptz NULL,
  ticket_id text NULL,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK ((status = 'created') = (ticket_id IS NOT NULL))
);

-- A host can have only one live ticket/reservation, and a party can only be
-- reserved once, even when two Cloud Code invocations race.
CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_active_host
  ON recon_matchmaking_reservations(environment_id, host_player_id)
  WHERE status IN ('reserved','creating','uncertain','created');
CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_active_party
  ON recon_matchmaking_reservations(environment_id, party_session_id)
  WHERE status IN ('reserved','creating','uncertain','created');
CREATE INDEX IF NOT EXISTS ix_recon_mm_party_status
  ON recon_matchmaking_reservations(environment_id, party_session_id, status);


-- Append-only operator audit for manual matchmaking reservation reconciliation.
CREATE TABLE IF NOT EXISTS recon_matchmaking_reconciliation_audit (
  audit_id bigserial PRIMARY KEY,
  reservation_id uuid NOT NULL,
  environment_id text NOT NULL,
  host_player_id text NOT NULL,
  party_session_id text NOT NULL,
  operator_id text NOT NULL,
  resolution text NOT NULL CHECK (resolution IN ('ticket-found','no-ticket-confirmed')),
  ticket_id text NULL,
  evidence_reference text NOT NULL,
  created_at_utc timestamptz NOT NULL,
  CHECK ((resolution = 'ticket-found') = (ticket_id IS NOT NULL)),
  FOREIGN KEY (reservation_id) REFERENCES recon_matchmaking_reservations(reservation_id)
);

CREATE INDEX IF NOT EXISTS ix_recon_mm_reconciliation_audit_reservation
  ON recon_matchmaking_reconciliation_audit(reservation_id, created_at_utc DESC);

CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_ticket_id
  ON recon_matchmaking_reservations(ticket_id) WHERE ticket_id IS NOT NULL;

CREATE OR REPLACE FUNCTION recon_prevent_reconciliation_audit_mutation()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'RECON matchmaking reconciliation audit records are immutable';
END;
$$;

DROP TRIGGER IF EXISTS trg_recon_mm_reconciliation_audit_immutable
  ON recon_matchmaking_reconciliation_audit;
CREATE TRIGGER trg_recon_mm_reconciliation_audit_immutable
  BEFORE UPDATE OR DELETE ON recon_matchmaking_reconciliation_audit
  FOR EACH ROW EXECUTE FUNCTION recon_prevent_reconciliation_audit_mutation();

-- Durable idempotency journal for Matchmaker -> Edgegap deployments.
-- Rows in 'creating' or 'uncertain' are deliberately never auto-retried.
CREATE TABLE IF NOT EXISTS recon_edgegap_allocations (
  match_id text PRIMARY KEY,
  roster_hash char(64) NOT NULL,
  status text NOT NULL CHECK (status IN ('creating','uncertain','created','rejected')),
  provider_request_id text NULL UNIQUE,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK ((status = 'created') = (provider_request_id IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_allocations_status
  ON recon_edgegap_allocations(status, created_at_utc);

CREATE TABLE IF NOT EXISTS recon_edgegap_allocation_audit (
  audit_id bigserial PRIMARY KEY,
  match_id text NOT NULL REFERENCES recon_edgegap_allocations(match_id),
  operator_id text NOT NULL,
  resolution text NOT NULL CHECK (resolution IN ('deployment-found','no-deployment-confirmed')),
  provider_request_id text NULL,
  evidence_reference text NOT NULL,
  created_at_utc timestamptz NOT NULL,
  CHECK ((resolution = 'deployment-found') = (provider_request_id IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_allocation_audit_match
  ON recon_edgegap_allocation_audit(match_id, created_at_utc DESC);
CREATE OR REPLACE FUNCTION recon_prevent_edgegap_allocation_audit_mutation()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'RECON Edgegap allocation audit records are immutable';
END;
$$;
DROP TRIGGER IF EXISTS trg_recon_edgegap_allocation_audit_immutable
  ON recon_edgegap_allocation_audit;
CREATE TRIGGER trg_recon_edgegap_allocation_audit_immutable
  BEFORE UPDATE OR DELETE ON recon_edgegap_allocation_audit
  FOR EACH ROW EXECUTE FUNCTION recon_prevent_edgegap_allocation_audit_mutation();
),
  status text NOT NULL CHECK (status IN ('creating','uncertain','created','rejected')),
  provider_request_id text NULL UNIQUE,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK ((status = 'created') = (provider_request_id IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_allocations_status
  ON recon_edgegap_allocations(status, created_at_utc);

CREATE TABLE IF NOT EXISTS recon_edgegap_allocation_audit (
  audit_id bigserial PRIMARY KEY,
  match_id text NOT NULL REFERENCES recon_edgegap_allocations(match_id),
  operator_id text NOT NULL,
  resolution text NOT NULL CHECK (resolution IN ('deployment-found','no-deployment-confirmed')),
  provider_request_id text NULL,
  evidence_reference text NOT NULL,
  created_at_utc timestamptz NOT NULL,
  CHECK ((resolution = 'deployment-found') = (provider_request_id IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_allocation_audit_match
  ON recon_edgegap_allocation_audit(match_id, created_at_utc DESC);
CREATE OR REPLACE FUNCTION recon_prevent_edgegap_allocation_audit_mutation()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'RECON Edgegap allocation audit records are immutable';
END;
$$;
DROP TRIGGER IF EXISTS trg_recon_edgegap_allocation_audit_immutable
  ON recon_edgegap_allocation_audit;
CREATE TRIGGER trg_recon_edgegap_allocation_audit_immutable
  BEFORE UPDATE OR DELETE ON recon_edgegap_allocation_audit
  FOR EACH ROW EXECUTE FUNCTION recon_prevent_edgegap_allocation_audit_mutation();
),
  status text NOT NULL CHECK (status IN ('creating','uncertain','created','rejected')),
  provider_request_id text NULL UNIQUE,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK ((status = 'created') = (provider_request_id IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_allocations_status
  ON recon_edgegap_allocations(status, created_at_utc);
),
  status text NOT NULL CHECK (status IN ('reserved','creating','uncertain','created','released')),
  lease_token text NULL,
  lease_expires_at_utc timestamptz NULL,
  ticket_id text NULL,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK ((status = 'created') = (ticket_id IS NOT NULL))
);

-- A host can have only one live ticket/reservation, and a party can only be
-- reserved once, even when two Cloud Code invocations race.
CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_active_host
  ON recon_matchmaking_reservations(environment_id, host_player_id)
  WHERE status IN ('reserved','creating','uncertain','created');
CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_active_party
  ON recon_matchmaking_reservations(environment_id, party_session_id)
  WHERE status IN ('reserved','creating','uncertain','created');
CREATE INDEX IF NOT EXISTS ix_recon_mm_party_status
  ON recon_matchmaking_reservations(environment_id, party_session_id, status);


-- Append-only operator audit for manual matchmaking reservation reconciliation.
CREATE TABLE IF NOT EXISTS recon_matchmaking_reconciliation_audit (
  audit_id bigserial PRIMARY KEY,
  reservation_id uuid NOT NULL,
  environment_id text NOT NULL,
  host_player_id text NOT NULL,
  party_session_id text NOT NULL,
  operator_id text NOT NULL,
  resolution text NOT NULL CHECK (resolution IN ('ticket-found','no-ticket-confirmed')),
  ticket_id text NULL,
  evidence_reference text NOT NULL,
  created_at_utc timestamptz NOT NULL,
  CHECK ((resolution = 'ticket-found') = (ticket_id IS NOT NULL)),
  FOREIGN KEY (reservation_id) REFERENCES recon_matchmaking_reservations(reservation_id)
);

CREATE INDEX IF NOT EXISTS ix_recon_mm_reconciliation_audit_reservation
  ON recon_matchmaking_reconciliation_audit(reservation_id, created_at_utc DESC);

CREATE UNIQUE INDEX IF NOT EXISTS ux_recon_mm_ticket_id
  ON recon_matchmaking_reservations(ticket_id) WHERE ticket_id IS NOT NULL;

CREATE OR REPLACE FUNCTION recon_prevent_reconciliation_audit_mutation()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'RECON matchmaking reconciliation audit records are immutable';
END;
$$;

DROP TRIGGER IF EXISTS trg_recon_mm_reconciliation_audit_immutable
  ON recon_matchmaking_reconciliation_audit;
CREATE TRIGGER trg_recon_mm_reconciliation_audit_immutable
  BEFORE UPDATE OR DELETE ON recon_matchmaking_reconciliation_audit
  FOR EACH ROW EXECUTE FUNCTION recon_prevent_reconciliation_audit_mutation();

-- Durable idempotency journal for Matchmaker -> Edgegap deployments.
-- Rows in 'creating' or 'uncertain' are deliberately never auto-retried.
CREATE TABLE IF NOT EXISTS recon_edgegap_allocations (
  match_id text PRIMARY KEY,
  roster_hash char(64) NOT NULL,
  status text NOT NULL CHECK (status IN ('creating','uncertain','created','rejected')),
  provider_request_id text NULL UNIQUE,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK ((status = 'created') = (provider_request_id IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_allocations_status
  ON recon_edgegap_allocations(status, created_at_utc);

CREATE TABLE IF NOT EXISTS recon_edgegap_allocation_audit (
  audit_id bigserial PRIMARY KEY,
  match_id text NOT NULL REFERENCES recon_edgegap_allocations(match_id),
  operator_id text NOT NULL,
  resolution text NOT NULL CHECK (resolution IN ('deployment-found','no-deployment-confirmed')),
  provider_request_id text NULL,
  evidence_reference text NOT NULL,
  created_at_utc timestamptz NOT NULL,
  CHECK ((resolution = 'deployment-found') = (provider_request_id IS NOT NULL))
);
CREATE INDEX IF NOT EXISTS ix_recon_edgegap_allocation_audit_match
  ON recon_edgegap_allocation_audit(match_id, created_at_utc DESC);
CREATE OR REPLACE FUNCTION recon_prevent_edgegap_allocation_audit_mutation()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'RECON Edgegap allocation audit records are immutable';
END;
$$;
DROP TRIGGER IF EXISTS trg_recon_edgegap_allocation_audit_immutable
  ON recon_edgegap_allocation_audit;
CREATE TRIGGER trg_recon_edgegap_allocation_audit_immutable
  BEFORE UPDATE OR DELETE ON recon_edgegap_allocation_audit
  FOR EACH ROW EXECUTE FUNCTION recon_prevent_edgegap_allocation_audit_mutation();
