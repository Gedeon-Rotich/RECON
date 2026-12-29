# RECON First-Person / Third-Person Weapon Presentation

The local ECS camera now supports first-person and third-person modes. Press **V** on desktop to toggle, or call `TogglePerspective()`, `SetFirstPerson(true)`, or `SetFirstPerson(false)` from a mobile UI control.

In first person, the camera moves to the player's configured camera height (including crouch drop), hides the local operator renderers and hand-mounted weapon, and displays a camera-mounted clone of the currently equipped weapon. The clone includes the selected weapon's optic, barrel, magazine attachment and grip visuals. Returning to third person restores the operator renderers and hand-mounted weapon and destroys the clone. The camera-mounted clone can also drive its own Animator from replicated weapon state.

## First-person weapon Animator setup\n\nIf a weapon prefab contains an Animator, the registry automatically uses the Animator on the camera-mounted clone. Configure these parameters on that Animator Controller (parameter names are configurable on `RECONCosmeticGhostPresentationRegistry`):\n\n- `Aiming` (bool): ADS transition.\n- `Reloading` (bool): reload state.\n- `Fire` (trigger): confirmed replicated shot event.\n- `Recoil` (trigger): shot recoil presentation.\n- `WeaponSwitch` (trigger): selected weapon category changed.\n- `WeaponType` (int): current selected category.\n- `ShotWeaponType` (int): category that produced the latest replicated shot.\n\nCreate transitions and clips in the weapon prefab's Animator Controller for raise/lower ADS, reload, firing/recoil and category-specific handling. The source only drives parameters; it does not create animation clips or controllers. If no Animator is present, the weapon remains a static visual and no animation calls are made. Initial state is synchronized without firing false switch/shot triggers.\n\n## Inspector tuning

On `RECONCosmeticGhostPresentationRegistry`, tune `First Person Position Sharpness` and `First Person Rotation Sharpness` to control how smoothly the camera-mounted weapon moves between hip-fire and ADS poses. A value of zero applies the target immediately; higher values settle more quickly. A newly created weapon clone receives the `WeaponSwitch` trigger so its Animator can play an equip/raise transition. The weapon Animator must contain a suitable transition and clip for that trigger.

On `RECONEntityThirdPersonCamera`, tune:
- `First Person Hip Weapon Offset`: local camera-space position while not aiming.
- `First Person Aim Weapon Offset`: local camera-space position while aiming.

Weapon pivots should point down local +Z. Calibrate weapon pivot, sight line, optic socket and offsets in Unity for each weapon. The default offsets are generic starting values, not final calibrated values.

## Boundaries and validation

- This reuses the weapon visual mesh; it is not a dedicated first-person arms rig or bespoke first-person animation set.
- ADS FOV still uses the selected optic category. Exact optic-glass/reticle alignment requires per-weapon calibration.
- The first-person clone is presentation-only. Server-authoritative firing, hit detection, muzzle origin, damage and recoil are unchanged.
- Verify V and mobile UI toggle, renderer restoration, weapon swaps, attachment swaps, reload/fire animation, crouch and ADS with two clients. Add a mobile HUD button wired to `TogglePerspective()`; this source exposes the API but does not add a button automatically.
- Source has not been compiled or run in Unity. Prefab alignment and runtime behavior remain to be validated in the Editor.
