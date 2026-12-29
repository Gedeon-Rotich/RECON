# RECON First-Person / Third-Person Weapon Presentation

The local ECS camera now supports first-person and third-person modes. Press **V** on desktop to toggle, or call `TogglePerspective()`, `SetFirstPerson(true)`, or `SetFirstPerson(false)` from a mobile UI control.

In first person, the camera moves to the player's configured camera height (including crouch drop), hides the local operator renderers and hand-mounted weapon, and displays a camera-mounted clone of the currently equipped weapon. The clone includes the selected weapon's optic, barrel, magazine attachment and grip visuals. Returning to third person restores the operator renderers and hand-mounted weapon and destroys the clone. The camera-mounted clone can also drive its own Animator from replicated weapon state.

## First-person arms and hands rig

Assign a dedicated arms-and-hands prefab to `First Person Arms Prefab` on `RECONCosmeticGhostPresentationRegistry`. The prefab is instantiated as a child of the active camera, independently of the third-person operator model, and is destroyed when returning to third person. Tune `First Person Arms Local Position` and `First Person Arms Local Euler` to align the arms rig. Add a child transform at the weapon's right-hand grip and set `First Person Arms Weapon Socket Path` (default `Rig/RightHand/WeaponSocket`) to its relative hierarchy path. When found, the weapon clone is parented to this socket and uses `First Person Weapon Grip Local Position` and `First Person Weapon Grip Local Euler`; the arms animation therefore carries the weapon with the right hand. If the socket is absent, the camera-mounted hip/ADS offsets remain as a fallback. The arms Animator receives `Aiming` and `Reloading` bools plus `Fire`, `Recoil` and `WeaponSwitch` triggers (parameter names are configurable). Keep the arms rig presentation-only: no gameplay colliders, Ghost components, or gameplay scripts. Author the arm meshes, hand poses, weapon grips and animation clips in the prefab; this source provides runtime mounting and state synchronization, not the art assets.

## Weapon-specific first-person profiles

The `First Person Weapon Profiles` array on the registry supports category-specific presentation. The project weapon category IDs are **1 assault rifle, 2 SMG, 3 shotgun, 4 sniper rifle, 5 pistol**. Add one profile per category and assign optional `Weapon Animator Override` and `Arms Animator Override` assets. Each is an `AnimatorOverrideController` based on the relevant base controller, allowing category-specific fire, recoil, reload, ADS, equip and hand-motion clips while preserving the controller's parameter/state structure. Profiles can also override the weapon socket path, grip position/rotation and hip/ADS camera offsets. Enable `Override Grip Transform` or `Override Camera Offsets` only when those profile-specific vectors have been calibrated; otherwise the shared grip transform and camera offsets remain in use. Missing profile entries or empty Animator overrides fall back to the prefab's base controller. Switching categories restores the base controller when a profile override is absent. Keep the same parameter names/states in each base controller; use the profile overrides to swap the animation clips rather than assuming unrelated controllers are interchangeable.

Recommended handling distinctions: assault rifle = firm two-hand shoulder mount and moderate recoil; SMG = compact close-in grip and faster cycling; shotgun = heavier pump/bolt or shell reload; sniper = slower ADS/bolt-cycle and deliberate reload; pistol = one-hand dominant grip with optional support-hand brace. These are authoring targets for the clips, not generated animations.

## ADS, sprint and reload transition parameters

The first-person weapon and arms Animators can additionally use these configurable parameters:

- `AimBlend` (float, 0–1): smoothed ADS blend value. Use it in a Blend Tree or transition conditions to blend hip-fire and aimed poses. The code also maintains the `Aiming` bool for existing controllers.
- `Sprinting` (bool): presentation sprint state inferred from the smoothed replicated movement speed and the configurable `First Person Sprint Speed Threshold` (default 5.5 m/s).
- `ReloadStart` (trigger): reload begins.
- `ReloadEnd` (trigger): reload ends normally.
- `ReloadInterrupted` (trigger): reload ends on a frame that also contains a confirmed shot or weapon switch. The authoritative reload bool remains server-driven; the trigger only selects a visual transition.
- `SprintToFire` (trigger): a confirmed shot arrives while the movement-speed threshold indicates sprinting.

