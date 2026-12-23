# RECON Multiplayer Architecture and Code Completion Plan

Status: Architecture plan  
Target: Android  
Target battle royale capacity: 100 players per match  
Networking direction: Unity Netcode for Entities  
Working branch: `recon-code-completion`

## 1. Authority model

The dedicated server is the authority for competitive match state. Clients submit input and presentation requests; they do not decide authoritative health, damage, ammunition, loot ownership, elimination, safe-zone progression, match completion or winner selection.

Client-only responsibilities include camera behavior, touch controls, UI, local animation presentation, audio and visual effects.

## 2. Planned server-owned state

- Match lifecycle and match timer
- Player identity, connection state and team/mode membership
- Player movement state and validated input
- Health, armour and elimination
- Weapon ownership, ammunition, fire cadence and validated hit results
- Loot spawn state and pickup ownership
- Safe-zone phase, radius, countdown and out-of-zone damage
- Battle royale alive-player count and winner
- Team Deathmatch team scores and winner

## 3. Netcode for Entities migration principles

- Keep the existing MonoBehaviour prototype intact while the Entities implementation is built.
- Introduce Entities components, Bakers, Ghost authoring and systems in a separate folder.
- Keep camera, touch UI, audio, animation presentation and other client-only GameObject systems separate unless a measured reason requires conversion.
- Convert one gameplay domain at a time.
- Do not allow a legacy MonoBehaviour and an ECS system to write the same authoritative property simultaneously.
- Keep server and client responsibilities explicit.
- Confirm package versions against the actual Unity Editor version before adding package-dependent code.

## 4. Migration order

1. Repository and Unity project baseline
2. Match configuration and player identity
3. Player ghost and connection/spawn lifecycle
4. Input command collection and server-authoritative movement
5. Prediction and reconciliation
6. Health, armour, damage and elimination
7. Weapon state, firing validation and hit processing
8. Loot spawning, pickup and inventory
9. Safe-zone schedule and zone damage
10. Battle Royale match completion and winner
11. Lobby, matchmaking and dedicated-server allocation
12. Thin-client and load testing: 2, 10, 25, 50, 75 and 100 simulated players
13. Android performance, network and reconnect testing

## 5. RECON Battle Royale safe-zone design

The current prototype configuration is:

- Starting radius: 1,500 metres
- Final radius: 50 metres
- Initial wait before first shrink: 90 seconds
- First shrink target: 1,100 metres
- Subsequent waits: 60 seconds
- Countdown: last 10 seconds of each waiting period
- Total shrink phases: five
- Remaining four phases divide 1,100 metres to 50 metres evenly

The current MonoBehaviour controller implements this schedule locally. The final multiplayer implementation must move the authoritative timer and radius progression to the server and replicate the resulting state to clients.

## 6. Completion gates

A source file being present in GitHub is not proof that it compiles or works. Each milestone must record:

- Files added or changed
- Unity Editor and package versions
- Compilation result
- Scene/prefab/Inspector setup
- Functional test performed
- Known limitations

## 7. Hosting and scale

The first multiplayer prototype should use a small number of clients and a dedicated-server test build. Do not assume that a 100-player server is viable until profiling confirms CPU, memory, tick rate, bandwidth and latency under representative load. Use interest management so clients receive relevant nearby entity updates rather than every world update.

Hosting provider and pricing decisions are deferred until a working server build can be benchmarked.
