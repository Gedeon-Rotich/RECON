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
