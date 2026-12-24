# RECON ECS Collision and Character Controller

Status: The first collision-aware ECS character controller integration is committed. It is based on Unity's official Entities Character Controller Standard Characters / Netcode sample pattern. It is source-level work only: Unity import, compilation, Ghost baking, and multiplayer collision tests are still pending.

## Packages

For the Unity 6000.7 editor baseline, **Entities**, **Unity Physics**, and **Character Controller** are editor-managed core packages. They should not be pinned to older 1.x versions in `Packages/manifest.json`; the editor supplies the compatible versions. The project manifest keeps Netcode for Entities at 7.1.0.

Unity describes Character Controller as a customizable controller solution for Entities. The package's **Standard Characters** sample is the intended starting point for custom characters.

## New RECON implementation

- `Assets/RECON/Entities/RECONCharacterControllerComponents.cs`
  - Character controller settings and control components.
  - Walk, sprint, crouch speed multipliers, jump, gravity, air movement and slope settings.
- `Assets/RECON/Entities/RECONCharacterControllerAuthoring.cs`
  - Calls `KinematicCharacterUtilities.BakeCharacter`.
  - Adds the RECON controller tag, settings and control data.
- `Assets/RECON/Entities/RECONCharacterControllerProcessor.cs`
  - Uses Unity's kinematic character utilities for grounding, slope/step handling, movement collision resolution and overlap decollision.
  - Preserves look-driven facing so RECON can strafe while aiming.
- `Assets/RECON/Entities/RECONCharacterControllerSystems.cs`
  - Runs the physics update in `KinematicCharacterPhysicsUpdateGroup`.
  - Runs the variable-rate character update in Netcode's predicted simulation group.
- `Assets/RECON/Entities/RECONCharacterControllerInputSystem.cs`
  - Transfers RECON's networked input command into the character controller's fixed-step control component.
- `Assets/RECON/Entities/RECONCharacterGhostVariants.cs`
  - Registers Ghost variants for `KinematicCharacterBody`, `CharacterInterpolation`, and `TrackedTransform`.
- `Assets/RECON/Entities/RECONPlayerMovementSystems.cs`
  - Keeps the old flat-ground movement as a fallback for entities without `RECONCharacterControllerTag`; it is skipped for Ghosts with the new controller.

## Required player Ghost prefab setup

The authoring script expects a real Physics Shape collider on the same GameObject.

1. Open the ECS player Ghost prefab under `Assets/Prefabs/`.
2. Add **Physics Shape Authoring** to the root GameObject.
3. Set Shape Type to **Capsule**.
4. Start with a capsule radius around `0.4` and height around `1.8` metres. Keep the root transform scale at `(1, 1, 1)`.
5. Set collision response to **Collide**.
6. Add `RECONPlayerAuthoring` and `RECONCharacterControllerAuthoring` to the same root.
7. Keep the Ghost Authoring Component on the root:
   - Default Ghost Mode: **Owner Predicted**.
   - Has Owner: enabled.
   - Support Auto Command Target: enabled.
   - Keep the transform synchronized.
