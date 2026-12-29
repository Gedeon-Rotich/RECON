# RECON First-Person / Third-Person Weapon Presentation

The local ECS camera now supports first-person and third-person modes. Press **V** to toggle, or call `TogglePerspective()`, `SetFirstPerson(true)`, or `SetFirstPerson(false)` from a mobile UI control.

In first person, the camera moves to the player's configured camera height (including crouch drop), hides the local operator renderers and hand-mounted weapon, and displays a camera-mounted clone of the currently equipped weapon. The clone includes the selected weapon's optic, barrel, magazine attachment and grip visuals. Returning to third person restores the operator renderers and hand-mounted weapon and destroys the clone.

## Inspector tuning

On `RECONEntityThirdPersonCamera`, tune:
- `First Person Hip Weapon Offset`: local camera-space position while not aiming.
- `First Person Aim Weapon Offset`: local camera-space position while aiming.

Weapon pivots should point down local +Z. Calibrate weapon pivot, sight line, optic socket and offsets in Unity for each weapon. The default offsets are generic starting values, not final calibrated values.

## Boundaries and validation

- This reuses the weapon visual mesh; it is not a dedicated first-person arms rig or bespoke first-person animation set.
- ADS FOV still uses the selected optic category. Exact optic-glass/reticle alignment requires per-weapon calibration.
- The first-person clone is presentation-only. Server-authoritative firing, hit detection, muzzle origin, damage and recoil are unchanged.
- Verify V/mobile UI toggle, renderer restoration, weapon swaps, attachment swaps, reload/fire animation, crouch and ADS with two clients.
- Source has not been compiled or run in Unity. Prefab alignment and runtime behavior remain to be validated in the Editor.
