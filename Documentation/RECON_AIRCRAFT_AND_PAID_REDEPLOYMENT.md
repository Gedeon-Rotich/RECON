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
