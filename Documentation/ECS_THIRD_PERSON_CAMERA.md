# RECON ECS Third-Person Camera

Status: The first client-side third-person camera bridge and Editor setup command are committed. This is a hybrid presentation camera: it reads the locally owned ECS Ghost transform and moves a regular Unity Camera GameObject. It does not write to the Ghost or authoritatively control movement.

## Files

- `Assets/Scripts/RECON/RECONEntityThirdPersonCamera.cs`
  - Finds the locally owned entity with `RECONPlayerTag`, `GhostOwnerIsLocal`, and `LocalTransform`.
  - Reads the predicted player position and body yaw.
  - Uses mobile right-look vertical delta and desktop mouse Y for camera pitch.
  - Uses the existing player movement input system for body yaw.
  - Supports third-person shoulder offset, hold-to-aim shoulder offset, and FOV changes.
  - Smooths camera position and rotation.
  - Uses a Unity GameObject Physics sphere cast to shorten the camera arm when an obstacle is between the player and camera.
  - Exposes `GetAimRay()` for later weapon/crosshair integration.
- `Assets/Editor/RECONEntityCameraBuilder.cs`
  - Adds menu command **RECON → ECS → Create Local Third-Person Camera**.
  - Creates a tagged Main Camera if one does not exist, then attaches the ECS camera component.

## Editor setup

1. Open the regular client gameplay scene (not the Entities SubScene).
2. Ensure the shared Entities SubScene containing the player Ghost spawner is loaded.
3. Choose **RECON → ECS → Create Local Third-Person Camera**.
4. Keep the created Main Camera GameObject in the regular scene, outside the Entities SubScene.
5. Ensure the scene has only one active Main Camera and one AudioListener.
6. Make sure the client world is the default GameObject injection world used by this scene. The camera reads `World.DefaultGameObjectInjectionWorld`.
7. Keep the camera component off the dedicated server/headless scene.

## Default behavior

| Setting | Third person | Aiming |
|---|---:|---:|
| Follow distance | 3.6 m | 2.0 m |
| Shoulder offset X | 0.38 m | 0.58 m |
| Camera height | 1.45 m | 1.45 m |
| Field of view | 70° | 52° |
| Pitch range | -35° to 70° | -35° to 70° |

The Aim button already exists in the mobile HUD and sets `MobileInput.AimHeld`. Desktop right mouse button is the fallback aim input. Aiming tightens the camera and changes shoulder offset/FOV; weapon spread, movement speed, and server-side aim state are not changed by this camera component.

## Input and movement ownership

- The ECS movement input system continues to apply horizontal look delta to the player Ghost yaw.
- The camera reads the Ghost's current yaw and applies only local camera pitch.
- The camera reads the same mobile look delta before `MobileInputUpdater` clears one-frame input in LateUpdate.
- The camera is presentation only. It does not set player LocalTransform, movement, firing, damage, or aim authority.
- The main camera follows the locally owned player entity; remote Ghosts do not get their own active local camera.

## Collision limitation

The current camera obstruction check uses **UnityEngine.Physics.SphereCast**, which queries the regular GameObject PhysX scene. It does not query the separate Unity Physics collision world baked from Entities SubScenes. For reliable camera blocking in this first hybrid pass, keep client-side camera-blocker colliders in the regular scene (outside the Entities SubScene) and put them on layers included by the camera's Collision Mask.

The ECS character controller still uses baked Unity Physics collision bodies for player movement. These are separate collision queries. A later camera-physics pass can replace the GameObject SphereCast with an ECS Unity Physics collider cast against the baked collision world.

## Important integration checks

- The camera expects one locally owned `RECONPlayerTag` Ghost in the client world.
- It uses `World.DefaultGameObjectInjectionWorld`; verify that this is the client world in the actual Netcode bootstrap configuration.
- The player Ghost body yaw is updated by the predicted movement system. Test camera and body alignment during reconciliation and simulated latency.
- Mobile look is frame-based. Test at low frame rates and while the game is busy.
- Keep the player capsule out of the camera collision mask to avoid self-obstruction if a GameObject representation is added later.
- This first camera pass does not yet add first-person switching, camera recoil, aim sway, free-look, target lock, or spectator camera support.
- No Unity compilation, scene setup, Android testing, or multiplayer validation has been performed.

## Validation checklist

- [ ] Unity imports the new camera and Editor builder scripts without compiler errors.
- [ ] The Editor menu creates or updates one Main Camera.
- [ ] The client camera finds the locally owned player Ghost after the server spawns it.
- [ ] The camera follows the local player while other players move independently.
- [ ] Mobile look rotates body yaw and camera pitch in the expected directions.
- [ ] Desktop mouse input behaves correctly.
- [ ] Holding Aim tightens the shoulder offset and FOV; releasing restores third person.
- [ ] Camera obstruction works against the configured GameObject blocker colliders.
- [ ] No camera or input scripts run in the dedicated server build.
- [ ] Two-client test confirms each client follows only its own player Ghost.

## References

- Unity Character Controller third-person setup: https://docs.unity.cn/Packages/com.unity.charactercontroller@1.2/manual/get-started-third-person.html
- Unity Standard Characters implementation overview: https://docs.unity.cn/Packages/com.unity.charactercontroller@1.2/manual/get-started-implementation-overview.html
- Unity Entities transform concepts: https://docs.unity.cn/Packages/com.unity.entities@1.4/manual/transforms-concepts.html