Use short, authored transitions for sprint-to-fire and weapon equip, and an `AimBlend`-driven blend tree for smooth ADS entry/exit. Configure interruption transitions from reload states to the appropriate fire/equip/idle states with `ReloadInterrupted` as a condition. If an Animator Controller does not define one of these parameters, set its corresponding registry parameter name to blank. Sprint classification is a visual estimate from replicated movement speed, not a gameplay sprint flag. A reload ending without a same-frame shot or weapon switch is treated as a normal completion; exact cancellation reasons would require an explicit replicated event.

## Camera head bob, jump and landing response

`RECONEntityThirdPersonCamera` adds restrained movement-linked camera motion using the locally owned player's predicted movement state:

- First-person and third-person head-bob amplitudes are independently configurable; third-person motion is reduced.
- Bob speed follows horizontal movement and pauses while aiming or airborne.
- Jump vertical velocity contributes a small camera pitch response.
- A grounded-state transition after falling creates a short landing dip that smoothly recovers.
- A subtle movement-linked roll adds body motion without changing the center-screen aim ray.

Tune `First Person Head Bob Amplitude`, `Third Person Head Bob Amplitude`, `Head Bob Frequency`, `Head Bob Sharpness`, `Jump Camera Influence`, `Landing Impact Scale`, `Landing Recovery` and `Camera Motion Roll`. Keep the first-person amplitude modest for comfort, and reduce it further for accessibility if players experience motion discomfort. These are client presentation offsets only; no movement, jump, fall damage, hit detection or server state is modified.

## First-person recoil, sway and movement handling

The registry applies presentation-only weapon handling to the first-person weapon transform:

- Each newly replicated shot adds a configurable pitch kick and randomized yaw impulse; the kick recovers smoothly.
- Lateral and forward movement influence subtle weapon position and rotation sway.
- Sprinting adds a small vertical movement bob.
- ADS reduces sway automatically.
- Each weapon profile can tune `Recoil Multiplier` and `Sway Multiplier` independently (set recoil multiplier to zero for a purely animation-driven recoil setup).

Tune `First Person Recoil Pitch`, `First Person Recoil Yaw`, `First Person Recoil Recovery`, `First Person Sway Position`, `First Person Sway Rotation`, `First Person Movement Bob` and `First Person Bob Frequency` in the registry. These values affect only the local visual clone. The camera's existing replicated recoil presentation remains separate; neither transform offsets nor sway modify the authoritative aim ray, muzzle origin, hit detection or damage. Use restrained values for magnified optics and calibrate per weapon profile. The recoil impulse is driven by a replicated confirmed-shot sequence, not by client-side trigger presses.

## First-person weapon Animator setup

If a weapon prefab contains an Animator, the registry automatically uses the Animator on the camera-mounted clone. Configure these parameters on that Animator Controller (parameter names are configurable on `RECONCosmeticGhostPresentationRegistry`):

- `Aiming` (bool): ADS transition.
- `Reloading` (bool): reload state.
- `Fire` (trigger): confirmed replicated shot event.
- `Recoil` (trigger): shot recoil presentation.
- `WeaponSwitch` (trigger): selected weapon category changed.
- `WeaponType` (int): current selected category (1 assault rifle, 2 SMG, 3 shotgun, 4 sniper rifle, 5 pistol).
- `ShotWeaponType` (int): category that produced the latest replicated shot.

Create transitions and clips in the weapon prefab's Animator Controller for raise/lower ADS, reload, firing/recoil and category-specific handling. The arms and weapon Animators both receive the replicated reload state. Author a coordinated reload clip in the arms Animator to move the support hand to the magazine, and a weapon reload clip to animate the magazine/bolt; use matching clip timing and a grip socket that stays aligned through the reload. The source only drives parameters; it does not create animation clips or controllers or physically detach a magazine. If no Animator is present, the weapon remains a static visual and no animation calls are made. Initial state is synchronized without firing false switch/shot triggers.

