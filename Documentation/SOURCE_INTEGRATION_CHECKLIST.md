# RECON Source Integration Checklist

Status: Source-level review completed; Unity integration and validation pending.  
Working branch: `recon-code-completion`

## Reviewed source areas

- Player input collection and frame-reset behavior
- Character movement and camera perspective
- Character animation and customization/selection
- Health, armour, elimination and Team Deathmatch respawn policy
- Battle Royale registration, alive-player tracking and winner detection
- Match lifecycle and timer
- Team registration and Team Deathmatch scoring
- Safe-zone timing and radius progression
- Weapon firing/reload/ammunition and three-slot inventory
- Loot definitions, rarity visuals, weighted spawning and collection

## Source-level fixes made during completion

- Added missing `LootType.cs`, which was referenced by existing loot scripts.
- Expanded mobile input requests and added safe frame/application reset behavior.
- Hardened player movement, weapon handling, inventory switching and loot collection.
- Corrected Battle Royale respawn policy so eliminated BR players remain eliminated.
- Fixed Battle Royale initialization when match start happens before event subscription.
- Restored player elimination subscriptions after controller re-enabling.
- Preserved the match participant threshold when players disconnect.
- Updated the codebase audit with current script inventory and remaining limitations.

## Known functional gaps

- Weapon loot is declared as a loot category, but the complete weapon pickup-to-inventory flow is not implemented.
- Existing weapon hit detection and damage are local prototype behavior, not server-authoritative.
- Match state, player movement, health, ammo, loot, zone state and winner selection are still MonoBehaviour prototype logic.
- Mobile input request APIs exist, but the final touch HUD and button wiring have not been created.
- Scene, prefab, animation-controller and Inspector references are not yet configured or verified.

## Unity project creation gates

1. Select and pin a Unity Editor version compatible with the chosen Entities and Netcode for Entities package versions.
2. Add `Packages/manifest.json` and `ProjectSettings/ProjectVersion.txt`.
3. Create the project folder structure, scenes, input configuration and Android player settings.
4. Build player, weapon, loot and safe-zone prefabs with their required components and references.
5. Wire mobile HUD controls to the input API.
6. Open the project in Unity and resolve all compiler errors and warnings.
7. Run local gameplay tests, then small multiplayer tests before increasing simulated player counts.
8. Validate Android builds and profile performance on target devices.

## Important completion rule

This checklist records source review only. Do not mark a gameplay feature complete until the Unity project compiles and the feature passes an appropriate in-Editor or device test. Netcode migration and 100-player load validation are separate later milestones.
