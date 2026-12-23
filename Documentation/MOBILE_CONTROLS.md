# RECON Mobile Controls

Status: Touch-input scripts and Editor HUD generator committed; Unity Editor generation and Android device testing pending.  
Working branch: `recon-code-completion`

## Included runtime scripts

- `MobileJoystick.cs`: left-side virtual movement stick.
- `MobileLookArea.cs`: right-side drag area that accumulates camera-look deltas.
- `MobileControlButton.cs`: reusable hold/tap buttons for combat and weapon actions.
- `MobileInput.cs`: shared input state consumed by the current local prototype.
- `MobileInputUpdater.cs`: clears one-frame input requests after gameplay Update methods run.

These controls collect local prototype input only. They do not send network commands or authorize server-side damage, loot collection, or movement. During the Netcode for Entities migration, the input state must be translated into the project's network input command.

## Generate the HUD automatically

1. Open the repository in the pinned Unity Editor and wait for package import and compilation.
2. Open the generated `RECON_Bootstrap` scene.
3. Select **RECON → UI → Create Mobile HUD**.
4. The tool creates `Assets/Prefabs/RECON_MobileHUD.prefab` and places an instance in the active scene.
5. Save the scene.

The generator creates a Screen Space - Overlay Canvas, Canvas Scaler, Graphic Raycaster and an EventSystem with Standalone Input Module if one is not already present. The Canvas Scaler uses a 1920 × 1080 reference resolution and a 0.5 width/height match.

For detailed generation and test steps, see [MOBILE_HUD.md](MOBILE_HUD.md).

## Generated control mapping

| HUD control | MobileControlAction | Behavior |
|---|---|---|
| Fire | Fire | Held while finger is down |
| Aim | Aim | Held while finger is down |
| Sprint | Sprint | Held while finger is down |
| Jump | Jump | One-frame press |
| Reload | Reload | One-frame press |
| Pickup | Pickup | One-frame press |
| Slot 1 / 2 / 3 | WeaponSlot | One-frame request for slot index 0 / 1 / 2 |

The reusable button script also supports next/previous weapon requests for future UI controls.

## Input lifecycle and caveats

- The joystick clamps movement to a unit circle and has a configurable dead zone.
- The look area accumulates drag deltas each frame; `MobileInputUpdater` clears them in LateUpdate.
- Hold buttons release on pointer-up, pointer-exit, or disable, preventing stuck fire/aim/sprint states.
- One-frame actions are cleared in LateUpdate after normal gameplay Update methods have consumed them.
- During pause, app focus loss, or input-owner disable, `MobileInputUpdater` clears all held and one-frame input.
- The bootstrap generator adds `MobileInputUpdater` to the MatchManager scene object. Keep one active updater in each gameplay scene.
- Configure Active Input Handling to **Both** while existing prototype scripts still use `UnityEngine.Input`.
- Test multi-touch on a real Android device. Editor mouse simulation does not validate simultaneous touch behavior.

## Not yet verified

- The HUD generator has not yet been executed in Unity Editor.
- No Android build or on-device layout/performance test has been performed.
- The generated HUD is a functional prototype layout, not final production artwork.
- Health/ammo indicators, minimap, kill feed, inventory panel, settings, and network session UI remain future work.
