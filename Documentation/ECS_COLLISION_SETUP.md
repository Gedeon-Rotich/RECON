# RECON ECS Collision and Character Controller Foundation

Status: Collision package dependencies are pinned in the project manifest. The character controller has not yet been attached to the RECON Ghost prefab or wired into predicted movement. No Unity import, compilation, baking, or runtime test has been performed.

## Packages added

- `com.unity.physics` 1.4.3 — ECS collision world and physics queries.
- `com.unity.charactercontroller` 1.4.1 — Unity's customizable Entities character controller.

Unity describes Unity Physics as a network-ready ECS physics library. Unity's Character Controller package provides a customizable character controller for Entities and includes a **Standard Characters** sample intended as a starting point.

References:
- Unity Physics package: https://docs.unity3d.com/6000.0/Documentation/Manual/com.unity.physics.html
- Entities Character Controller package: https://docs.unity3d.com/6000.0/Documentation/Manual/com.unity.charactercontroller.html

## Import the reference sample in Unity

1. Open the RECON project in the pinned Unity Editor version.
2. Open **Window → Package Manager**.
3. Select **Character Controller** in the In Project list.
4. Open the **Samples** section.
5. Import **Standard Characters**.
6. Inspect the sample character prefab, authoring components, baking setup, and simulation systems before adapting them.
7. Keep the sample files in their sample folder; do not overwrite RECON's own scripts.

## RECON integration rules

- The ECS Ghost remains the network-owned player entity.
- Character movement must run in the predicted simulation path and on the server.
- Client-only camera and touch UI remain presentation/input layers; they must not authoritatively move the Ghost.
- Collision queries and character-controller state must be simulated consistently during client prediction and server simulation.
- Static level geometry must be baked into the ECS physics world. Do not assume ordinary GameObject colliders automatically become Unity Physics collision bodies.
- The existing MonoBehaviour `PlayerMotor` stays as a local prototype and must not run on the ECS Ghost.
- Do not add a second independent movement controller to the same Ghost.

## Next implementation steps

1. Compare the imported Standard Characters sample against RECON's current `RECONPlayerInput` and `RECONPlayerMovementState`.
2. Add the sample's required character body, collider, and authoring components to the RECON player Ghost.
3. Replace the temporary flat-ground movement with the sample's collision-aware character update, preserving RECON's walk/sprint/crouch/jump inputs.
4. Ensure the character controller update participates correctly in Netcode prediction and rollback.
5. Add a baked test floor, wall, ramp, and step to the shared SubScene.
6. Validate collision on a host/server and at least two clients before moving to camera integration.

## Validation checklist

- [ ] Both packages resolve in Package Manager without dependency conflicts.
- [ ] Standard Characters sample imports successfully.
- [ ] RECON Ghost bakes with the required character controller components.
- [ ] A player stops against a wall.
- [ ] A player walks up a supported slope and step.
- [ ] A player remains grounded on uneven geometry.
- [ ] Jumping and falling work with collision.
- [ ] Crouch changes the collision shape and can stand only when there is headroom.
- [ ] Two clients see consistent collision-aware movement.
- [ ] Dedicated server and clients agree after prediction correction.

Until these checks pass, RECON's ECS movement is still the temporary flat-ground prototype described in `ECS_PLAYER_MOVEMENT.md`.