## Inspector tuning

On `RECONCosmeticGhostPresentationRegistry`, tune `First Person Position Sharpness` and `First Person Rotation Sharpness` to control how smoothly the camera-mounted weapon moves between hip-fire and ADS poses. A value of zero applies the target immediately; higher values settle more quickly. A newly created weapon clone receives the `WeaponSwitch` trigger so its Animator can play an equip/raise transition. The weapon Animator must contain a suitable transition and clip for that trigger.

On `RECONEntityThirdPersonCamera`, tune:
- `First Person Hip Weapon Offset`: local camera-space position while not aiming.
- `First Person Aim Weapon Offset`: local camera-space position while aiming.

Weapon pivots should point down local +Z. Calibrate weapon pivot, sight line, optic socket and offsets in Unity for each weapon. The default offsets are generic starting values, not final calibrated values.

## Boundaries and validation

- A dedicated first-person arms rig is supported through an Inspector-assigned prefab, but no arms mesh, hand model, rigging or animation clips are bundled in source. Category-specific `AnimatorOverrideController` assets and clips must be authored and assigned in the Inspector.
- ADS FOV still uses the selected optic category. Exact optic-glass/reticle alignment requires per-weapon calibration.
- The first-person clone is presentation-only. Server-authoritative firing, hit detection, muzzle origin, damage and recoil are unchanged.
- Verify V and mobile UI toggle, renderer restoration, weapon swaps, attachment swaps, reload/fire animation, crouch and ADS with two clients. Add a mobile HUD button wired to `TogglePerspective()`; this source exposes the API but does not add a button automatically.
- Source has not been compiled or run in Unity. Prefab alignment and runtime behavior remain to be validated in the Editor.


## Tactical weapon handling and inspection

The registry exposes `TriggerWeaponInspection(Entity player)`, and the local camera exposes `InspectWeapon()`. A mobile HUD action may call the camera method if an inspection control is desired; no extra HUD button is created automatically, so the default control layout stays uncluttered. The request is accepted only while the first-person weapon clone exists and the player is not aiming, reloading or sprinting. A configurable cooldown (default 4 seconds) prevents repeated inspection spam. Accepted requests send the configurable `WeaponInspect` trigger to both first-person weapon and arms Animators. Create a short inspection state/clip in the Animator Controllers; this source supplies the event, not the animation art. Inspection is cosmetic and never changes ammo, weapon ownership, firing, aim or server state.

Sprint handling uses the existing `Sprinting` bool to blend into an authored lowered/carry pose. When the speed-derived sprint state ends, the optional `SprintEnd` trigger is sent to both first-person Animators so a controller can animate the weapon returning to its ready/raised pose. The existing `SprintToFire` trigger remains available when a replicated confirmed shot arrives during sprint. Weapon category changes continue to send `WeaponSwitch`; use a short equip/raise transition in each category's controller. The sprint state remains a presentation estimate from replicated movement speed, not a gameplay sprint flag.

Add these optional Animator parameters to both the weapon and arms controllers (or blank the registry field to disable a parameter):

- `WeaponInspect` (trigger): coordinated weapon-and-hands inspection.
- `SprintEnd` (trigger): transition from sprint-lowered pose to ready/raised pose.

Recommended Animator flow: locomotion/sprint state driven by `Sprinting`; sprint exit can use `SprintEnd`; inspection is an Any State transition guarded against ADS/reload/sprint and returns to the prior ready pose; weapon swaps use `WeaponSwitch` to enter the new weapon's equip/raise clip. Keep inspection clips short and avoid allowing them to override reload, ADS or confirmed-fire transitions. Since inspection is a local presentation request, connect it only to the locally owned camera/HUD.


