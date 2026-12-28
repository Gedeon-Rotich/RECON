# RECON ECS Match Results HUD

## Purpose

`RECONECSMatchResultsHUD` is the client-side Battle Royale results overlay. It reads the local player's replicated ECS Ghost and displays the authoritative match lifecycle snapshot. It does not calculate the winner or accept result values from the client.

## Unity scene setup

1. Open the in-match HUD Canvas.
2. Add a full-screen or suitably anchored `RectTransform` child under that Canvas.
3. Add `RECONECSMatchResultsHUD` to that child.
4. Keep the child enabled. The component creates its own panel and keeps it hidden until the local Ghost receives `RECONMatchRuntime.State == 3`.
5. Ensure the scene has an active EventSystem and the Canvas has a GraphicRaycaster so the CONTINUE button can be pressed.

The panel uses the built-in UGUI `Text` component and creates its controls at runtime. Font sizes and optional kill/damage rows are inspector-configurable.

## Data displayed

- Victory or match complete, based on the server-replicated winner network ID.
- Winner identity as YOU or a network ID. The network ID is not an account identity or public player name.
- Survivors versus participants at match start.
- Local player's server-replicated kills and damage dealt.
- Whether the local player was alive or eliminated when the match completed.
- Match sequence number.

The HUD only queries the local-owned player Ghost (`GhostOwnerIsLocal`) and reads `RECONMatchRuntime`, `RECONCombatStats`, `RECONPlayerVitals`, and `GhostOwner`. It does not read the old MonoBehaviour `MatchManager` or `BattleRoyaleController`.

## Important boundaries

- The server remains authoritative for match completion and winner selection.
- The current match snapshot does not contain a server-computed placement for every player. This panel deliberately does not invent a placement number.
- The CONTINUE button only dismisses the results overlay. It does not disconnect Netcode, leave the Multiplayer Services party, change the match assignment, or return the player to the lobby.
- A coordinated return-to-party flow still needs a client disconnect/scene transition and a safe party-session handoff. It must be implemented separately from this display component.
- Unity Editor compilation, Ghost baking, device UI layout, and live multiplayer behavior have not yet been validated by this source commit.
