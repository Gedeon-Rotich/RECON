# RECON ECS Player Movement

Status: First predicted movement and input systems are committed. They are source-level implementation only; Unity compilation, Netcode code generation, collision tests, and multiplayer play tests have not yet been run.

## Files

- `Assets/RECON/Entities/RECONPlayerComponents.cs`
  - Adds `RECONPlayerInput : IInputComponentData`.
  - Adds replicated `RECONPlayerMovementState`.
  - Adds baked `RECONPlayerMovementConfig`.
  - Extends `RECONPlayerAuthoring` with walk, sprint, crouch, jump, gravity, ground height, and look sensitivity settings.
- `Assets/RECON/Entities/RECONPlayerMovementSystems.cs`
  - Collects keyboard and existing `MobileInput` values in `GhostInputSystemGroup` for the locally owned player.
  - Retains flat-ground fallback only for entities without `RECONCharacterControllerTag`.
- `Assets/RECON/Entities/RECONCharacterController*`
  - Adds the Unity Entities kinematic character controller, Ghost variants, and predicted input bridge.
  - Handles collision-aware movement, grounding, slopes, steps and overlap resolution using Unity's Character Controller package.

## Controls carried into ECS

| Input | Mobile | Desktop fallback |
|---|---|---|
| Move | Existing left joystick | WASD / arrow keys |
| Look | Existing right-side look area | Mouse X |
| Sprint | Existing hold Sprint button | Left Shift |
| Crouch | Existing hold Crouch button | Left Control |
| Jump | Existing Jump button | Space |

The existing `MobileInput` class remains the input source. The new ECS input system reads it and writes the Netcode input component for the locally owned Ghost. The old MonoBehaviour `PlayerMotor` remains in the repository for the prototype and is not the movement authority for the ECS Ghost.

## Required Ghost prefab setup

1. Open the player Ghost prefab.
2. Ensure `RECONPlayerAuthoring` is attached to the root. Its Baker adds the ECS input, movement state and movement configuration components.
3. Ensure **Ghost Authoring Component** is attached.
4. Enable **Has Owner** and **Support Auto Command Target**.
5. Set **Default Ghost Mode** to **Predicted**.
6. Ensure the Ghost serializes its transform and is included in the Ghost collection.
7. Bake the prefab and shared SubScene.
8. Use the existing spawner to create the Ghost on the server.

Do not put the old `PlayerMotor` component on the ECS Ghost as a second movement controller.

## Simulation behavior

- Input is collected only for `GhostOwnerIsLocal`.
- Netcode's input command stream synchronizes the compact input component.
- The movement system runs in the predicted simulation group and processes entities with `Simulate`.
- The owning client predicts its movement; the server runs the same deterministic movement rules and replicates the resulting transform.
- Sprint and crouch select different movement speeds.
- Jump and gravity update vertical position against a temporary flat ground plane.
- Look input rotates the player around the vertical axis before movement direction is calculated.

## Current limitations and next milestones

- The collision-aware controller source is now committed, but the player Ghost prefab still needs `Physics Shape Authoring` (Capsule) and `RECONCharacterControllerAuthoring` added in the Unity Editor.
- Crouch currently changes movement speed only; the capsule does not yet shrink and there is no ceiling-clearance check.
- Look input rotates the Ghost body; the third-person camera rig is not yet migrated.
- Animation state synchronization is not yet implemented.
- The existing mobile input is frame-based. It must be validated against Netcode tick timing on device.
- No server-side speed/teleport/acceleration anti-cheat checks exist yet.
- No Unity compile, Ghost baking, or runtime validation has been performed.

See `ECS_COLLISION_SETUP.md` for required prefab and level collision setup. The old `PlayerMotor` remains for the MonoBehaviour prototype and must not be attached to the ECS player Ghost.

## Validation checklist

- [ ] Package Manager resolves Netcode for Entities 7.1.0 and required Entities dependencies.
- [ ] Source generation succeeds for `RECONPlayerInput`.
- [ ] The player Ghost prefab contains the input and movement components after baking.
- [ ] Ghost Authoring has owner and auto command target enabled.
- [ ] A local client moves its own Ghost with keyboard input.
- [ ] A local client moves its own Ghost with the mobile joystick.
- [ ] Look rotates the owning player's Ghost.
- [ ] Sprint and crouch change movement speed.
- [ ] Jump works and gravity returns the Ghost to the ground plane.
- [ ] A second client sees the first player's replicated movement.
- [ ] The dedicated server simulates the same movement and rejects no valid input due to missing command data.
- [ ] A 2-client test shows no duplicate local movement controllers on the same Ghost.

## References

- Unity MPS SDK Netcode for Entities tutorial (Ghost ownership, auto command target, input collection and predicted movement): https://docs.unity.com/en-us/mps-sdk/build-with-netcode-for-entities
- Netcode for Entities command stream: https://docs.unity.cn/Packages/com.unity.netcode@latest/manual/command-stream.html
- Netcode for Entities predicted simulation: https://docs.unity.cn/Packages/com.unity.netcode@latest/manual/prediction.html