## Confirmed-shot muzzle flash and casing presentation

The presentation registry now reacts to the replicated `ShotSequence` change, which represents a confirmed shot event, rather than playing effects from a raw fire-button press. Assign the optional `Muzzle Flash Prefab` and `Shell Casing Prefab` fields on the registry.

Add two child transforms to each weapon prefab (and ensure they are also present in the first-person clone):

- `MuzzleSocket`: positioned at the end of the barrel; its forward axis should point along the barrel.
- `ShellEjectSocket`: positioned at the ejection port; its right axis should point toward the casing's ejection direction.

For third-person weapon visuals, the muzzle flash is spawned at `MuzzleSocket` on the replicated weapon model. For the local first-person weapon, the flash and casing are spawned on the camera-mounted weapon clone. Shell casings are deliberately limited to the local first-person view to avoid unnecessary physics objects for every remote shooter. The casing prefab should include a Rigidbody; the registry applies configurable ejection, upward and spin impulses, then removes it after the configured lifetime. The muzzle prefab should contain ParticleSystem components; the registry starts them and removes the effect after its configured lifetime.

All effects are cosmetic client presentation. No muzzle position is sent to the server, and no client effect controls hit detection, damage, ammo, fire rate or authoritative shot validation. If either socket or prefab is missing, that effect is skipped safely. Tune the socket transforms and prefab particle/rigidbody settings per weapon category in Unity.


## Weapon audio, reload timing and indoor acoustics

RECONClientWeaponAudioSystem observes replicated shot-sequence and reload-state changes on player Ghosts. It plays firing audio only when a new confirmed shot sequence arrives, plays the reload-start cue on the replicated transition into reloading, and optionally plays a reload-complete cue when the replicated state returns to ready. This avoids firing sounds from unconfirmed local button presses. Configure the optional Weapon Reload Complete Clips array (indices 1–5: assault rifle, SMG, shotgun, sniper rifle, pistol); empty entries remain silent. Existing Weapon Reload Clips remain the reload-start sounds.

RECONWorldAudioEmitter supports optional indoor variants for firing and reload-start/completion sounds. The emitter samples three upward roof probes around the shooter's position and selects an indoor clip when at least two probes hit environment geometry. This reduces false indoor classification near roof edges, but remains a lightweight heuristic rather than full room/portal acoustics. Set Environment Audio Mask to environment geometry layers and exclude player layers, triggers and other moving gameplay objects.

The pooled 3D sources use the configurable Distance Volume Curve and maximum distance to fade weapon sounds with range. Occlusion samples three lines from the sound origin toward the listener camera (center and small left/right offsets). One blocked path applies partial volume reduction and a higher low-pass cutoff; two or more blocked paths apply stronger attenuation and the configured Occluded Low Pass Cutoff. Tune Partially Occluded Volume, Heavily Occluded Volume, Partially Occluded Low Pass Cutoff and Listener Occlusion Sample Offset alongside Enable Audio Occlusion. This multi-sample approximation is not physical sound diffraction or full room acoustics. It is client-only audio presentation and does not affect combat, stealth detection, replication or server decisions.

### Far-field weapon and explosion reports

The emitter can use separate far-field report clips for each weapon category (array index 1–5) and an optional indoor far-field weapon array. When a replicated shooter is at or beyond Weapon Fire Far Field Start, the client selects the distant report and uses the separate far-field maximum range and volume scale. If a far-field weapon clip is missing, the normal/indoor weapon clip is used as a fallback; authoring a dedicated distant recording is recommended because simply extending a close microphone recording can sound unnatural.

Grenade explosion presentation uses the same distance-tier approach. At or beyond Explosion Far Field Start, the optional Explosion Distant Clip is selected (or the normal explosion clip is used as fallback) with its own maximum range and volume scale. VFX still spawn at the replicated detonation position; no extra far-distance VFX are created. Far-field audio is only possible for shooter/grenade Ghost events that the client actually receives through Netcode relevancy, so this does not create a global event broadcast or guarantee hearing shots from entities outside replication scope. The tier selection and source playback are local presentation only.

