# RECON Recovery Coordinator

A .NET 8 + PostgreSQL service implementing the HTTPS contract used by the Unity dedicated server and Cloud Code recovery lookup.

## What it does

- Validates server heartbeats against Edgegap's deployment status API, including app/version, public IPv4 and mapped UDP port.
- Stores match generation, active/pending deployment IDs, lease timestamps and the last Edgegap location in PostgreSQL.
- Exposes fenced checkpoint GET/PUT/DELETE routes. A pending replacement may read the checkpoint, but only the active generation may write or delete it. DELETE removes checkpoint data only; it does not close the match or stop the server. The separate completion endpoint records the result and queues provider shutdown. The service validates the checkpoint HMAC, schema, match/environment identity, sequence and 45-second age before accepting a write.
- Exposes the read-only recovery assignment route for Cloud Code.
- Detects a missing 15-second heartbeat and requests a replacement deployment in the same match identity and region, with at most three allocation attempts and a 10-second retry backoff after transient provider failures.
- Injects the same Matchmaker match ID, Unity service credentials, HMAC secret and checkpoint API credentials into the replacement.
- Requires the replacement to load a valid checkpoint before its listener starts.

## Required environment variables

- `DATABASE_CONNECTION_STRING`: Npgsql PostgreSQL connection string, for example `Host=db;Database=recon;Username=recon;Password=...;SSL Mode=Require`.
- `RECON_SERVER_API_TOKEN`: long random bearer token for dedicated servers (heartbeat/checkpoint read-write).
- `RECON_RECOVERY_LOOKUP_API_TOKEN`: separate read-only bearer token for Cloud Code recovery lookup.
- `RECON_MATCHMAKING_API_URL`: public HTTPS base URL of this coordinator, stored in Unity Secret Manager for Cloud Code.
- `RECON_MATCHMAKING_API_TOKEN`: separate 32+ character bearer token used only by the trusted Cloud Code matchmaking script to call the private reservation API. Store it in Unity Secret Manager as `RECON_MATCHMAKING_API_TOKEN`; never expose it to clients or dedicated servers.
- `RECON_MATCHMAKING_RECONCILIATION_TOKEN`: separate 32+ character operator-only bearer token for inspecting and resolving stuck `creating`/`uncertain` reservations. Keep it in an operator secret manager; never put it in Unity, Cloud Code, game clients or the Edgegap server.
- `RECON_EDGEGAP_JOURNAL_API_TOKEN`: separate 32+ character bearer token used by the trusted Unity Cloud Code Edgegap allocator to journal initial deployments with this coordinator.
- `RECON_EDGEGAP_RECONCILIATION_TOKEN`: separate 32+ character operator-only bearer token for inspecting and resolving uncertain Edgegap allocations. Keep it in an operator secret manager; never put it in Unity, Cloud Code, game clients or the Edgegap server. All six coordinator API tokens must be distinct and at least 32 UTF-8 bytes.
- `RECON_CHECKPOINT_API_URL`: public HTTPS base URL of this service.
- `RECON_ADMISSION_HMAC_SECRET`: same 32+ byte signing secret used by dedicated servers.
- `EDGEGAP_API_TOKEN`, `EDGEGAP_APPLICATION`, `EDGEGAP_VERSION`, optional `EDGEGAP_PORT_NAME` (default `gameport`).
- `UNITY_PROJECT_ID`, `UNITY_SERVICE_ACCOUNT_KEY_ID`, `UNITY_SERVICE_ACCOUNT_SECRET`. The exact Unity environment ID is carried per match and injected into each replacement.

The coordinator's Edgegap management token and Unity service-account secret stay only in the coordinator. The initial-allocation Cloud Code module separately reads its own `EDGEGAP_API_TOKEN` from Unity Secret Manager; that token must be different from the coordinator token. The server API token and admission HMAC secret are injected as hidden variables into the replacement allocation. Cloud Code receives the read-only recovery-lookup token, matchmaking reservation token and Edgegap journal token only where needed; none is exposed to clients. Both reconciliation tokens are reserved for trusted operators and must not be shared with Cloud Code.

## Run locally

