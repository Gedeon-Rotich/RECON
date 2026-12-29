# RECON Remote Avatar Animation Setup

The client presentation registry drives remote cosmetic Ghost visuals from replicated player state. It does not author combat outcomes or accept client-side fire notifications.

## Animator parameters

Add these parameters to the remote operator Animator Controller (names are configurable on `RECONCosmeticGhostPresentationRegistry`):

| Parameter | Type | Purpose |
|---|---|---|
| `Speed` | Float | Smoothed planar speed in metres per second |
| `MoveX` | Float | Smoothed local strafe blend, approximately -1 to +1 |
| `MoveY` | Float | Smoothed local forward/back blend, approximately -1 to +1 |
| `VerticalSpeed` | Float | Replicated vertical velocity |
| `Grounded` | Bool | Ground contact |
| `Crouched` | Bool | Tactical crouch stance |
| `InCover` | Bool | Cover stance |
| `CoverTransition` | Trigger | Replicated cover-corner transition sequence changed |
| `Aiming` | Bool | Server-replicated aim state |
| `Reloading` | Bool | Server-replicated reload state |
| `Fire` | Trigger | Server-replicated shot sequence changed |
| `WeaponType` | Int | Selected weapon category |
| `Parachute` | Bool | Parachute presentation state |

Blank parameter names disable their corresponding driver. If an Animator Controller uses different names, change the registry fields to match it.

## Suggested controller layout

- Use a 2D Freeform Directional or 2D Simple Directional blend tree driven by `MoveX` and `MoveY` for idle, forward, backward, and strafing clips.
- Use `Speed` to select walk/run intensity or drive a separate locomotion blend.
- Layer upper-body aiming and weapon handling over locomotion using `Aiming` and `WeaponType`.
- Use `Reloading` as a reload state or upper-body override. Exit it when the bool becomes false.
- Use the `Fire` trigger for a short firing/recoil pose. Keep muzzle flashes, audio and hit effects in their own presentation systems.
- Keep crouch, cover, cover-corner, airborne and parachute states compatible with the locomotion layer; use Avatar Masks for upper-body weapon layers where appropriate.

## Runtime notes

Remote locomotion is estimated from successive interpolated Ghost positions, transformed into the avatar's local facing space and smoothed with a short damping window. It is a presentation estimate, not authoritative movement or anti-cheat data. The firing trigger is driven by the replicated server shot sequence, so a client cannot make other players see a confirmed shot merely by locally pressing fire.

Imported operator prefabs need a valid Animator and a controller containing the configured parameters. Weapon prefabs still need valid hand sockets and suitable rigging. Configure and test the actual clips, transitions, Avatar Masks, and socket paths in Unity.

This source change has not been compiled or run in Unity. Validate the Animator parameter names and transitions in the Editor, then test remote movement, aim, reload, weapon changes, and firing with at least two connected clients.


## Weapon switching and shot-specific presentation

Additional parameters added by the weapon-handling milestone:

| Parameter | Type | Purpose |
|---|---|---|
| `WeaponSwitch` | Trigger | Selected weapon type changed after the avatar's initial presentation |
| `ShotWeaponType` | Int | Weapon category that produced the latest confirmed shot |
| `Recoil` | Trigger | Shot-confirmed recoil/upper-body kick cue |

The registry initializes the selected weapon type without firing a switch trigger on first appearance. Later weapon-type changes fire `WeaponSwitch`. A changed server shot sequence fires both `Fire` and `Recoil`, and updates `ShotWeaponType` before triggering them. Use `ShotWeaponType` to select rifle, SMG, shotgun, sniper, or pistol recoil poses. `WeaponType` continues to describe the currently selected weapon.

Suggested setup:
- Use a short upper-body additive recoil state driven by `Recoil`, with weapon-category sub-states selected by `ShotWeaponType`.
- Use `WeaponSwitch` to enter a brief lower/raise or holster/draw transition; avoid disabling locomotion while it plays.
- Keep `Reloading` as the authoritative reload state. The model attachment swaps to the selected weapon visual; imported weapon prefabs must be correctly aligned to the configured hand socket.
- Trigger names are configurable in the registry. If unused, leave their serialized parameter names blank.

The shot cue represents a changed replicated shot sequence, not an impact confirmation. It can represent a shot even when that shot misses. The system does not yet provide per-weapon animation clip assets or a complete procedural hand IK rig.