## Directional 3D positioning and moving aircraft audio

World-event pool voices are configured as fully 3D sources with zero stereo spread, allowing Unity's AudioListener/spatializer to place gunfire, impacts and explosions around the listener instead of widening them into an artificial stereo wash. Keep one active AudioListener on the local camera and use headphones or stereo speakers when evaluating direction. Actual spatial quality depends on the project's Unity audio settings, platform output and authored clip mix.

The supply-aircraft flyover voice now follows the replicated aircraft Ghost position on each client presentation update while its one-shot clip is playing. The initial event starts the voice; subsequent Ghost transform updates move the source so the flyover pans across the sound field instead of remaining at the aircraft's spawn point. Doppler remains disabled to avoid unstable pitch changes from network-interpolated motion. The audio voice is still a one-shot with its authored clip length; it is not a continuously looping engine bed. If the Ghost leaves relevancy, the source remains at its last observed position until that one-shot ends.

This is local audio presentation only. It does not change aircraft movement, replication, supply-drop timing or gameplay. Validate direction and moving-source continuity with a moving aircraft Ghost and multiple clients; Unity runtime and device testing have not yet been performed.

Tune the two start distances, maximum ranges and volume scales against authored clips. The source pool remains bounded and reuses voices; in heavy firefights some sounds may be replaced when all pooled sources are busy. Assign properly licensed near/far clips and validate event relevancy, distance falloff, voice contention and 100-player load in Unity. This source change has not been compiled or run in Unity.

Assign real licensed audio clips in the Inspector. No commercial weapon recordings or sound assets are bundled by this source change. Test indoor/outdoor transitions, occlusion, overlapping gunfire and reload completion with multiple clients; the system has not yet been compiled or run in Unity.


## Movement and surface audio

`RECONClientMovementAudioSystem` listens to replicated player transform and movement-state changes on each client. It generates spatial footstep cues from actual observed horizontal displacement, with separate walk, sprint and crouch cadence; jump and landing cues follow grounded-state transitions. This makes movement audible to nearby opponents as well as teammates, so footsteps can reveal player positions.

`RECONWorldAudioEmitter` exposes walk, sprint, crouch, jump and landing clips. Optional surface overrides are selected by the Unity layer of the ground collider hit beneath the player; array index equals the layer number (0–31). Set the Environment Audio Mask to include walkable ground. Tune the movement audio maximum distance and the footstep distance thresholds in the client system to suit the map scale. Missing clips simply produce silence.

The current movement state does not expose a reliable water/swimming mode or a replicated surface-material identifier, so swimming audio and physically authored material metadata are not claimed here. The layer-based surface override is a practical first pass. Assign properly licensed clips and validate cadence, layer masks, prediction/reconciliation, and 100-player audio load in Unity; this source milestone has not been compiled or runtime-tested.


## World interaction audio

Assign optional Door Open, Door Close and Loot Pickup clips on the scene's RECONWorldAudioEmitter. `RECONClientWorldInteractionAudioSystem` watches replicated destructible door state and plays one spatial open/close cue when the DoorOpen state changes. It also remembers the last observed position of each replicated loot Ghost and plays a pickup cue when that Ghost disappears; loot collection remains server-authoritative in RECONServerLootPickupSystem. Newly observed entities establish a baseline, so joining clients do not replay historical door or pickup sounds.

Supply crate opening, contest and reveal sounds are already driven by replicated crate presentation state in RECONClientSupplyDropPresentationSystem; glass/window break audio is handled by the existing destructible presentation hooks. Stair footsteps use the same ground-layer surface overrides as other footsteps when stair colliders are assigned suitable layers. This milestone adds no extra interaction buttons and does not alter server interaction rules. Configure clips and test with multiple clients; Unity compile/runtime validation has not been performed.


## Environmental ambience and weather audio

