# RECON Dedicated Server Build and Recovery

The Linux Dedicated Server uses Netcode for Entities and a trusted Matchmaker roster. It validates the roster before opening its UDP listener. Secrets are injected through the hosting environment and never included in client builds or repository source.

## Player recovery snapshot
RECONServerPlayerRecoverySnapshotSystem runs after predicted gameplay simulation and continuously stores authoritative player state in the server-only RECONMatchAdmissionEntry roster. The snapshot is restored only after a fresh, match-bound HMAC credential passes server approval and the roster entry has an active reconnect lease.

Saved state includes vitals, consumable/keycard inventory, all three weapon slots and attachments, combat statistics, transform and movement state. Healing/flash/reload/aim/recoil state is cleared. Eliminated players are denied reconnect to prevent resurrection.

Recovery limits:
- 60-second reconnect lease, maximum two attempts.
- State is memory-resident only; server crash, process replacement and migration lose it.
- Position restoration currently trusts the last server-authored transform; add safe-location validation before production.
- If no complete snapshot exists, reconnect is denied.
- Unity compilation, Ghost serialization/baking, Linux build and real disconnect/reconnect tests are still required.

## Dedicated-server validation checklist
- [ ] Roster is validated before UDP listen.
- [ ] Connection approval rejects unknown identities, invalid credentials, replay, expired leases and eliminated snapshots.
- [ ] Live snapshots update after gameplay simulation.
- [ ] Reconnect restores vitals, inventory, attachments, statistics and transform exactly once.
- [ ] Transient actions are reset and replayed credentials cannot duplicate inventory.
- [ ] Test abrupt disconnects, packet loss, reconnect expiry and the two-attempt limit.

## Safe recovery placement and approval timeout

Before restoring a returning player, the server validates the saved transform for finite coordinates and broad world bounds, then checks a standing-body AABB against the current Unity Physics collision world. If blocked, it tries twelve deterministic nearby offsets. If no candidate is clear, the server disconnects that attempt instead of placing the player inside geometry. Recovery waits until PhysicsWorldSingleton is available; it does not bypass collision checks when physics has not initialized. The AABB check is conservative and may reject a position near an obstacle, so it requires in-editor testing with the actual baked character capsule and level collision.

An approval that never reaches player spawn has a 15-second server deadline. A first-time admission releases its consumed credential for a fresh claim without counting a reconnect. A previously spawned player's failed reconnect consumes another bounded attempt and receives a fresh 60-second lease if attempts remain.

## Authenticated match checkpoints

`RECONServerMatchCheckpointSystem` writes a versioned server checkpoint every 10 seconds during warmup or active play. The payload contains the canonical match lifecycle snapshot (including safe-zone phase, radius, centre and timers) plus each Matchmaker player's squad, admission eligibility, elimination state and last server-authored recovery snapshot. Player snapshots include vitals/consumables/keycards, weapon slots and attachments, combat totals, movement and last safe-checked transform.

The checkpoint is wrapped in an HMAC-SHA256 envelope using the server-only `RECON_ADMISSION_HMAC_SECRET`. Startup reads it only after fetching and validating a fresh Matchmaker roster. Restore is rejected unless signature, schema version, match ID, environment ID, age (maximum 45 seconds), roster size, every player identity and every squad assignment match. A revoked or eliminated player is not re-admitted. Restored players receive fresh one-use admission credentials and a bounded 60-second reconnect window; the restored match lifecycle is copied onto newly spawned Ghosts before normal match simulation proceeds.

Storage configuration:
- Set `RECON_CHECKPOINT_DIRECTORY` to a durable mounted directory on the dedicated server. If unset, the adapter uses `Application.persistentDataPath/RECON/Checkpoints` for local development.
- The default file adapter writes a temporary JSON file and replaces the previous checkpoint. It is intended as a first durable-volume adapter, not as proof that a hosting provider's container disk survives replacement.
- A production deployment must attach persistent storage that survives process/container replacement, or replace `RECONMatchCheckpointStore` with an authenticated external database/object-store adapter. The server must never accept checkpoint payloads from clients.
- Checkpoints older than 45 seconds are rejected. If a checkpoint file exists but is invalid, the server fails closed rather than silently starting a fresh match with the same allocation identity.
- The checkpoint sequence is recorded for observability; anti-rollback across separate storage replicas still requires a monotonic sequence/lease enforced by the external persistence service.

This is a source-level implementation only. Validate JsonUtility round-tripping of Entities/Mathematics structs, file replacement behavior on the target Linux container, volume durability, crash/restart recovery, HMAC secret rotation, Matchmaker reassignment of the new server endpoint, and 100-player load before production.
Completed matches delete their active checkpoint so a recent pre-completion snapshot cannot be reused to restart a finished match.

## External durable checkpoint service

For container-replacement recovery, configure `RECON_CHECKPOINT_API_URL` and `RECON_CHECKPOINT_API_TOKEN` as protected dedicated-server environment variables. When configured, admission bootstrap retrieves the remote signed checkpoint asynchronously before opening the UDP listener; the checkpoint system writes signed snapshots asynchronously and deletes the remote live checkpoint after match completion. The local file adapter remains available for development and as a local cache, but is not authoritative when remote storage is configured.

The external API must implement the HTTPS GET/PUT/DELETE contract in [EXTERNAL_CHECKPOINT_STORAGE.md](EXTERNAL_CHECKPOINT_STORAGE.md), including atomic per-match monotonic sequence enforcement. The bearer token is server-only and must be scoped to the correct project/environment. No provider or remote endpoint has been deployed/configured yet.

## Server reassignment heartbeat

When external checkpoint storage is enabled, the server also requires these protected per-allocation values:
- `RECON_SERVER_INSTANCE_ID` (optional on Edgegap; defaults to `ARBITRIUM_REQUEST_ID`)
- `RECON_SERVER_GENERATION` (positive integer; defaults to `1` for the first allocation)
- `RECON_PUBLIC_IP` (optional on Edgegap; defaults to `ARBITRIUM_PUBLIC_IP`)
- `RECON_PUBLIC_UDP_PORT` (optional on Edgegap; defaults to `ARBITRIUM_PORT_GAMEPORT_EXTERNAL`)

Admission bootstrap validates these values before opening the listener. After the trusted roster is loaded and the listener is active, `RECONServerRecoveryHeartbeatSystem` sends an authenticated heartbeat every five seconds. The external coordinator must verify the instance/generation against the hosting provider's allocation record; it must never trust a generation selected by the process itself.

The checkpoint API applies the same generation fence to GET/PUT/DELETE. This prevents an old process from continuing to write after the coordinator promotes a replacement. See [SERVER_REASSIGNMENT_AND_RECOVERY.md](SERVER_REASSIGNMENT_AND_RECOVERY.md) for the full provider and API contract.
Replacement allocations must also set `RECON_EXPECT_CHECKPOINT=true`. This makes startup fail closed if the durable checkpoint is missing or invalid, preventing a replacement from silently creating a fresh match under the original match ID.
