# RECON Unity Project Setup

Status: Initial project baseline committed; Editor import and compilation pending.  
Working branch: `recon-code-completion`

## Pinned baseline

- Unity Editor: 6000.7.0f1 (Unity 6.7 LTS baseline)
- Multiplayer package: `com.unity.netcode` 7.1.0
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

Entities, Entities Graphics, Collections, Mathematics, URP and the Input System are delivered as Editor core packages in this Unity generation. Use the versions supplied by the selected Editor unless Unity's package documentation explicitly directs otherwise. Create the URP pipeline and renderer assets inside the Editor; installing the core package alone does not assign a render pipeline asset.

The existing scripts use the legacy `UnityEngine.Input` API. During the initial compatibility phase, configure Active Input Handling to **Both** so the existing prototype continues to accept input while the mobile Input System actions and HUD are built. Do not remove or rewrite the legacy input code until the replacement has been tested.

## Current project state

This baseline establishes the Editor version file, package manifest and initial asset folders. It does not yet contain:
- A verified Unity-generated ProjectSettings asset set
- URP renderer and pipeline assets
- Scenes or prefabs
- Input Actions or mobile HUD
- Android Player Settings
- ECS gameplay systems or Ghost prefabs

## Generate the prototype bootstrap scene

After opening the repository in the pinned Unity Editor and allowing scripts to compile:

1. Select **RECON → Setup → Create Bootstrap Scene and Player Prefab** from the Unity menu.
2. The Editor utility creates `Assets/Prefabs/RECON_Player_Prototype.prefab` and `Assets/Scenes/RECON_Bootstrap.unity`.
3. The scene contains a ground plane, directional light, MatchManager, spawn point and one prototype player instance.
4. The player prefab contains a CharacterController, local movement, health, camera perspective, a starter weapon and a three-slot inventory with that weapon assigned.
5. Save the generated assets and commit them from Git after checking the scene in the Editor.

This generator is a starter sandbox only. It does not provide final character art, animations, mobile HUD, network spawning, ECS Ghost setup or server-authoritative gameplay.

## First Editor validation checklist

1. Open this repository folder in Unity Hub using the pinned Editor generation.
2. Allow Package Manager to resolve the manifest.
3. Confirm Unity Netcode 7.1.0 is installed without dependency errors.
4. Configure Active Input Handling to Both.
5. Create the URP pipeline assets using the Unity Editor's URP template or Package Manager workflow.
6. Confirm all existing C# scripts compile before adding new gameplay systems.
7. Record the exact Editor patch and package versions in this document after successful import.

Do not treat the project as build-ready until these checks pass.