Add one RECONAmbientAudioController to the client scene. Assign looping wind, rain and birds clips plus a thunder one-shot, then choose Clear, Windy, Rain or Storm. The controller cross-fades loop volumes and schedules irregular thunder in Storm mode. Call SetWeather(...) from a client-side weather presentation system if weather changes during a match; do not let audio determine gameplay weather.

For localized ambience, add RECONAmbientAudioZone and an AudioSource to a scene object, assign a looping clip, and tune Audible Radius and Zone Volume. Examples include forest birds, insects, industrial machinery, generators or distant wildlife. Zones use the main camera as listener and fade with distance. Assign authored audio assets; no clips are bundled. These components are presentation-only and do not change visibility, damage, weather simulation or server state.

## Vehicle engine and tyre audio

`RECONVehicleAudioController` is a lightweight, client-side audio component for a vehicle visual prefab. Add it to the vehicle root, assign an engine loop and optional tyre-scrub loop, and tune Maximum Speed and the 3D audio distances. If the root has a Rigidbody, the component reads its velocity; otherwise it estimates velocity from transform movement. Engine pitch responds to smoothed speed and acceleration, while engine volume rises from an idle bed as speed increases. Tyre-scrub volume responds to lateral movement and is suppressed at low speeds.

The component creates two child AudioSources only when the corresponding clips are assigned, keeps them spatial 3D with zero stereo spread and Doppler disabled, and fades the tyre loop rather than repeatedly starting and stopping it. It is presentation-only: it does not add vehicle physics, input, damage, networking or a vehicle Ghost. No vehicle or transport Ghost/presentation system currently exists in the repository, so this is a reusable prefab component and is not yet automatically attached to an in-match vehicle. When a vehicle Ghost is introduced, attach it to that Ghost's client visual prefab and ensure only one controller exists per rendered vehicle.

Assign licensed loop recordings in the Inspector. Use a clean idle-to-rev engine loop with no long silence at the loop boundary; tyre scrub is optional. Test Rigidbody and transform-driven modes, stationary idle, acceleration, braking, turning, distance falloff and multiple nearby vehicles in Unity. The source has not been compiled or runtime-tested in Unity.


### Gear, reverse, braking and road-surface variations

The vehicle audio controller also supports an optional gear-shift one-shot, reverse-engine loop, braking cue and rolling-surface loops. Automatic gear selection uses normalized speed thresholds configured in ascending order; a shift cue plays when the estimated gear changes. Reverse audio is enabled when the vehicle is moving above the configured minimum speed with velocity directed backward relative to its forward axis. The braking cue is triggered by sufficiently strong deceleration and has a cooldown to prevent rapid repeats.

For road sound, assign optional rolling loops in `Rolling Surface Loops`; each array index corresponds to the Unity layer of the ground collider under the vehicle. Set `Road Surface Mask` to road/ground layers and exclude vehicle, player and trigger layers. A surface loop is switched only when the sampled layer/clip changes and its volume scales with speed. This is a single downward sample from the vehicle root, so it is a basic surface approximation rather than per-wheel contact audio. Gear thresholds, braking sensitivity and audio clips must be tuned to each vehicle type. The controller still requires a vehicle visual prefab and is not connected to a networked vehicle entity because no vehicle Ghost system is present yet.


### Horn, collision and suspension audio

The vehicle controller exposes `SetHornHeld(bool held)` for a mobile HUD or vehicle input bridge. Wire pointer-down/press to `SetHornHeld(true)` and pointer-up/release/cancel to `SetHornHeld(false)`; assign a looping horn clip. The method starts and stops the horn source without adding another gameplay input system or creating a new HUD button automatically.

Collision audio is driven by `OnCollisionEnter` on the vehicle visual root. Assign a collision impact clip and tune the minimum/maximum relative impact speed and cooldown. The impact is positioned at the first collision contact and its volume scales with impact speed. Contacts whose surface normal has a sufficiently strong vertical component can also trigger the optional suspension-bump cue. This is a simple impact approximation, not a physical suspension simulation; it requires a non-kinematic Rigidbody and collision callbacks on the object carrying this component. Ensure the vehicle's collision layers and Rigidbody collision detection are configured in Unity.