1. For a new database, create an empty PostgreSQL database; the Compose initialization mounts the current `schema.sql` and creates the complete current schema on the first volume initialization. For an existing database, take and verify a backup, then apply migrations `002_matchmaking_reconciliation.sql`, `003_edgegap_allocation_journal.sql`, and `004_match_completion_and_edgegap_cleanup.sql`, and `005_match_participant_results.sql`, `006_persistent_leaderboards.sql`, and `007_player_profiles.sql` in order before deploying this coordinator version. Migration 002 assumes the matchmaking reservation table from the earlier schema already exists.
2. Set every variable in `.env.example` to a fresh value. The six API tokens must be distinct random values of at least 32 UTF-8 bytes. `RECON_ADMISSION_HMAC_SECRET` is a separate shared 32+ byte secret. Never commit `.env` or paste secrets into GitHub issues or chat.
3. Run `dotnet restore RECON.RecoveryCoordinator.csproj`, `dotnet publish RECON.RecoveryCoordinator.csproj -c Release -o publish`, then build the Docker image.
4. Expose the service over HTTPS through a managed TLS load balancer or reverse proxy. Configure its readiness probe to call `/readyz` and remove the instance from traffic on HTTP 503; `/healthz` is only a process liveness check and does not prove PostgreSQL is reachable. Do not expose the container's plain HTTP port directly to the internet. Keep PostgreSQL private and persistent.
5. Set `RECON_CHECKPOINT_API_URL` to the public HTTPS coordinator URL. Configure Cloud Code secrets `RECON_CHECKPOINT_API_URL`, `RECON_RECOVERY_LOOKUP_API_TOKEN`, `RECON_MATCHMAKING_API_URL`, `RECON_MATCHMAKING_API_TOKEN`, `RECON_EDGEGAP_JOURNAL_API_URL`, and `RECON_EDGEGAP_JOURNAL_API_TOKEN` as required by the respective scripts/modules. Keep both reconciliation tokens in an operator-only secret manager.


## Existing-database migration order

The Compose initialization script runs `schema.sql` only when PostgreSQL initializes a brand-new data volume. It does **not** upgrade an existing named volume. Before upgrading an existing environment:

1. Stop coordinator writes or place the service in maintenance mode.
2. Take a PostgreSQL backup and verify that it can be restored.
3. Apply, in order, `migrations/002_matchmaking_reconciliation.sql`, `migrations/003_edgegap_allocation_journal.sql`, `migrations/004_match_completion_and_edgegap_cleanup.sql`, and `migrations/005_match_participant_results.sql`, `migrations/006_persistent_leaderboards.sql`, and `migrations/007_player_profiles.sql`. Migration 002 assumes the base matchmaking reservation table is already present.
4. Start the new coordinator image and check `/healthz` for process liveness, `/readyz` for database-backed readiness, and the stop/reconciliation queues.
5. Keep the prior image and backup until a restore drill has succeeded.

For a local Compose deployment, run each migration from this directory using:
```sh
docker compose exec -T db psql -v ON_ERROR_STOP=1 -U recon -d recon < migrations/002_matchmaking_reconciliation.sql
docker compose exec -T db psql -v ON_ERROR_STOP=1 -U recon -d recon < migrations/003_edgegap_allocation_journal.sql
docker compose exec -T db psql -v ON_ERROR_STOP=1 -U recon -d recon < migrations/004_match_completion_and_edgegap_cleanup.sql
docker compose exec -T db psql -v ON_ERROR_STOP=1 -U recon -d recon < migrations/005_match_participant_results.sql
docker compose exec -T db psql -v ON_ERROR_STOP=1 -U recon -d recon < migrations/006_persistent_leaderboards.sql
docker compose exec -T db psql -v ON_ERROR_STOP=1 -U recon -d recon < migrations/007_player_profiles.sql
```
These commands are intentionally explicit and ordered; do not blindly apply them to a fresh volume already initialized from the current full `schema.sql`.

## Checkpoint durability boundary

The current coordinator stores signed checkpoint envelopes in its PostgreSQL `recon_checkpoints` table. There is no separate S3/object-storage adapter configured in this repository. Production durability therefore depends on managed PostgreSQL persistence, automated backups, point-in-time recovery where available, private networking, and tested restore procedures. `RECON_CHECKPOINT_API_URL` points to this coordinator's HTTPS API; it is not an external object-store URL.

## Edgegap assumptions

