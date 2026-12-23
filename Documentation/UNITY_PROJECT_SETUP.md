# RECON Unity Project Setup

Status: Initial project baseline committed; Editor import and compilation pending.  
Working branch: `recon-code-completion`

## Pinned baseline

- Unity Editor: 6000.7.0f1 (Unity 6.7 LTS baseline)
- Multiplayer package: `com.unity.netcode` 7.1.0
- Primary platform: Android
- Rendering direction: Universal Render Pipeline (URP)
- Existing MonoBehaviour scripts remain the prototype while the ECS migration is built alongside them.

The Editor revision string must be verified against the installed Unity Hub build. If Unity Hub installs a later 6000.7 patch, update ProjectVersion.txt to that exact installed version before opening the project.

## Install through Unity Hub

Install the Unity 6.7 LTS Editor and include:
- Android Build Support
- Android SDK & NDK Tools
- OpenJDK

Keep the Editor version consistent across development machines.

## Package notes

Netcode for Entities 7.x is the Unity 6.7 generation of Unity Netcode. It has breaking API changes compared with the older Netcode for Entities 1.x line. Do not copy older 1.x examples into this project without checking the 7.x documentation.

Entities, Entities Graphics, Collections and Mathematics are delivered as Editor core packages in this Unity generation. Use the versions supplied by the selected Editor unless Unity's package documentation explicitly directs otherwise.

The existing scripts use the legacy `UnityEngine.Input` API. During the initial compatibility phase, configure Active Input Handling to **Both** so the existing prototype continues to accept input while the mobile Input System actions and HUD are built. Do not remove or rewrite the legacy input code until the replacement has been tested.

## Current project state

This commit establishes only the Editor version file and package manifest. It does not yet contain:
- A verified Unity-generated ProjectSettings asset set
- URP renderer and pipeline assets
- Scenes or prefabs
- Input Actions or mobile HUD
- Android Player Settings
- ECS gameplay systems or Ghost prefabs

## First Editor validation checklist

1. Open this repository folder in Unity Hub using the pinned Editor generation.
2. Allow Package Manager to resolve the manifest.
3. Confirm Unity Netcode 7.1.0 is installed without dependency errors.
4. Configure Active Input Handling to Both.
5. Create the URP pipeline assets using the Unity Editor's URP template or Package Manager workflow.
6. Confirm all existing C# scripts compile before adding new gameplay systems.
7. Record the exact Editor patch and package versions in this document after successful import.

Do not treat the project as build-ready until these checks pass.
