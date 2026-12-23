# RECON Mobile HUD

Status: HUD prefab generator committed; Unity Editor generation and Android multi-touch testing pending.

## Generate the HUD

1. Open the project in the pinned Unity Editor version.
2. Open the generated `RECON_Bootstrap` scene.
3. Wait for package imports and compilation to finish.
4. Select **RECON → UI → Create Mobile HUD**.
5. The tool creates `Assets/Prefabs/RECON_MobileHUD.prefab` and places an instance in the active scene.
6. Save the scene.

The generator creates a Screen Space - Overlay Canvas, Canvas Scaler, Graphic Raycaster and an EventSystem if one is not already present.

## Included controls

- Left movement joystick.
- Transparent right-side camera-look touch area.
- Hold: Fire, Aim, Sprint and Crouch.
- Tap: Jump, Reload and Pickup.
- Direct weapon slots 1, 2 and 3.

Crouch is a hold action: the player crouches while the button is held and returns to standing when released. Desktop testing can use Left Control. Crouching lowers the CharacterController height while preserving its foot position, reduces movement speed, and prevents standing when an overhead collider blocks the standing capsule.

These controls are local prototype input only; they are not network-authoritative.

## Layout notes

- The look area is created behind visible controls.
- The joystick is bottom-left; combat actions are bottom-right.
- The HUD uses a 1920 × 1080 reference resolution with a 0.5 Canvas Scaler match.
- Adjust positions and sizes for target aspect ratios, safe areas and thumb reach.
- Keep all touch targets' Image Raycast Target enabled.

## Test checklist

- [ ] Generate the HUD in Unity without compiler errors.
- [ ] Confirm the prefab appears under `Assets/Prefabs`.
- [ ] Confirm the scene contains one EventSystem and one HUD instance.
- [ ] Test joystick movement and camera drag.
- [ ] Hold crouch while moving; verify reduced speed and lower capsule.
- [ ] Release crouch under open sky; verify the player stands.
- [ ] Hold crouch under a low ceiling; verify standing is blocked until clear.
- [ ] Confirm crouch releases on finger-up, pointer-exit and HUD disable.
- [ ] Confirm sprint does not override crouch speed.
- [ ] Test simultaneous touch inputs on a physical Android device.

## Limitations

- Unity Editor compilation and Android device tests have not yet been performed.
- This is a functional prototype layout, not final artwork.
- Health/ammo indicators, minimap, kill feed, inventory panel, settings and network session UI remain future work.
