# RECON Codebase Audit

Audit date: 2026-12-23  
Audited branch: `main`  
Working branch: `recon-code-completion`

## Repository scope

The current repository contains C# source files under `Assets/Scripts/RECON`, a README, a `.gitignore`, and development documentation. It does **not** currently contain a complete Unity project: no `Packages/manifest.json`, `ProjectSettings/ProjectVersion.txt`, scenes, prefabs, or Unity build configuration were found at the repository root.

This means the source can be reviewed, but it cannot yet be compiled or functionally tested from this repository alone.

## Existing gameplay scripts

The current RECON folder contains **21 scripts**:

- BattleRoyaleController
- CameraPerspectiveController
- CharacterAnimationController
- CharacterCustomization
- CharacterSelectionManager
- LootItem
- LootRarity
- LootRarityVisual
- LootSpawner
- MatchManager
- MobileInput
- MobileInputUpdater
- PlayerHealth
- PlayerLootCollector
- PlayerMotor
- PlayerRespawnController
- SafeZoneController
- TeamDeathmatchController
- TeamManager
- WeaponController
- WeaponInventory

## Existing behavior confirmed by source review

- Player health defaults to 200 HP and armour defaults to 0, with a maximum armour value of 100.
- Player movement uses Unity CharacterController and reads the static MobileInput values.
- Camera perspective supports first-person and third-person views.
- WeaponController supports raycast shooting, ammunition, reloading, aiming, muzzle flash and audio.
- WeaponInventory supports three weapon slots and keyboard switching.
- LootSpawner uses weighted rarity selection and configured spawn points.
- PlayerLootCollector currently handles health, armour and ammunition pickups. Weapon pickups are not implemented.
- SafeZoneController currently has a 1,500 m starting radius, 50 m final radius, 90-second initial wait, 60-second later waits, a 10-second countdown, and five shrink phases. The first target is 1,100 m; the remaining four targets divide the 1,100 m to 50 m range evenly.
- PlayerHealth currently has no damage-instigator parameter or kill attribution.
- PlayerRespawnController currently respawns after every elimination without checking the active game mode.
- MatchManager, BattleRoyaleController, TeamDeathmatchController and TeamManager are currently local MonoBehaviour systems, not network-authoritative systems.

## Important gaps to address before public multiplayer

1. Weapon damage is applied directly from a local Physics.Raycast. This is suitable only for an early local prototype; it must not be trusted in competitive online play.
2. Health, ammunition, match state, loot collection, player elimination and safe-zone state are not yet server-authoritative.
3. The battle royale respawn flow needs a mode policy: eliminated battle royale players should remain eliminated, while respawn can remain available in modes such as Team Deathmatch.
4. Weapon pickups are not implemented.
5. MobileInput currently exposes movement, look, fire, aim and jump, but no dedicated reload, pickup or weapon-switch input methods.
6. The code has not been compiled or tested in a Unity Editor project.
7. Inspector references, prefab setup, animation parameter names, input configuration and scene wiring remain unverified.

## Recent code changes on recon-code-completion

- Expanded `MobileInput.cs` with safe movement/look setters, held sprint/fire/aim controls, one-frame jump/reload/pickup requests, three direct weapon-slot requests, next/previous weapon requests, and frame/all-input reset methods.
- Preserved the original public setters on `Move`, `Look`, `FireHeld`, `AimHeld` and `JumpPressed` so existing UI scripts are less likely to break.
- The new input methods are collection APIs only; gameplay consumers and touch UI wiring are not yet complete.
- Unity compilation and in-editor testing remain outstanding.

## Preservation policy

- `main` remains the original baseline.
- All completion work is performed on `recon-code-completion`.
- Existing scripts are not deleted during the preparation stage.
- New networking code is added separately from the legacy MonoBehaviour prototype.
- A feature is marked complete only after compilation and an appropriate functional test in Unity.
