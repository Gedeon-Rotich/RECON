# Android match connection and recovery

## Connection and admission
The client receives an allocated Matchmaker assignment, requests its own short-lived admission credential from Cloud Code, and connects using Netcode connection approval. The dedicated server independently validates the credential against its trusted Matchmaker roster. The server assigns squad membership; clients never choose their squad.

Each party member connects independently. Failed attempts must request a fresh credential; a consumed HMAC token is never reused.

## Server-authoritative reconnect recovery
After a spawned player's connection disappears, the server opens a 60-second lease for that authenticated Matchmaker roster identity. At most two reconnect attempts are allowed. The returning client requests a fresh credential for the same match.

RECONServerPlayerRecoverySnapshotSystem continuously copies the latest authoritative Ghost state into the server-only admission roster after predicted gameplay simulation. The snapshot includes:
- health, armor, damage received, elimination and damage-feedback state;
- all three weapon slots, ammunition, selected slot, and all four attachment categories per slot;
- kills and damage dealt;
- bandages, medkits, grenades, smoke grenades, flashbangs, proximity mines, tripwires, barricades and keycards;
- authoritative world transform and movement state.

On valid reconnect, connection approval copies the server snapshot into a server-created approval identity. The spawn system restores it before normal gameplay. Healing channels, flash impairment, reload, aim, recoil and transient movement state are reset instead of resumed. An eliminated player is denied reconnect, preventing resurrection. The client never submits a snapshot and cannot select a squad.

The snapshot is memory-resident on the dedicated server; server process failure or migration loses it. Last-known position is restored as-is and still needs server-side safe-position validation against world bounds, geometry and hazards. If the player disconnects before the first complete snapshot, reconnect is denied rather than spawning with default gear.

## Validation status
Source integration only. Unity compilation, Ghost baking, abrupt disconnect/reconnect race tests, safe-position validation, dedicated-server builds and Android multiplayer tests remain outstanding.