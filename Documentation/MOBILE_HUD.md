# RECON Mobile HUD

Status: HUD prefab generator committed; Unity Editor generation and Android multi-touch testing pending.

## Generate the HUD

1. Open the project in the pinned Unity Editor version.
2. Open the scene you want to test (the generated `RECON_Bootstrap` scene is suitable).
3. Wait for package imports and compilation to finish.
4. Select **RECON → UI → Create Mobile HUD**.
5. The tool creates `Assets/Prefabs/RECON_MobileHUD.prefab` and places an instance in the active scene.
6. Save the scene.

The generator also creates an EventSystem with the legacy Standalone Input Module if the scene does not already have one. Keep Active Input Handling set to **Both** while the prototype still uses legacy keyboard input.

## Included controls

- Left movement joystick.
- Transparent right-side camera-look touch area.
- Hold: Fire, Aim and Sprint.
- Tap: Jump, Reload and Pickup.
- Direct weapon slots 1, 2 and 3.

The touch controls use the existing `MobileInput` state. They are local prototype controls, not network-authoritative actions.

## Layout and interaction notes

- The right-side look area is created first, behind the buttons, so its drag surface does not cover the controls.
- The joystick and action controls use screen anchors and a Canvas Scaler with a 1920 × 1080 reference resolution.
- The layout is a starting point, not a final competitive HUD. Adjust button positions and sizes for the target aspect ratios and thumb reach.
- Keep the movement joystick clear of Android system navigation/gesture edges.
- The prototype uses transparent UI Images as pointer targets. Do not disable Raycast Target on the joystick, look area, or action button Images.
- Held actions release on pointer-up, pointer-exit, or component disable.

## Test checklist

- [ ] Generate the HUD in the Unity Editor without compiler errors.
- [ ] Confirm the prefab appears under `Assets/Prefabs`.
- [ ] Confirm the scene contains one EventSystem and one HUD instance.
- [ ] Test joystick movement and handle return-to-centre.
- [ ] Test camera drag while simultaneously holding Fire or Aim.
- [ ] Confirm Jump, Reload, Pickup and weapon slots trigger once per tap.
- [ ] Confirm Fire, Aim and Sprint stop when the finger is lifted or slides off.
- [ ] Test landscape devices with different aspect ratios and safe areas.
- [ ] Build and test on a physical Android device.

## Limitations

- No Unity Editor execution or Android device test has been performed by this commit.
- This HUD does not provide final artwork, settings menus, health/ammo indicators, minimap, kill feed, inventory panel or network session UI.
- Weapon slots only issue local slot requests; actual weapon pickup and authoritative inventory replication remain separate tasks.
- Multi-touch behavior must be verified on device.
