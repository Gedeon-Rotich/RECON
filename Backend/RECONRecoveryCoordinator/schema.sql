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
  roster_hash char(64) NOT NULL,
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
  roster_hash text NOT NULL CHECK (roster_hash ~ '^[0-9a-f]{64}$'),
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


-- Authoritative match completion result and durable Edgegap deployment cleanup.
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
CREATE INDEX IF NOT EXISTS ix_recon_leaderboard_match_squad
  ON recon_match_participant_results(match_id, environment_id, squad_id, placement);

-- Authenticated RECON account profile and permanent, case-insensitive callsign.
CREATE TABLE IF NOT EXISTS recon_player_profiles (
  player_id text PRIMARY KEY CHECK (length(player_id) BETWEEN 1 AND 64),
  username varchar(16) NOT NULL CHECK (username ~ '^[A-Za-z0-9][A-Za-z0-9_]{2,15}$'),
  username_normalized varchar(16) NOT NULL UNIQUE,
  created_at_utc timestamptz NOT NULL,
  updated_at_utc timestamptz NOT NULL,
  CHECK (username_normalized = lower(username))
);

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

CREATE TABLE IF NOT EXISTS recon_cosmetic_catalog(
 item_id text PRIMARY KEY CHECK(item_id ~ '^[a-z0-9_]{3,64}$'),
 slot text NOT NULL CHECK(slot IN('operator_skin','weapon_skin','parachute','banner','emblem')),
 display_name text NOT NULL,description text NOT NULL,
 rarity text NOT NULL CHECK(rarity IN('common','rare','epic','legendary')),
 required_level integer NOT NULL CHECK(required_level BETWEEN 1 AND 100),asset_key text NOT NULL,enabled boolean NOT NULL DEFAULT true
);
CREATE TABLE IF NOT EXISTS recon_player_cosmetics(
 player_id text NOT NULL CHECK(length(player_id) BETWEEN 1 AND 64),
 item_id text NOT NULL REFERENCES recon_cosmetic_catalog(item_id),
 grant_source text NOT NULL CHECK(grant_source IN('account-level','achievement','seasonal','admin-grant')),
 granted_at_utc timestamptz NOT NULL,PRIMARY KEY(player_id,item_id)
);
CREATE INDEX IF NOT EXISTS ix_recon_player_cosmetics_player ON recon_player_cosmetics(player_id,granted_at_utc DESC);
CREATE TABLE IF NOT EXISTS recon_player_equipped_cosmetics(
 player_id text NOT NULL CHECK(length(player_id) BETWEEN 1 AND 64),
 slot text NOT NULL CHECK(slot IN('operator_skin','weapon_skin','parachute','banner','emblem')),
 item_id text NOT NULL,equipped_at_utc timestamptz NOT NULL,PRIMARY KEY(player_id,slot),
 FOREIGN KEY(player_id,item_id) REFERENCES recon_player_cosmetics(player_id,item_id) ON DELETE CASCADE
);
INSERT INTO recon_cosmetic_catalog(item_id,slot,display_name,description,rarity,required_level,asset_key,enabled) VALUES
 ('operator_field_standard','operator_skin','Field Standard','Standard RECON field operator appearance.','common',1,'operator/field_standard',true),
 ('banner_recruit','banner','Recruit Banner','A clean starter profile banner.','common',1,'banner/recruit',true),
 ('emblem_first_contact','emblem','First Contact','Starter RECON insignia for your profile.','common',1,'emblem/first_contact',true),
 ('weapon_carbon','weapon_skin','Carbon Finish','Dark carbon finish for a supported rifle.','rare',3,'weapon/carbon',true),
 ('parachute_recon_wings','parachute','RECON Wings','A RECON-branded parachute appearance.','rare',5,'parachute/recon_wings',true),
 ('operator_urban_sentinel','operator_skin','Urban Sentinel','Urban operator uniform appearance.','epic',10,'operator/urban_sentinel',true),
 ('weapon_arctic','weapon_skin','Arctic Pattern','Cold-weather rifle appearance.','epic',15,'weapon/arctic',true),
 ('banner_veteran','banner','Veteran Banner','A profile banner for experienced operators.','epic',20,'banner/veteran',true),
 ('parachute_solar_trail','parachute','Solar Descent','A bright parachute trail appearance.','legendary',30,'parachute/solar_descent',true)
ON CONFLICT(item_id) DO NOTHING;
