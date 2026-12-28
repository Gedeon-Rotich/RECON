-- Durable idempotency journal for Matchmaker -> Edgegap allocations.
-- Apply once before deploying the updated Cloud Code allocator module.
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
