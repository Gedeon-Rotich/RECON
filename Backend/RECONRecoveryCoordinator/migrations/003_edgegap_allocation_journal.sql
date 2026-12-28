-- Durable idempotency journal for Matchmaker -> Edgegap allocations.
-- Apply once before deploying the updated Cloud Code allocator module.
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
