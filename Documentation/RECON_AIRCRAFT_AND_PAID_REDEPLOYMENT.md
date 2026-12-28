name: RECON Cloud Code Validation
# Syntax and static contract checks; Unity Editor/runtime tests remain separate.

on:
  push:
    branches: [recon-code-completion]
    paths:
      - "CloudCode/RECONMatchmaking/**"
      - "Assets/Scripts/RECON/RECONMatchmakingClient.cs"
      - "Assets/Scripts/RECON/RECONMatchConnectionManager.cs"
      - "Assets/Scripts/RECON/RECONMatchReconnectHUD.cs"
      - "Assets/Scripts/RECON/RECONPostMatchReturnCoordinator.cs"
      - "Assets/RECON/Entities/RECONConnectionApprovalSystems.cs"
      - "Assets/RECON/Entities/RECONServerAdmissionBootstrapSystem.cs"
      - "Assets/RECON/Entities/RECONServerBattleRoyaleMatchSystem.cs"
      - "Assets/RECON/Entities/RECONServerAircraftDeploymentSystem.cs"
      - "Assets/RECON/Entities/RECONAircraftDeploymentAuthoring.cs"
      - "Assets/RECON/Entities/RECONMatchAdmissionAuthoring.cs"
      - "Assets/RECON/Entities/RECONMatchmakerRosterParser.cs"
      - "Assets/RECON/Entities/RECONServerReconnectLeaseSystem.cs"
      - "Assets/RECON/Entities/RECONServerPlayerRecoverySnapshotSystem.cs"
      - "Assets/RECON/Entities/RECONPlayerSpawnSystems.cs"
      - "Documentation/RECON_ACTIVE_MATCH_RECONNECT.md"
      - "Documentation/RECON_POST_MATCH_RETURN.md"
      - "Assets/Scripts/RECON/RECONMultiplayerServicesBridge.cs"
      - "Assets/Scripts/RECON/RECONLobbyHUD.cs"
      - "Assets/Scripts/RECON/RECONLobbyManager.cs"
      - "Assets/Scripts/RECON/RECONGameplayHUD.cs"
      - "Assets/RECON/Entities/RECONPlayerComponents.cs"
      - "Assets/RECON/Entities/RECONRecommissionArenaAuthoring.cs"
      - "Assets/RECON/Entities/RECONServerEliminationFlowSystem.cs"
      - "Assets/RECON/Entities/RECONServerRecommissionDuelSystem.cs"
      - "Assets/Scripts/RECON/RECONEliminationReturnController.cs"
      - "Assets/RECON/Entities/RECONPlayerSpawnerAuthoring.cs"
      - "Assets/RECON/Entities/RECONLootItemAuthoring.cs"
      - "Assets/RECON/Entities/RECONServerLootPickupSystem.cs"
      - "Assets/RECON/Entities/RECONClientHudSnapshotSystem.cs"
      - "Assets/RECON/Entities/RECONLootItemAuthoring.cs"
      - "Assets/RECON/Entities/RECONServerLootPickupSystem.cs"
      - "Assets/RECON/Entities/RECONClientHudSnapshotSystem.cs"
      - "Assets/RECON/Entities/RECONServerSafeZoneSystem.cs"
      - "Assets/RECON/Entities/RECONClientHudSnapshotSystem.cs"
      - "Documentation/ECS_BATTLE_ROYALE_MATCH.md"
      - "Documentation/RECON_AIRCRAFT_AND_PAID_REDEPLOYMENT.md"
      - "Documentation/ONLINE_PARTY_ROSTER.md"
      - "Packages/manifest.json"
      - "Scripts/CI/**"
      - ".github/workflows/recon-cloudcode-validation.yml"
  pull_request:
    paths:
      - "CloudCode/RECONMatchmaking/**"
      - "Assets/Scripts/RECON/RECONMatchmakingClient.cs"
      - "Assets/Scripts/RECON/RECONMatchConnectionManager.cs"
      - "Assets/Scripts/RECON/RECONMatchReconnectHUD.cs"
      - "Assets/Scripts/RECON/RECONPostMatchReturnCoordinator.cs"
      - "Assets/RECON/Entities/RECONConnectionApprovalSystems.cs"
      - "Assets/RECON/Entities/RECONServerAdmissionBootstrapSystem.cs"
      - "Assets/RECON/Entities/RECONMatchAdmissionAuthoring.cs"
      - "Assets/RECON/Entities/RECONMatchmakerRosterParser.cs"
      - "Assets/RECON/Entities/RECONServerReconnectLeaseSystem.cs"
      - "Assets/RECON/Entities/RECONServerPlayerRecoverySnapshotSystem.cs"
      - "Assets/RECON/Entities/RECONPlayerSpawnSystems.cs"
      - "Documentation/RECON_ACTIVE_MATCH_RECONNECT.md"
      - "Documentation/RECON_POST_MATCH_RETURN.md"
      - "Assets/Scripts/RECON/RECONMultiplayerServicesBridge.cs"
      - "Assets/Scripts/RECON/RECONLobbyHUD.cs"
      - "Assets/Scripts/RECON/RECONLobbyManager.cs"
      - "Assets/Scripts/RECON/RECONGameplayHUD.cs"
      - "Assets/RECON/Entities/RECONPlayerComponents.cs"
      - "Assets/RECON/Entities/RECONServerSafeZoneSystem.cs"
      - "Assets/RECON/Entities/RECONClientHudSnapshotSystem.cs"
      - "Documentation/ECS_BATTLE_ROYALE_MATCH.md"
      - "Documentation/ONLINE_PARTY_ROSTER.md"
      - "Packages/manifest.json"
      - "Scripts/CI/**"
      - ".github/workflows/recon-cloudcode-validation.yml"
  workflow_dispatch:

permissions:
  contents: read

jobs:
  cloud-code-validation:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-node@v4
        with:
          node-version: 22
      - name: Check Cloud Code JavaScript syntax
        run: node --check CloudCode/RECONMatchmaking/RECONPartyMatchmaking.js
      - name: Validate Cloud Code and Unity client contract
        run: node Scripts/CI/validate-cloudcode-contract.mjs

## Aircraft boarding and jump/parachute prototype

The next source stage adds:
- A replicated per-player aircraft deployment state: ground, aboard, freefall, parachute, and landed.
- The server boards the initial admitted roster onto the aircraft formation and updates each boarded player's transform with the aircraft.
- A dedicated **JUMP FROM AIRCRAFT** HUD button sends a Netcode input event; keyboard testing can use J.
- The server accepts the request only while the initial aircraft pass jump window is open. Each player leaves the aircraft once. Anyone still aboard when the pass ends is automatically dropped at the route endpoint rather than stranded.
- The predicted movement system handles a fast freefall, automatic parachute deployment at 120 m above the configured ground height, bounded horizontal steering, and an 8.5 m/s descent target until touchdown.

**Current boundary:** this is still a prototype movement model. It uses the existing flat `GroundHeight` movement setting, not terrain collision or a safe-landing query. The aircraft has no rendered mesh yet. The pass scheduler currently boards the initial match roster only; Solo redeployment and Recommission winner return still need separate eligibility/queue integration. The UI jump event is a request, not proof of acceptance; the server state is authoritative. Combat lockout while aboard/parachuting, map-boundary validation, terrain sampling, landing obstruction checks, and full parachute animations remain future work.

### Kinematic Character Controller integration

The player prefab uses RECON's Kinematic Character Controller, so the standard locomotion fallback alone is not enough. The aircraft input bridge now also:
- Locks movement while aboard.
- Applies faster, gravity-driven freefall settings after the server accepts the jump.
- Switches to bounded parachute steering and a slower descent profile below 120 m.
- Detects grounded touchdown through the character body's grounding state and restores the player's original movement settings.
- Keeps the landed state briefly for HUD feedback.

The parachute profile is still prototype tuning. Grounding is the KCC's current physics result; map-specific safe-zone, terrain, and landing-obstruction validation is not yet implemented.

## Safe landing and first Solo redeployment integration

- Aircraft authoring now bakes a playable landing circle (center and radius) and parachute opening height. If no center transform is assigned, the midpoint of the aircraft route is used.
- Kinematic Character Controller touchdown is accepted only when the player is grounded by collision and within the configured landing circle. A grounded player outside the circle keeps the parachute state and is guided inward rather than being marked landed.
- The non-KCC movement fallback uses the same configured parachute height and landing circle.
- The first Solo elimination state (`AwaitingSoloAircraft`) is now eligible to board the next scheduled redeployment aircraft. The player remains eliminated until the jump is accepted or the aircraft pass ends; then the server restores the player and returns their flow to Active. No second free aircraft redemption is granted by this path.
- A Recommission winner's `ReturnSkyfall` is consumed server-side immediately, without waiting for a plane. The spawn altitude is the greater of aircraft altitude plus the configured offset and the recorded elimination height plus its configured offset. The server restores the player and starts freefall.
- The elimination flow no longer erases a Recommission winner's pending skyfall state before the aircraft deployment system can consume it.
- The local HUD reports when a Solo player is waiting for the next aircraft.

**Limits:** the landing circle is a coarse map boundary, not a detailed terrain/material/water/obstacle validator. Ground contact relies on the Kinematic Character Controller's collision result. The current solo path is first-elimination-only; after that redeployment, the existing elimination state machine sends the next elimination to Recommission. The 4,000-Cash teammate sponsorship transaction and its immediate skyfall remain a separate implementation stage. Recommission arena isolation and a full visible aircraft/parachute model are also outstanding.

### Scene setup for safe landing

On the aircraft deployment authoring object:
1. Assign the two route endpoints.
2. Assign a **Landing Center** transform for the playable map. If left empty, the route midpoint is used.
3. Set **Landing Radius** to the playable map boundary (default 1,800 m).
4. Set **Parachute Open Height** (default 120 m).

The server and predicted KCC path both use this baked boundary. Landing requires actual KCC grounding and an XZ position inside the configured circle. This is a broad playable-area check, not a replacement for detailed terrain, water, slope, or obstacle validation.