These additions remain client-side audio only. They do not apply damage, change vehicle handling, create horn gameplay effects, or replicate horn events to other players. For multiplayer horn audibility, the vehicle's network presentation layer must explicitly replicate a horn event and invoke this controller on relevant clients. Collision and suspension cues likewise need local collision contacts on each client. Assign licensed clips and validate collision callbacks, horn press/release/cancel behaviour and audio pooling in Unity; no Unity runtime test has been performed.


### Vehicle damage, puncture and destruction audio

Assign optional Engine Failure Loop, Tyre Puncture Loop and Vehicle Destroyed clips on `RECONVehicleAudioController`. The controller exposes presentation hooks for a future authoritative vehicle-state bridge:

- `SetDamageState(float normalizedDamage)`: pass server-replicated damage from 0 (undamaged) to 1 (fully damaged). At or above Severe Damage Threshold, the optional failure loop fades in while the normal engine loop is attenuated. The failure loop pitch follows estimated speed.
- `SetTyrePunctured(bool punctured)`: start or stop the optional puncture/flat-tyre rolling loop. Its volume scales with vehicle speed.
- `PlayVehicleDestroyed()`: play the destruction one-shot once, stop engine/reverse/horn/failure/puncture loops, and prevent later damage/puncture updates from restarting them.

These are audio presentation APIs only. They do not calculate damage, puncture tyres, disable vehicle physics, despawn a vehicle, or replicate state. Call them from the client vehicle presentation layer after it receives the server-authoritative damage/destruction state; do not invoke them from an untrusted local collision guess. The failure and puncture sounds are optional and remain silent when clips are unassigned. Tune Severe Damage Threshold, Engine Failure Volume and Puncture Volume per vehicle class.

The destruction one-shot is played locally at the vehicle audio component's position. For multiplayer, clients need to receive the authoritative destroyed state and invoke the method on their local vehicle presentation. Assign licensed clips and validate damage transitions, puncture toggles, destruction idempotency and overlapping sound behavior in Unity. This source has not been compiled or runtime-tested in Unity.


### Multiplayer vehicle audio state bridge contract

The vehicle audio controller now exposes `ApplyReplicatedAudioState(damage, punctured, destroyed, hornSequence, hornDurationSeconds)` for a future client-side vehicle Ghost/presentation adapter. Feed it values only after they have been accepted from the server-authoritative vehicle state:

- `damage`: normalized 0–1 health loss; reapplying the same value is safe.
- `punctured`: current replicated puncture state; reapplying the same value is safe.
- `destroyed`: terminal replicated state; triggers destruction audio once and stops active vehicle loops.
- `hornSequence`: monotonically changing event counter incremented by the server for each accepted horn event. The first received snapshot establishes a silent baseline; later changes play one local horn event, so ordinary repeated snapshots do not retrigger it.
- `hornDurationSeconds`: server-approved audible duration, clamped locally to 0.1–3 seconds.

Call the snapshot method from the client vehicle presentation update after interpolated/replicated state is available. Do not increment horn sequence on the client, and do not trust a raw local button press as a network-wide horn event. The vehicle Ghost/component serializer, server horn validation/rate limiting, vehicle spawning, and remote-client adapter are not present yet; therefore this commit defines and implements the presentation-side contract, not actual multiplayer replication. A later vehicle networking milestone must add those authoritative data fields and call this API for each relevant client. Keep owner-only local horn prediction separate if desired, then reconcile it against the server event sequence.

Validate initial snapshot silence, repeated snapshot idempotency, sequence changes, duration clamping, destruction during horn playback, and multiple clients once the vehicle Ghost pipeline exists. Unity compile/runtime and network tests have not been performed.