The app version must expose a UDP port named by `EDGEGAP_PORT_NAME` (default `gameport`). Edgegap injects `ARBITRIUM_REQUEST_ID`, `ARBITRIUM_PUBLIC_IP`, and `ARBITRIUM_PORT_GAMEPORT_EXTERNAL`; the RECON server code reads these values if explicit `RECON_*` overrides are absent. See the [Edgegap deployment variables reference](https://docs.edgegap.com/learn/orchestration/deployments) for the provider-defined names.

The coordinator uses Edgegap `POST /v2/deployments` with a geo-coordinate placement hint and hidden deployment environment variables. It reads deployment status from `GET /v1/status/{request_id}` and stops the old deployment through `DELETE /v1/stop/{deployment_id}` after promotion. Provider status is checked only when a generation first registers/promotes, not on every 5-second heartbeat. A candidate is promoted only after it has loaded its checkpoint, opened its UDP listener, and sends a heartbeat whose endpoint matches Edgegap's Ready deployment status.

## Important limitations

- Initial allocations must include `RECON_CHECKPOINT_API_URL`, `RECON_CHECKPOINT_API_TOKEN`, `RECON_ADMISSION_HMAC_SECRET`, `MATCH_ID`, `UNITY_PROJECT_ID`, `UNITY_ENVIRONMENT_ID`, `UNITY_SERVICE_ACCOUNT_KEY_ID`, and `UNITY_SERVICE_ACCOUNT_SECRET`. Configure these as hidden Edgegap app-version variables or through the official UGS Edgegap allocator's deployment environment-variable support. Without them, the first server cannot participate in recovery.
- The service registers a match when its first checkpoint GET or heartbeat arrives. The first generation is 1.
- Fenced old deployments are queued for Edgegap stop during generation promotion, and the durable stop worker retries provider failures. This path is implemented in source but still requires a real non-production promotion/stop drill; authenticated Edgegap webhooks are not implemented.
- The replacement uses the previous server's last known Edgegap coordinates. Player-IP geo placement and multi-region policy are not included.
- Replacement allocation failures are retried up to three times, with a 10-second backoff; the match is closed after the third failed allocation rather than retrying indefinitely and increasing hosting cost.
- Edgegap management tokens are highly privileged; verify the permissions available for your account and keep separate credentials for the coordinator and Cloud Code allocator.
- The .NET coordinator build and PostgreSQL integration tests pass in GitHub Actions (run 36, commit `9e1caa9`). No Edgegap deployment, Unity compile or real failover test has been performed.

## Recovery lifecycle

The worker detects a missing heartbeat after 15 seconds, reserves exactly one higher generation in PostgreSQL, and starts a replacement allocation. If the provider allocation call fails, the reservation is released and the worker retries after a 10-second backoff, up to three total allocation attempts. The generation number remains the same across those attempts because no replacement has been promoted. After the third failed attempt, the match is closed. The candidate can read the current checkpoint while it is pending, but cannot write it until its first verified heartbeat promotes it. Promotion fences the previous generation, resets the attempt counter and requests that Edgegap stop the old deployment. If an allocated replacement has not promoted within 60 seconds, the match is closed and the pending deployment is stopped.

## API

- `POST /v1/matches/{matchId}/server/heartbeat?environmentId=...`
- `GET /v1/matches/{matchId}/recovery-assignment?environmentId=...`

## Atomic party matchmaking reservations

The coordinator also exposes a private reservation API for the trusted Cloud Code script. It is separate from the server heartbeat and recovery-lookup credentials and requires `RECON_MATCHMAKING_API_TOKEN`.

- `POST /v1/matchmaking/reservations/reserve`: body includes `environmentId`, authenticated `hostPlayerId`, actual MPS `partySessionId`, and a SHA-256 `rosterHash`. The coordinator uses a PostgreSQL advisory transaction lock plus partial unique indexes to ensure one active reservation per host and per party. The first caller receives a short-lived reservation token.
- `POST /v1/matchmaking/reservations/status`: read-only lookup by environment, authenticated host and party session. It never creates or renews a reservation, so polling status cannot accidentally lock a party.
- `POST /v1/matchmaking/reservations/begin`: atomically consumes the reserved token and moves the record to `creating`. Only one concurrent caller can win this transition.
- `POST /v1/matchmaking/reservations/complete`: records the Matchmaker ticket ID and permanently associates it with the active reservation.
- `POST /v1/matchmaking/reservations/uncertain`: fences the reservation if the Matchmaker create outcome is ambiguous.
- `POST /v1/matchmaking/reservations/reject`: releases a reservation only when Cloud Code has a definitive Matchmaker rejection and can safely establish that no ticket was created.
- `POST /v1/matchmaking/reservations/release`: releases a `created` reservation only when Cloud Code supplies the exact ticket ID it has just successfully deleted from Matchmaker.

Operator-only reconciliation routes are documented below and use a separate credential; they are not callable with the Cloud Code matchmaking token.

Every request uses the same JSON body fields: `environmentId`, `hostPlayerId`, `partySessionId`, `rosterHash`, and, for transitions, `reservationId` plus `reservationToken`; `ticketId` is required for `complete`. The API is intended for Cloud Code only. The Cloud Code script must first verify the authenticated caller against the authoritative Lobby host/member roster; never expose this bearer token to a game client.

### Operator reconciliation workflow

The coordinator exposes two operator-only endpoints protected by the separate `RECON_MATCHMAKING_RECONCILIATION_TOKEN`:

- `GET /v1/matchmaking/reservations/reconciliation/pending`: returns up to 100 oldest `creating` or `uncertain` reservations, without lease tokens or secrets.
- `POST /v1/matchmaking/reservations/reconciliation/resolve`: requires `environmentId`, `hostPlayerId`, `partySessionId`, `reservationId`, `operatorId`, `evidenceReference`, and one resolution:
  - `ticket-found` with the exact Matchmaker `ticketId`: records the ticket and changes the reservation to `created`. If the ticket should not remain active, delete it through the authenticated Matchmaker API, confirm deletion, then use the normal `release` action with that exact ticket ID.
  - `no-ticket-confirmed` with no `ticketId`: changes the reservation to `released`, but only after the operator has checked the authoritative Matchmaker system and confirmed no ticket exists for the party/request. The evidence reference should identify the incident, support case or audit record used for that determination.

Each successful resolution and its operator/evidence metadata are written to the append-only `recon_matchmaking_reconciliation_audit` table in the same database transaction as the state change. A PostgreSQL trigger rejects ordinary UPDATE and DELETE attempts against audit rows, and a unique index prevents one Matchmaker ticket ID from being assigned to multiple reservations. Reconciliation is deliberately manual: the coordinator does not infer that a missing ticket ID means ticket creation failed, and it never automatically releases an ambiguous reservation.

Example inspection (run only from a trusted operator environment):

```sh
curl --fail --silent --show-error \
  -H "Authorization: Bearer $RECON_MATCHMAKING_RECONCILIATION_TOKEN" \
  "$COORDINATOR_BASE_URL/v1/matchmaking/reservations/reconciliation/pending"
```

Example resolution after authoritative verification (replace every placeholder; do not copy a sample ticket ID):

```sh
curl --fail --silent --show-error -X POST \
  -H "Authorization: Bearer $RECON_MATCHMAKING_RECONCILIATION_TOKEN" \
  -H "Content-Type: application/json" \
  "$COORDINATOR_BASE_URL/v1/matchmaking/reservations/reconciliation/resolve" \
  -d '{"environmentId":"ENVIRONMENT_ID","hostPlayerId":"HOST_PLAYER_ID","partySessionId":"PARTY_SESSION_ID","reservationId":"RESERVATION_UUID","operatorId":"OPERATOR_ID","resolution":"no-ticket-confirmed","evidenceReference":"INCIDENT_OR_AUDIT_REFERENCE"}'
```

The example uses `no-ticket-confirmed`; use `ticket-found` only when you have the exact ticket ID. Protect shell history and process logs; prefer a secret manager or an approved API client for production operations.

**Safety rule:** a reservation in `creating` or `uncertain` remains locked. Do not auto-expire or release it: Matchmaker may have created a ticket even if Cloud Code timed out before receiving or recording the response. Reconciliation must find/cancel that ticket or otherwise prove no ticket exists before releasing the lock. A `reserved` record can safely be reclaimed after its 30-second lease because the Matchmaker call has not started yet.

The Cloud Code script now reserves before calling Matchmaker, records the returned ticket ID, and uses the coordinator as the source of truth for status and cancellation. Configure both `RECON_MATCHMAKING_API_URL` and `RECON_MATCHMAKING_API_TOKEN` in Cloud Code Secret Manager and grant the script access. A `creating` or `uncertain` reservation is deliberately not auto-released; it needs operational reconciliation.
- `GET|PUT|DELETE /v1/matches/{matchId}/checkpoint?environmentId=...`

## Edgegap app-version checklist

Before enabling recovery, the Edgegap app version must:
- Expose the RECON Netcode listener as UDP port mapping `gameport` (or set `EDGEGAP_PORT_NAME` to the exact mapping name).
- Have a maximum deployment duration long enough for the full match plus the 60-second recovery window and post-match results.
- Include hidden initial-allocation variables for `RECON_CHECKPOINT_API_URL`, `RECON_CHECKPOINT_API_TOKEN` and `RECON_ADMISSION_HMAC_SECRET`.
- Include the Unity service-account key ID/secret and project/environment/match identity required by the existing admission bootstrap/UGS allocator.
- Keep the coordinator's Edgegap management API token only in the coordinator service; the Cloud Code allocator uses a separate `EDGEGAP_API_TOKEN` from Unity Secret Manager. Neither token belongs in the game client or dedicated-server gameplay code.

The Edgegap API token uses the provider's `Authorization: token <token>` scheme. The coordinator's server API uses its own `Authorization: Bearer <token>` scheme. These are separate credentials with separate privileges.


## Match allocation integration

See [`Documentation/EDGEGAP_MATCH_ALLOCATION.md`](../../Documentation/EDGEGAP_MATCH_ALLOCATION.md) for the verified Edgegap deployment API contract, secure end-to-end sequence, operational safeguards, and the remaining trusted-roster/IP handoff prerequisite. The coordinator's existing Edgegap deployment methods currently support recovery allocations; do not treat them as a completed initial matchmaking allocation pipeline.

## Container deployment preparation

Starter files are included in `compose.yaml` and `.env.example`. Copy the example to an untracked `.env`, replace every placeholder with fresh secrets, then run `docker compose up --build -d`. Inspect logs with `docker compose logs -f coordinator`.

This Compose file is a local/private-network deployment template, not a public ingress configuration. Put a TLS reverse proxy or managed HTTPS load balancer in front of port 8080; do not publish the plain HTTP port directly. Keep PostgreSQL private, persist its named volume, and back it up regularly with restore drills. The schema mount initializes only a fresh database volume; apply future schema changes as explicit migrations. For an existing installation, run migrations `002_matchmaking_reconciliation.sql`, `003_edgegap_allocation_journal.sql`, and `004_match_completion_and_edgegap_cleanup.sql`, and `005_match_participant_results.sql` in order before rolling out the updated coordinator and Compose configuration. Follow the backup and maintenance procedure in **Existing-database migration order** above.

## Authoritative match completion and provider cleanup

The dedicated-server ECS completion reporter waits for the coordinator to acknowledge remote checkpoint deletion, then holds a 20-second results grace before posting the result to `POST /v1/matches/{matchId}/complete?environmentId=...`. It authenticates with the server API token and sends the exact server instance/generation headers already used by heartbeat and checkpoint operations. The coordinator accepts a result only from the currently authoritative generation, stores one immutable-by-key result per match/environment, closes the match, and removes its checkpoint in the same database transaction.

The coordinator enqueues both the active deployment and any pending recovery deployment in `recon_edgegap_stop_queue`. Its background worker calls Edgegap `DELETE /v1/stop/{request_id}`, marks successful/idempotent stops complete, and retries failures with capped exponential backoff while retaining a bounded error message and attempt count. The player client cannot call this endpoint and does not possess the server API token. Repeated identical completion reports are idempotent; a different result or stale generation is rejected.

Apply `migrations/004_match_completion_and_edgegap_cleanup.sql`, and `migrations/005_match_participant_results.sql` to existing databases before deploying the updated coordinator. Verify the stop queue is draining and Edgegap deployments reach terminal stopped state in a non-production app. The 20-second grace is a starting value and must be tuned against real result-screen UX and provider stop latency.


## Durable participant results

The current server generation submits its trusted admission-roster participant batch to `POST /v1/matches/{matchId}/participants?environmentId=...` using the dedicated-server bearer token and matching `X-RECON-Server-Instance` / `X-RECON-Server-Generation` headers. The coordinator accepts one batch per match/environment, validates unique authenticated Unity Player IDs, unique nonzero network IDs, bounded statistics and winner mapping, then stores the batch and rows atomically. The payload hash makes an exact retry idempotent and rejects a different second batch. A fenced or stale server generation cannot submit.

`GET /v1/players/{playerId}/matches` is a service-to-service history query protected by `RECON_RECOVERY_LOOKUP_API_TOKEN`. It is intended only for Cloud Code after Cloud Code verifies the authenticated caller and supplies that caller's own Unity Player ID. Never place the lookup token in a game client. Results are returned only after the match completion summary exists. Placement remains zero until the server-side ranking policy is finalized; the API stores the value without inventing rankings. The Unity server publisher and Cloud Code caller wrapper are separate integration steps and are not included merely by adding these coordinator routes.


## Persistent seasonal leaderboards

GET /v1/leaderboards/{category}?environmentId=...&season=YYYY-MM returns the top 100 account IDs for solo, duo or squad. The endpoint is protected by the recovery lookup service token and intended for authenticated Cloud Code, not direct client access. Environment is mandatory; season defaults to the current UTC month.

Only participant rows joined to a completed match result are eligible. Category is derived from trusted server roster group size: one player is Solo, two Duo, three or four Squad; larger groups are excluded. Ranking order is victories, average placement (lower is better), total kills, damage dealt, then stable Player ID. No MMR or reward points are invented. Display names are not stored or returned.

Apply migrations/006_persistent_leaderboards.sql after migration 005. The endpoint returns at most 100 entries and resolves each account to its claimed callsign through the profile table; accounts without a callsign fall back to a shortened Player ID. Pagination, lifetime standings, season rollover administration and abuse review remain follow-up work.


## Authenticated player profiles and callsigns

The coordinator stores one permanent public callsign per authenticated Unity Player ID in `recon_player_profiles`. Cloud Code derives the player ID from `IExecutionContext.PlayerId` and proxies profile reads, availability checks and first-time claims with the private recovery-lookup service token. The game client never sends an arbitrary player ID or receives the service token.

Callsigns are 3-16 ASCII letters, digits or underscores, must begin with a letter or digit, and are unique case-insensitively. Reserved system names are rejected. PostgreSQL's unique normalized-name constraint is the final concurrency guard; simultaneous claims cannot own the same callsign. The first successful claim is permanent in this milestone—rename support is not enabled. XP, levels, cosmetics and season rewards are not granted by this profile service; those require a separate server-authoritative progression ledger.

Apply `migrations/007_player_profiles.sql` after migration 006 on an existing database.


## Server-authoritative account progression

Completed matches award persistent XP only when the current dedicated-server generation has submitted a complete participant result batch matching the completion report. The coordinator requires that batch before closing a non-empty match. Match completion, per-player XP ledger inserts, progression totals/levels, match closure and Edgegap cleanup are committed in one PostgreSQL transaction. The ledger primary key (match_id, environment_id, player_id) makes retries idempotent.

Current tuning: 100 participation XP; 50 XP per kill, capped at 20 credited kills; placement bonus 250 for first, 175 for second/third, 125 for fourth/fifth, 75 for sixth through tenth, and 25 otherwise. Maximum award is 1,350 XP per match. Level 1 starts at zero XP; the first level requires 500 XP, and each subsequent level costs 250 more XP than the previous level. Level cap is 100. These are initial tuning values, not live economy promises. Profile reads expose total XP, level and progress to the next level. No client can submit XP, and no cosmetics, premium currency or season rewards are granted by this ledger.


For existing databases, apply `migrations/008_account_progression.sql` after `migrations/007_player_profiles.sql` to create persistent XP totals and the unique per-match award ledger.


## Player profile, medals and cosmetics

Migrations 009 and 010 add persistent career aggregates, Bronze/Silver/Gold medal tiers, a cosmetic catalog, owned inventory and one equipped cosmetic per slot. Verified participant results award Combat Veteran (1/10/50 matches), Confirmed Eliminations (10/100/500 kills), Battle Champion (1/5/25 wins) and Damage Dealer (1,000/10,000/50,000 damage). Level unlocks grant cosmetics server-side and idempotently. Catalog asset keys are identifiers for later Unity art/prefab integration, not finished 3D assets.


Apply 009_player_achievements.sql after migration 008_account_progression.sql.


Apply 010_cosmetic_inventory.sql after migration 008_account_progression.sql.
