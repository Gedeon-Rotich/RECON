# RECON Unity Project Setup

Status: Initial project baseline and Editor generators committed; Editor import and compilation pending.  
Working branch: `recon-code-completion`

## Pinned baseline

- Unity Editor: 6000.7.0f1 (Unity 6.7 LTS baseline)
- Multiplayer package: `com.unity.netcode` 7.1.0
- UI package: `com.unity.ugui` 2.0.0
- Multiplayer Services SDK: `com.unity.services.multiplayer` 2.4.0
- Primary platform: Android
- Rendering direction: Universal Render Pipeline (URP)
- Existing MonoBehaviour scripts remain the prototype while the ECS migration is built alongside them.

## Install through Unity Hub

Install the Unity 6.7 LTS Editor and include:
- Android Build Support
- Android SDK & NDK Tools
- OpenJDK

Keep the Editor version consistent across development machines.

## Package notes

Netcode for Entities 7.x is the Unity 6.7 generation of Unity Netcode. It has breaking API changes compared with the older Netcode for Entities 1.x line. Do not copy older 1.x examples into this project without checking the 7.x documentation.

The manifest includes Netcode for Entities, Unity UI (uGUI), and Unity Multiplayer Services SDK. The Multiplayer Services package provides session management for online parties and future matchmaking. Entities, Entities Graphics, Collections, Mathematics, Unity Physics, Entities Character Controller, URP and the Input System are delivered as Editor core packages in this Unity generation. Do not pin these editor-managed ECS core packages to older 1.x versions in Packages/manifest.json. Use the versions supplied by the selected Editor unless Unity's package documentation explicitly directs otherwise. Create the URP pipeline and renderer assets inside the Editor; installing the core package alone does not assign a render pipeline asset.

The existing scripts use the legacy `UnityEngine.Input` API. During the initial compatibility phase, configure Active Input Handling to **Both** so the existing prototype continues to accept input. Do not remove or rewrite the legacy input code until the replacement has been tested.

## Current project state

The repository contains project baseline files, gameplay prototype scripts, documentation and Editor utilities. The Editor utilities generate the starter scene/player prefab and mobile HUD, but the generated assets still need to be created and validated inside Unity. The project does not yet contain verified URP renderer assets, production scenes/prefabs, Android Player Settings, ECS gameplay systems or network Ghost prefabs.

## Configure Unity Multiplayer Services

Link the project to a Unity Dashboard project in **Edit → Project Settings → Services** before testing online sessions. See [MULTIPLAYER_SERVICES_SETUP.md](MULTIPLAYER_SERVICES_SETUP.md) for authentication, party session setup, limitations, and validation steps.

## Generate the prototype bootstrap scene

After opening the repository in the pinned Unity Editor and allowing scripts to compile:

1. Select **RECON → Setup → Create Bootstrap Scene and Player Prefab**.
2. The Editor utility creates `Assets/Prefabs/RECON_Player_Prototype.prefab` and `Assets/Scenes/RECON_Bootstrap.unity`.
3. The scene contains a ground plane, directional light, MatchManager, spawn point and one prototype player instance.
4. Save the generated assets and commit them from Git after checking the scene in the Editor.

## Generate the mobile HUD

1. Open `RECON_Bootstrap` or another gameplay scene.
2. Select **RECON → UI → Create Mobile HUD**.
3. The Editor utility creates `Assets/Prefabs/RECON_MobileHUD.prefab` and places an instance in the active scene.
4. Save the scene and test the controls on a physical Android device.

See [MOBILE_HUD.md](MOBILE_HUD.md) for the control layout and test checklist.

These generators create a local prototype sandbox. They do not provide final character art, production animations, network spawning, ECS Ghost setup or server-authoritative gameplay.

## First Editor validation checklist

1. Open this repository folder in Unity Hub using the pinned Editor generation.
2. Allow Package Manager to resolve the manifest.
3. Confirm Netcode for Entities 7.1.0 and uGUI 2.0.0 resolve without dependency errors.
4. Configure Active Input Handling to Both.
5. Create the URP pipeline assets using the Unity Editor's URP template or Package Manager workflow.
6. Confirm all C# scripts compile.
7. Generate the bootstrap scene and HUD, then inspect them for missing references or console errors.
8. Record the exact Editor patch and package versions after successful import.

Do not treat the project as build-ready until these checks pass.

## ECS camera

The client-side third-person camera bridge and Editor setup command are documented in [ECS_THIRD_PERSON_CAMERA.md](ECS_THIRD_PERSON_CAMERA.md). Keep the Main Camera in the regular client scene, outside the Entities SubScene; do not include it in the dedicated-server build.


## ECS weapon input foundation

The player Ghost now carries a compact weapon command payload alongside movement input:

- **FireHeld** and **AimHeld** are continuous states for automatic fire and aiming.
- **Reload** is an InputEvent, so a one-off reload press is not lost if an input packet is delayed.
- **AimPitchDegrees** is sampled from the local ECS third-person camera and clamped before it enters the command payload. Body yaw continues to come from the replicated/predicted player transform.

The player Ghost also bakes a starter **RECONWeaponConfig** and **RECONWeaponState**. The config holds starter damage, range, fire rate, magazine capacity, reload duration and reserve ammunition. Ammo and reload state are marked for Ghost replication; fire/reload timers remain server-side.

These are data and input foundations only. They do not yet fire a projectile, raycast, apply damage, or implement a server reload/fire-rate validator. The next ECS weapon step must consume these commands on the server, perform the hit query against the Entities physics world, and update vitals/ammo authoritatively. Do not use the legacy WeaponController raycast as multiplayer damage authority.


The ECS starter weapon data and server hitscan system are documented in [ECS_PLAYER_GHOST.md](ECS_PLAYER_GHOST.md). The server system requires a baked PhysicsCollider on player Ghosts and static level colliders in the shared Entities SubScene.


## ECS gameplay HUD

The gameplay HUD now reads local-player health, armor, ammunition, reload state, kills, damage dealt, and elimination status from a replicated ECS Ghost snapshot. See [ECS_GAMEPLAY_HUD.md](ECS_GAMEPLAY_HUD.md) for the data flow, setup, limitations, and validation checklist. Alive count, match state/timer, and safe-zone information remain on the legacy prototype path until their ECS systems are implemented.


## ECS Battle Royale match lifecycle

The dedicated server now tracks player Ghosts, warmup, alive count, match duration, and winner connection ID. Configure the match rules on `RECONPlayerAuthoring` on the player Ghost prefab. Client HUD values come from replicated `RECONMatchRuntime`. See [ECS_BATTLE_ROYALE_MATCH.md](ECS_BATTLE_ROYALE_MATCH.md) for setup and known admission-control limitations.


## ECS loot pickup

The player Ghost sends pickup requests through Netcode input, and the dedicated server validates and applies health, armor, ammunition and weapon pickups. The weighted loot spawner creates networked pickup Ghosts, while the three-slot weapon inventory supports server-authoritative switching and weapon drops. See [ECS_LOOT_PICKUP.md](ECS_LOOT_PICKUP.md) for prefab setup, server rules, limitations and validation.


## ECS weapon inventory

The player Ghost now has three replicated weapon slots, server-authoritative switching, weapon-class pickup support, and HUD slot labels. The mobile HUD's numbered buttons and keyboard keys 1–3 request slot changes. See [ECS_LOOT_PICKUP.md](ECS_LOOT_PICKUP.md) for weapon classes, pickup setup, server profiles and validation requirements.


## ECS loot spawning

The shared multiplayer SubScene can contain `RECONLootSpawnerAuthoring` with world-space spawn point transforms and a weighted list of pickup Ghost prefabs. When the match enters warmup, the dedicated server spawns one weighted pickup at each point. See [ECS_LOOT_PICKUP.md](ECS_LOOT_PICKUP.md) for prefab registration, configuration and limitations.


## ECS Battle Royale safe zone

The dedicated server now owns safe-zone timing, radius changes and out-of-zone damage through `RECONServerSafeZoneSystem`. Configure the initial 1500 m radius, 90-second first wait, 1100 m first target, 60-second later waits, 50 m final radius, and other tuning on `RECONPlayerAuthoring` on the player Ghost prefab. See [ECS_SAFE_ZONE.md](ECS_SAFE_ZONE.md) for the staged radius defaults, HUD behavior, setup and remaining validation work.


## ECS weapon dropping

The mobile HUD generator adds a **DROP** button, and keyboard **G** is the desktop test binding. Configure the `Weapon Drop Prefabs` list on `RECONLootSpawnerAuthoring` with one Ghost pickup prefab per weapon class. The dedicated server validates the request, spawns the matching pickup with the weapon's current magazine/reserve ammunition, clears the inventory slot and equips another available weapon. See [ECS_LOOT_PICKUP.md](ECS_LOOT_PICKUP.md) for the required prefab setup and validation checklist.


## Dedicated match admission authoring

For the server-side shared Entities SubScene, add `RECONMatchAdmissionAuthoring` alongside the player spawner. Keep **Require Admission Roster** enabled for production. The trusted server adapter must populate the baked `RECONMatchAdmissionEntry` buffer after validating the authenticated connection against the match allocation roster. Do not populate this buffer from client RPC fields. See [MATCHMAKING_ARCHITECTURE.md](MATCHMAKING_ARCHITECTURE.md) for the complete contract and remaining backend work.

For local isolated development only, the roster requirement may be disabled to retain the existing unique-solo fallback. Never ship a public server with that bypass enabled.
