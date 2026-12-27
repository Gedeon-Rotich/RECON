-- Apply once to an existing RECON coordinator database.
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