8. In Ghost Authoring Inspection, set the `PhysicsVelocity` component variant to `DontSerializeVariant` (matching Unity's third-person character Ghost setup).
9. Make sure the prefab is in the Ghost Collection.
10. Re-bake the player prefab and the shared Entities SubScene.
11. Keep the old MonoBehaviour `PlayerMotor` off this ECS Ghost. Do not add a second controller to it.

The `RECONCharacterControllerAuthoring` Baker invokes Unity's `KinematicCharacterUtilities.BakeCharacter`, which creates the kinematic character body, character properties, hit/impulse buffers and physics body state. The Physics Shape Authoring component supplies the capsule PhysicsCollider.

## Required level collision setup

1. Open the shared Entities SubScene.
2. Add a floor, walls, ramps and steps.
3. Add **Physics Shape Authoring** to each static level collider.
4. Ensure the level geometry is included in the same baked physics world used by the server and clients.
5. Keep a clear floor under the initial spawn grid. The current spawner positions players at Y=1.

Ordinary GameObject colliders outside the baked Entities physics world are not automatically valid collision geometry for the ECS character controller.

## Current control behavior

- Existing left joystick: movement.
- Existing right look area: rotates body yaw.
- Sprint button: increases ground speed.
- Crouch button: reduces ground speed.
- Jump button: one-shot Netcode InputEvent.
- Desktop fallback: WASD/arrow keys, mouse X, Left Shift, Left Control, Space.

Crouch currently changes movement speed only. The capsule remains standing height; crouch collider resizing and ceiling clearance checks are a later step. The ECS camera rig has not yet been integrated, so look currently rotates the player body rather than a complete orbit camera.

## Prediction and replication

The input is collected for the locally owned Ghost, sent as Netcode input, and applied in the predicted fixed-step group. The character controller's physics update runs in the package's kinematic character physics group, which is integrated with Netcode prediction. The variable update is scheduled after the predicted fixed-step group.

Ghost variants are registered for the character controller's internal body, interpolation, and tracked-transform data. Confirm the resulting variants in the Ghost Authoring Inspection component after baking.

## Validation checklist

- [ ] Package Manager resolves all three packages without version conflicts.
- [ ] Physics Shape Authoring bakes a capsule PhysicsCollider on the player Ghost.
- [ ] The Ghost bakes KinematicCharacterBody, KinematicCharacterProperties and all required buffers.
- [ ] Ghost Authoring Inspection shows the RECON variants.
- [ ] Player stops at walls and does not pass through static collision.
- [ ] Player walks up supported ramps and steps.
- [ ] Grounding and slope limits behave correctly.
- [ ] Jump and gravity work with collision.
- [ ] Sprint and crouch speeds work.
- [ ] Two clients see consistent movement under prediction and simulated latency.
- [ ] Dedicated server and clients agree after prediction correction.
- [ ] 100-player load test confirms acceptable physics CPU cost.

## Known limitations

- No Unity Editor compilation or baking has been performed yet.
- Crouch collision resizing and headroom checks are not implemented in ECS.
- Camera orbit and animation integration are still pending.
- Input delta handling must be tested under low FPS and multiple fixed simulation ticks.
- Server-side movement sanity checks / anti-cheat validation are not implemented.
- The copied processor follows Unity's public Standard Characters sample pattern; it must be compiled against the exact package versions in this project before being treated as validated.

## References

- Unity Character Controller package: https://docs.unity.com/en-us/engine/6000.0/manual/packages-list/packages-all/pack-safe/com-unity-charactercontroller
- Unity's Standard Characters networking tutorial: https://github.com/Unity-Technologies/CharacterControllerSamples/blob/master/_Documentation/Tutorial/tutorial-netcodecharacters.md
- Third-person Ghost prefab setup: https://github.com/Unity-Technologies/CharacterControllerSamples/blob/master/_Documentation/Tutorial/tutorial-netcodecharacters-ghostprefab-thirdperson.md
- Third-person prediction setup: https://github.com/Unity-Technologies/CharacterControllerSamples/blob/master/_Documentation/Tutorial/tutorial-netcodecharacters-prediction-thirdperson.md


## Player head hitbox (ECS weapon raycasts)

For authoritative headshots, create a child GameObject beneath the ECS player Ghost root:

1. Name it `HeadHitbox` and position it over the character's head in local space.
2. Add **Physics Shape Authoring** and choose a compact sphere or capsule sized only around the head.
3. Add `RECONPlayerHitboxAuthoring` to the same child object. The default damage multiplier is 2.0.
4. Ensure the child collider is represented by a distinct Physics collider entity in the baked Entities hierarchy. The authoring Baker attaches server-only owner/region metadata to that collider entity.
5. Re-bake the player Ghost and shared SubScene, then inspect the collider entity in the Entities Hierarchy / Physics Debugger. Confirm it carries `RECONPlayerHitbox` and that the collider follows the player during movement and animation.
6. Test standing, crouched, jumping and moving targets, plus shots grazing the head and shots blocked by walls.

Do not assume that merely adding a child Physics Shape produces a separately queryable entity: Unity Physics may combine child shapes into a compound collider depending on hierarchy and body authoring. If the collider is combined, adjust the prefab so the head collider is independently represented before enabling headshot gameplay. A missing hitbox is treated as an ordinary body hit; no client can claim a headshot.

The server applies headshot multiplier before armor absorption. The current default multiplier is 2.0 and is a provisional balance value, not a final weapon-balance decision.
