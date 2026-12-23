# RECON Mobile Controls

Status: Touch-input scripts and Editor HUD generator committed; Unity Editor generation and Android device testing pending.  
Working branch: `recon-code-completion`

## Runtime scripts

- `MobileJoystick.cs`: virtual movement stick.
- `MobileLookArea.cs`: right-side camera-look drag surface.
- `MobileControlButton.cs`: reusable hold/tap controls.
- `MobileInput.cs`: shared local input state.
- `MobileInputUpdater.cs`: clears one-frame requests after gameplay Update methods run.

## Generate the HUD

Open `RECON_Bootstrap`, wait for scripts to compile, then select **RECON → UI → Create Mobile HUD**. The tool creates `Assets/Prefabs/RECON_MobileHUD.prefab` and places it in the active scene. Save the scene.

See [MOBILE_HUD.md](MOBILE_HUD.md) for the layout and test checklist.

## Button mapping

| HUD control | Action | Behavior |
|---|---|---|
| Fire, Aim, Sprint, Crouch | matching action | Held until release |
| Jump, Reload, Pickup | matching action | One-frame tap request |
| Slots 1 / 2 / 3 | WeaponSlot | One-frame slot request |

Crouch also supports Left Control in desktop prototype testing. While crouched, movement uses the configured crouch speed; sprint is suppressed. The character capsule is shortened while keeping its feet at the same height. Standing is blocked if another collider occupies the standing capsule.

## Input and networking

The controls collect local prototype input only. They do not send network commands or authorize server-side damage, loot collection, or movement. During the Netcode for Entities migration, input must be translated into the project's network input command and validated by the authoritative simulation.

## Validation status

No Unity Editor compilation or physical Android multi-touch test has yet been performed. Test crouch under ceilings, finger release, simultaneous joystick/look/action input, and multiple screen aspect ratios before treating the HUD as production-ready.
