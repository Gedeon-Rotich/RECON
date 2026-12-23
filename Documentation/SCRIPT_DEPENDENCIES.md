RECON – Script Dependencies

This document describes how the current RECON scripts connect.

1. Player Systems

PlayerMotor.cs

Dependencies:

- MobileInput.cs
- Unity CharacterController
- Unity Animator

Purpose: Handles player movement and jumping.

MobileInput.cs

Dependencies:

- None

Purpose: Stores mobile movement, camera, firing, aiming and jumping input.

PlayerHealth.cs

Dependencies:

- None

Purpose: Manages player health, armour, damage and elimination.

Maximum health currently configured: 200 HP.

2. Camera Systems

CameraPerspectiveController.cs

Dependencies:

- MobileInput.cs
- Unity Camera
- Player transform

Purpose: Supports first-person and third-person camera perspectives.

3. Weapon Systems

WeaponController.cs

Dependencies:

- MobileInput.cs
- PlayerHealth.cs
- Player camera
- Optional muzzle flash and audio references

Purpose: Handles shooting, aiming, ammunition and reloading.

WeaponInventory.cs

Dependencies:

- WeaponController.cs
- Weapon GameObjects

Purpose: Manages weapon slots and switching.

4. Character Systems

CharacterSelectionManager.cs

Dependencies:

- Character prefabs
- Preview position
- Unity transforms

Purpose: Manages character selection and preview.

CharacterCustomization.cs

Dependencies:

- Customization GameObjects

Purpose: Allows selection of character customization items.

CharacterAnimationController.cs

Dependencies:

- Unity Animator

Purpose: Provides an interface for movement and jump animation parameters.

Important: Its methods still need to be connected to the player movement system.

5. Current Integration Status

The scripts have been added to GitHub as source files.

They have NOT yet been confirmed to compile or function together in Unity.

The following require attention during integration:

- Check Animator parameter names.
- Prevent multiple scripts from controlling the same Animator parameters.
- Verify all Inspector references.
- Check mobile input and keyboard input compatibility.
- Verify player elimination and respawning.
- Test weapon damage and ammunition.
- Test camera perspective switching.
- Add null-reference and invalid-input protection.

6. Systems Still To Be Developed

- Battle Royale match management.
- Team Deathmatch management.
- Multiplayer networking.
- Lobby and matchmaking.
- Mobile HUD.
- Inventory interface.
- Audio management.
- Save and progression systems.

7. Integration Rule

Every new script must be checked against existing scripts before being added to the project.

RECON must be compiled and tested in Unity before any feature is considered complete.
