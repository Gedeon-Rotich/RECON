# RECON Recovery Deployment Runbook

This runbook prepares the recovery coordinator for a controlled non-production deployment. It does not deploy resources to Edgegap, Unity, or a cloud provider.

## Secret placement

Keep each secret in the designated server-side location. Never place provider credentials, bearer tokens, or the admission HMAC secret in the Android client or source control.

| Secret | Store it in | Purpose |
|---|---|---|
| `POSTGRES_PASSWORD` | Coordinator host secret store / protected `.env` | PostgreSQL service password |
| `RECON_SERVER_API_TOKEN` | Coordinator environment and dedicated-server hidden environment | Server heartbeat and checkpoint operations |
| `RECON_RECOVERY_LOOKUP_API_TOKEN` | Coordinator environment and Unity Cloud Code Secret Manager | Read-only authenticated recovery assignment lookup |
| `RECON_MATCHMAKING_API_TOKEN` | Coordinator environment and Unity Cloud Code Secret Manager | Trusted party matchmaking reservation API |
| `RECON_MATCHMAKING_RECONCILIATION_TOKEN` | Coordinator environment and operator-only secret store | Manual matchmaking reservation reconciliation |
| `RECON_EDGEGAP_JOURNAL_API_TOKEN` | Coordinator environment and Unity Cloud Code Secret Manager | Durable initial allocation journal |
| `RECON_EDGEGAP_RECONCILIATION_TOKEN` | Coordinator environment and operator-only secret store | Manual Edgegap allocation reconciliation |
| `RECON_ADMISSION_HMAC_SECRET` | Coordinator environment and dedicated-server hidden environment | Sign and verify admission/checkpoint envelopes |
| Coordinator `EDGEGAP_API_TOKEN` | Coordinator environment only | Recovery replacement deployment and stop operations |
| Cloud Code `EDGEGAP_API_TOKEN` | Unity Cloud Code Secret Manager only | Initial Matchmaker allocation through the Cloud Code Edgegap allocator |
| Unity service-account secret | Coordinator environment | Trusted Unity service API operations |

The two `EDGEGAP_API_TOKEN` values are in different secret stores and must be separate tokens. The coordinator's six RECON API bearer tokens must all be distinct and at least 32 bytes. The admission HMAC secret is also separate and at least 32 bytes. Use random generated values, not human-created passwords.

The Cloud Code allocator also requires `RECON_EDGEGAP_APPLICATION`, `RECON_EDGEGAP_VERSION`, `RECON_EDGEGAP_PORT_NAME`, `RECON_EDGEGAP_JOURNAL_API_URL`, and `RECON_EDGEGAP_JOURNAL_API_TOKEN` in Unity Secret Manager. The matchmaking script requires its own coordinator URL/token secrets. Operator reconciliation tokens must never be added to Cloud Code.

## Host preparation

1. Choose a managed PostgreSQL service or a private persistent PostgreSQL deployment. Enable automated backups and point-in-time recovery where available.
2. Choose a host for the .NET coordinator with persistent, monitored service configuration.
3. Configure a public HTTPS ingress/reverse proxy for the coordinator. Keep PostgreSQL private and do not publish the coordinator's internal HTTP port directly.
4. Configure the ingress readiness probe to call `/readyz`. HTTP 200 means PostgreSQL accepted a test query; HTTP 503 means the instance must not receive recovery traffic. `/healthz` is only process liveness.
5. Restrict operator reconciliation endpoints to a trusted operator network or an equivalent access-controlled gateway in addition to their bearer token.

## Preflight

On the deployment host:

```sh
cd Backend/RECONRecoveryCoordinator
cp .env.example .env
# Edit .env using a password manager or secure secret-injection process.
chmod 600 .env
sh preflight.sh
```

The preflight checks required variables, minimum secret lengths, distinct RECON API tokens, HTTPS coordinator URL, example placeholders, file permissions, and Docker Compose syntax. It does not print secret values. Do not commit `.env`.

## Database migration

For a new empty database volume, the current `schema.sql` initializes the full schema. For an existing installation, back up and verify restoration first, then apply migrations 002, 003, 004, and 005 in order as described in the coordinator README. Do not re-run the full initialization schema against an existing production database.

## Controlled deployment sequence

1. Deploy the coordinator and PostgreSQL in a non-production environment.
2. Confirm `/healthz` and `/readyz` return HTTP 200.
3. Confirm the coordinator can read/write a test checkpoint and that the recovery lookup endpoint rejects missing/incorrect credentials.
4. Configure Cloud Code secrets and deploy the Edgegap allocator module.
5. Configure the Edgegap app version, UDP mapping, hidden server variables, deployment limits and region policy.
6. Run a non-production match and confirm its initial deployment is journaled.
7. Simulate a dedicated-server failure. Confirm heartbeat expiry, one replacement allocation, checkpoint restoration, generation promotion, old deployment stop and client re-admission.
8. Repeat with ambiguous provider responses, duplicate callbacks, missing/corrupt checkpoints, stale generations and failed replacement readiness.
9. Verify stop/reconciliation queues, PostgreSQL backups, restore drills and operator audit trails.

Do not enable production recovery until a real failure drill demonstrates that clients can resume the same match from the replacement server. A successful source build or CI run is not evidence of live Edgegap recovery.


## Seasonal leaderboard client deployment

Deploy the updated RECONAdmissionCredentialModule containing GetSeasonLeaderboard alongside the existing authenticated match-history function. Cloud Code Secret Manager must contain RECON_CHECKPOINT_API_URL and RECON_RECOVERY_LOOKUP_API_TOKEN. The Unity lobby exposes the leaderboard screen with Solo, Duo and Squad categories. Until a trusted display-name source is integrated, rows show shortened authenticated Player IDs. The coordinator migration 006 must be applied before enabling the screen against a production database.


## Player profile database migration

For an existing coordinator database, apply `Backend/RECONRecoveryCoordinator/migrations/007_player_profiles.sql` after `006_persistent_leaderboards.sql`, following the backup and maintenance procedure above. Deploy the updated coordinator and Cloud Code profile module together. Configure the existing `RECON_CHECKPOINT_API_URL` and `RECON_RECOVERY_LOOKUP_API_TOKEN` secrets for the module; no new client-side secret is required. Verify two test accounts cannot claim the same callsign, including case-only variants.


## Account progression migration and deployment

Back up PostgreSQL, then apply Backend/RECONRecoveryCoordinator/migrations/008_account_progression.sql after migration 007. Deploy the coordinator and updated RECONPlayerProfileModule together. The existing Cloud Code lookup-token secret is reused; no new client secret is introduced. Run a non-production match, confirm one XP ledger row per participant, then retry the same completion request and confirm account totals do not increase a second time. Verify the profile HUD shows the server-returned level and XP progress.


## Achievements and cosmetic inventory deployment

Apply migrations 009_player_achievements.sql and 010_cosmetic_inventory.sql after 008_account_progression.sql. Deploy the updated coordinator and RECONPlayerProfileModule together. Verify completed matches update career totals and medals once, and only owned cosmetics can be equipped. Level-1 starter items are granted when authenticated inventory is first opened. Import and map catalog asset keys to Unity prefabs/materials before production visual customization.
