# RECON ECS Player Ghost Foundation

Status: ECS player authoring, server-side spawn, configurable dedicated-server port bootstrap, and fail-closed admission rejection source foundations are committed. Unity import, code generation, compilation, Ghost baking, UDP binding, and multiplayer runtime tests are still pending.

## Files

- `Assets/RECON/Entities/RECONPlayerComponents.cs`: player tag, replicated health/armor data, and authoring Baker.
- `Assets/RECON/Entities/RECONPlayerSpawnerAuthoring.cs`: bakes the player Ghost prefab reference into a spawner singleton.
- `Assets/RECON/Entities/RECONPlayerSpawnSystems.cs`: client sends a Go-In-Game RPC; server checks its trusted admission buffer, creates one owned player Ghost for an admitted connection, and disconnects a rejected connection.
- `Assets/RECON/Entities/RECONDedicatedServerBootstrap.cs`: configures the dedicated server's internal UDP listen port before Netcode creates its worlds.

## How the first spawn works

1. Netcode creates client/server worlds through the custom dedicated-server bootstrap in server builds (or the default Editor bootstrap in non-server play modes).
2. Once a client connection has a `NetworkId`, the client sends `RECONGoInGameRequest`.
3. The server checks that the source connection exists, has a `NetworkId`, and is not already in-game.
4. When roster enforcement is enabled, the server requires a matching `RECONMatchAdmissionEntry` with `IsAdmitted=true` and a positive `SquadId`.
5. On success, the server marks its connection in-game, instantiates the configured player Ghost, assigns `GhostOwner.NetworkId` and the trusted squad ID, and links the Ghost to connection cleanup.
6. On rejection, the server adds `NetworkStreamRequestDisconnect`; it does not mark the server connection in-game or spawn a Ghost.
7. Duplicate or stale requests are discarded. A client never directly instantiates its own authoritative player Ghost.

The staging grid is temporary. Replace it with server-validated spawn points and squad-aware spawn selection before real matches.

## Unity Editor setup

1. Open the project with Unity Editor 6000.7.0f1 and allow Package Manager and script compilation to finish.
2. Create a new Entities SubScene for shared multiplayer data, for example `Assets/Scenes/RECON_NetworkShared.unity`.
3. Create a simple capsule GameObject, name it `RECON_Player_Ghost`, and make it a prefab under `Assets/Prefabs/`.
4. Add `RECONPlayerAuthoring` to the prefab root.
5. Add **Ghost Authoring Component** to the same root. Configure it as an owned player Ghost:
   - Enable **Has Owner**.
   - Set the default Ghost Mode to **Owner Predicted**.
   - Keep transform replication enabled.
6. Add an instance of `RECONPlayerSpawnerAuthoring` to the shared SubScene.
7. Assign the `RECON_Player_Ghost` prefab to its **Player Ghost Prefab** field.
8. Make sure the shared SubScene is included in the gameplay scene and is loaded for both client and server worlds.
9. Bake the SubScene and inspect the Ghost prefab in the Netcode Ghost collection/Inspector for the player tag, vitals and ownership data.

Do not add the old MonoBehaviour `PlayerMotor` or `PlayerHealth` components to this ECS Ghost and assume they become networked. They remain part of the local prototype until their behavior is deliberately migrated to ECS.

## Security and gameplay boundaries

- The client RPC is only a request to enter the simulation. The server controls the actual player entity creation.
- The server can enforce a server-owned admission roster, but the trusted allocation adapter that authenticates account identity and populates that roster is not implemented yet. The current buffer check alone is not production authentication.
- `NetworkId` is a temporary connection identifier, not a persistent player account ID. Never use it for saved progression or identity.
- Health and armor are replicated fields, but no damage system has been migrated yet. Only server systems should modify them.
- The current spawn location is a deterministic test grid, not a production spawn algorithm.
- This foundation is not yet connected to the existing lobby's Edgegap/Matchmaker assignment flow.
- The client-side system currently sends its first in-game request after a connection has a `NetworkId`. The server independently admits or disconnects it. The trusted allocation-ticket validation and match-readiness gate still need backend integration.

## Validation checklist

- [ ] Unity 6000.7.0f1 resolves Netcode for Entities 7.1.0.
- [ ] All three scripts compile with the 7.x `Unity.Netcode` namespace.
- [ ] Ghost authoring and source-generated serialization complete without errors.
- [ ] The shared SubScene bakes one `RECONPlayerSpawner` singleton.
- [ ] A single client connection receives exactly one player Ghost.
- [ ] A second client receives a separate Ghost with a different owner NetworkId.
- [ ] Both clients see both server-spawned player Ghosts.
- [ ] Disconnecting a client removes its player Ghost through the connection's linked entity group.
- [ ] A repeated Go-In-Game RPC does not spawn a duplicate player.
- [ ] A connection absent from the required admission roster is disconnected and receives no Ghost.
- [ ] Dedicated-server bootstrap reads RECON_UDP_PORT (or -reconPort) and binds the internal UDP port on all interfaces.
- [ ] A connection absent from the required admission roster receives a transport disconnect and no Ghost.
- [ ] Dedicated-server bootstrap reads RECON_UDP_PORT (or -reconPort) and binds the internal UDP port on all interfaces.
- [ ] Dedicated Server build works without client-only presentation components.

## References

- Unity Netcode for Entities client/server worlds: https://docs.unity.cn/Packages/com.unity.netcode@latest/manual/client-server-worlds.html
- Unity Multiplayer Services with Netcode for Entities (Ghost authoring, spawner and Go-In-Game RPC flow): https://docs.unity.com/en-us/mps-sdk/build-with-netcode-for-entities
- Unity Netcode 7.0 namespace and API migration notes: https://discussions.unity.com/t/unity-netcode-announcements/1736319


## Server-authoritative ECS hitscan weapons

Source: `Assets/RECON/Entities/RECONServerWeaponSystem.cs`.

The server weapon system runs in the server simulation after the predicted fixed-step group. It reads the player's Netcode input command, uses the server's player transform for yaw, clamps the supplied pitch, and queries the Entities Physics collision world with a ray. Unity Physics exposes this through `PhysicsWorldSingleton.CollisionWorld.CastRay`.

Server-owned rules in this first pass:
- Automatic fire cadence is limited by the baked fire-rate setting and a server timer.
- Magazine and reserve ammo are changed only by the server.
- Reload completion is timed by the server; empty magazines start an automatic reload.
- The ray ignores the shooter's own player collider, but still respects the nearest other collision, so level geometry blocks shots.
- Damage is applied armor-first, then health. A player reaching zero health is marked eliminated. Kills and damage dealt are recorded in replicated combat stats.
- The client does not submit a target entity or damage value.

This is an initial hitscan foundation, not a production anti-cheat or lag-compensation implementation. Aim pitch is client supplied and clamped; the server should later validate pitch change rates and view limits. The ray starts at a fixed eye-height offset and currently uses the current server collision world, not historical lag compensation. The ECS implementation now supports three weapon slots, server-validated weapon switching, weapon dropping/replacement, and four replicated attachment categories per weapon. Visual ADS feedback, crosshair bloom and optic-specific camera zoom are now implemented. Hit markers, kill-feed event publication, armor tuning and persistent progression remain follow-up work.

**Editor setup:** ensure the player Ghost root has its baked Physics Shape / PhysicsCollider and RECON authoring components, and ensure the shared Entities SubScene includes the static level Physics Shape colliders. The system requires a `PhysicsWorldSingleton` and a server world with `NetworkStreamInGame`.

**Validation status:** source committed only. Unity compilation, Ghost serialization/baking, dedicated-server execution, client fire-input delivery, raycast filtering, and multiplayer damage tests have not yet been run. Verify the physics query ordering against the exact editor-managed Unity Physics package version supplied by Unity 6000.7.0f1.


## Replicated elimination presentation bridge

The server weapon system now records these Ghost fields on the eliminated player:
- `DamageReceived`: cumulative damage received.
- `LastKillerNetworkId`: the server-authenticated connection ID of the player who delivered the final hit; zero means unattributed/environmental.
- `EliminationSequence`: incremented once when the player is eliminated.

The client presentation system observes replicated sequence changes and emits a local presentation event. The kill feed uses generic `YOU` / `PLAYER` labels until a persistent display-name/profile mapping is integrated. The elimination overlay opens only when the local player's Ghost is eliminated and shows the replicated damage total. This does not expose identity on ordinary damage events.

Spectator cycling remains available only for the legacy local prototype; networked spectator target authorization and camera switching are not included in this bridge.

Validation remains pending: Ghost serialization/baking, client event delivery, reconnect/late-join behavior, UI scene wiring, and two-client tests must be checked in Unity.


## Server-authoritative spread, recoil and ADS

The ECS hitscan server now derives a deterministic spread sample for each accepted shot from the shooter's connection ID and server-maintained shot sequence. Clients send only their normal aim pitch and held ADS input; they do not send a target, spread offset, recoil amount or final ray direction. The server applies a weapon-specific cone, reduces cone size while ADS is held, accumulates vertical and horizontal recoil, and recovers recoil over server time. A grip attachment also reduces recoil in addition to its reload-speed modifier.

The local third-person camera already transitions to the configured aim distance, shoulder offset and aim FOV while the mobile AIM control or desktop right mouse button is held. The server independently uses the replicated input command to apply the tighter ADS spread profile. The ECS HUD shows ADS while the server-replicated weapon state confirms aiming.

Initial tuning is deliberately provisional: rifle spread 1.25 degrees, SMG 2 degrees, shotgun 4.5 degrees, sniper 0.15 degrees and pistol 1.7 degrees before ADS multipliers. Recoil and recovery are configured per weapon class in the server profile. These values need playtesting and balance passes.

Limitations: recoil currently changes the server's authoritative hitscan direction but does not yet animate a local weapon model or camera kick; there is no visual crosshair bloom, scope reticle, true first-person scope, lag compensation, or server-side pitch-rate validation. The current ADS camera FOV is a shared baseline rather than optic-specific magnification.


## Visual recoil, crosshair bloom and optic zoom

- The server-replicated weapon state now includes recoil pitch and yaw for presentation on the owning client.
- The local third-person camera smoothly follows the replicated recoil offsets. The camera's unmodified input pitch remains the value sent in the input command; the server remains responsible for actual shot direction.
- The gameplay HUD builds a four-segment crosshair. Its gap expands with replicated recoil and contracts while ADS is active.
- Optic attachment ID 1 selects the red-dot ADS FOV; ID 2 selects a tighter magnified ADS FOV. No optic retains the baseline ADS FOV.
- These are presentation effects only. They do not grant the client authority over hits, spread or damage.

The optic FOV values and crosshair bloom are initial tuning. A true scoped overlay/reticle, weapon model animation, per-optic zeroing, and mobile playtesting remain outstanding.


## Authoritative weapon hit confirmation and combat feedback

`RECONCombatStats` now carries server-authored Ghost event counters for successful damage hits and eliminations, plus the most recent applied damage amount. The weapon system increments the hit sequence only when a living player actually receives damage; blocked shots, world hits, and shots against an already eliminated player do not generate a hit confirmation. A confirmed elimination increments a separate sequence.

The owning client's HUD snapshot forwards these values to `RECONGameplayHUD`. The HUD displays a short `HIT +damage` confirmation, replaces it with `ELIMINATION` when the same shot confirms a kill, and optionally plays Inspector-assigned 2D AudioClips. Assign `Hit Confirm Clip` and `Elimination Confirm Clip` on the HUD component to enable audio; both are optional and no audio assets are bundled. Event counters are initialized from the first snapshot so joining or reconnecting does not replay an old confirmation.

The event payload deliberately contains no victim network ID or display name for ordinary damage. Headshot feedback is not enabled: the current player collision representation does not identify head/body hit regions, so labeling a hit as a headshot would be fabricated. Add server-validated hitbox/body-region metadata before enabling headshot indicators.

Validation: source-level changes only. Ghost serialization, reliable event observation under packet loss/low update rates, UI layout, audio import, and Android audio playback still require Unity Editor and multiplayer testing.


## Server-authoritative headshot hitboxes

Headshots use a dedicated child collider entity rather than inferring a headshot from a capsule impact height.

- Add `RECONPlayerHitboxAuthoring` to a child GameObject under the player Ghost root.
- Add a separate `Physics Shape Authoring` collider to that child and shape it to cover only the head. Keep it compact and avoid extending it through walls or the torso.
- Set the serialized head damage multiplier (default 2.0; clamped 1.0–4.0).
- The Baker maps the child collider entity back to the owning player Ghost entity. The server resolves the hitbox to that owner before applying damage.
- If the root capsule and head collider both register at effectively the same impact depth, the server may prefer the head collider for that same player. A nearer world collider still blocks the shot.
- The server applies the multiplier before armor absorption, then publishes a replicated headshot confirmation sequence and the actual damage applied. No client-provided hit region or damage value is trusted.

Important baking check: the child collider must appear as its own raycast hit entity carrying `RECONPlayerHitbox`. If Unity Physics folds the child shape into a parent compound collider in the selected prefab hierarchy, this metadata will not be present on the raycast entity and headshots will safely fall back to ordinary body damage. Verify this in the baked Entities hierarchy and Physics Debugger before enabling the feature in production.

The HUD displays `HEADSHOT +damage` on the owning client. Headshot audio reuses the optional hit-confirm clip; a dedicated headshot sound can be added after audio tuning.

Validation remains pending: child collider baking, hit ordering, armor/headshot damage math, wall occlusion, Ghost replication, and multi-client tests must be run in Unity.


## Incoming damage direction indicator

When a living player receives server-authoritative weapon damage, the server computes the horizontal direction from the victim toward the shooter and transforms it into the victim Ghost's local facing space. The victim's replicated vitals carry a direction sequence and local X/Z direction; no attacker network ID or display name is included.

The local HUD converts the direction into one of eight arrows and briefly displays `INCOMING ↗` (example). This is a directional warning only, not a target marker: it does not reveal exact distance, elevation, identity, or position. The direction is horizontal and relative to the player Ghost root rotation, not the camera's independent orbit yaw.

The indicator updates on subsequent damage events and clears after its configured duration. The initial snapshot establishes the event baseline so old hits are not replayed on join. Directional hit replication, root rotation alignment, and HUD placement require multiplayer/Android validation.


## Replicated damage feedback fields

`RECONPlayerVitals` includes server-written Ghost fields for a damage-feedback sequence, the latest armor and health damage amounts, a source category (`1` weapon, `2` safe zone/environment), and an armor-break sequence. The client HUD snapshot forwards these fields without granting client write authority. Sequences advance only when positive damage is applied. Armor break advances only on a transition from positive armor to zero. Low-health warning is derived locally from replicated health at 25% of maximum and is not a separate server event.


## Client-side damage and healing presentation

The HUD presentation layer may tint the screen briefly after a replicated damage event (red for health loss, blue for armor-only damage) and after an increase in the local player's replicated health (green, with a `HEALED +N` label). These are client-only visual responses; they do not alter Ghost state or decide damage/healing outcomes. No camera transform is modified by this feature.


## Healing consumables and replicated state

`RECONPlayerVitals` carries replicated bandage/medkit counts, healing state/progress, selected item kind, completion sequence, and last restored amount. The authoritative server additionally tracks the channel end time and starting damage sequence. `RECONPlayerInput.UseHeal` is a one-shot request. The server healing system runs after weapon and safe-zone damage systems so it can cancel a channel when a new damage event arrives. Clients cannot set health, inventory counts, or completion timers.


## Healing character animation presentation

RECONHealingAnimationBridge subscribes to the local player's replicated HUD snapshot. On a transition into healing it sets the configured Animator Boolean (default IsHealing) and fires an optional start trigger; when healing ends or is interrupted it clears the Boolean and fires an optional stop trigger. It never changes server state. Attach it to the character's visual GameObject, assign its Animator, and create the matching parameters/transitions in the Animator Controller. The repository supplies the bridge script, not a retargeted animation asset or production character rig. Test owner/local presentation and remote-player animation behavior after the final Ghost visual hierarchy is assembled.

## Character audio presentation

Attach RECONAudioPresentation to the player visual root and assign spatial clips in the Inspector. It uses a non-looping 3D AudioSource with configurable linear distance attenuation. Add Animation Events to locomotion clips to call PlayFootstep; add events to the weapon fire and reload clips to call PlayWeaponFire and PlayReload. The optional healing bridge plays start, completion, and cancellation cues from the local player's server-replicated healing state. No AudioSource state or audio clip is networked. Remote character sounds rely on each client's presentation/animation events, not server-streamed audio.


## Replicated multiplayer weapon audio

`RECONClientWeaponAudioSystem` observes the Ghost-replicated `RECONWeaponState.ShotSequence` and `IsReloading` on every player Ghost in each client world. A local playback baseline is kept per Ghost entity so joining clients do not replay shots or reloads that happened before observation. New shot sequences play the configured weapon-fire clip at that Ghost's replicated world position; the transition into reloading plays the reload clip. The system is presentation-only and never changes ammo, reload timing, hit results, or other gameplay state.

Add `RECONWorldAudioEmitter` to a client gameplay scene and assign weapon-fire and reload clips. It maintains a small pool of 3D AudioSources with linear distance attenuation. Tune minimum/maximum distance and volume in the Inspector. Because every client observes all relevant player Ghosts, nearby opponents can hear other players' weapon fire and reloads without an audio RPC or replicated AudioSource. The Ghost's transform and event state are the only networked inputs. Verify Ghost send importance/update frequency, source pooling, distance settings, and simultaneous-fire behavior in a multi-client Unity test; a missed intermediate shot sequence may be coalesced into one audible cue on the next observed update.

The system currently uses shared fire/reload clips rather than per-weapon sound banks. Footsteps remain animation-event driven through `RECONAudioPresentation`; healing cues remain driven by the local healing bridge until remote healing visual presentation is wired to the final character hierarchy.


## Weapon-specific fire, reload and bullet-impact audio

The server now writes additional replicated fields on `RECONWeaponState`:
- `ShotWeaponType`: the weapon ID used for the accepted shot (1 AR, 2 SMG, 3 shotgun, 4 sniper, 5 pistol).
- `ImpactSequence`, `ImpactKind`, and `ImpactX/Y/Z`: the latest authoritative ray impact. Kind 1 is a player hitbox/player body; kind 2 is a world-surface collision.

The client-only `RECONClientWeaponAudioSystem` observes every relevant player Ghost and plays the matching local audio at the replicated shooter or impact position. It does not submit RPCs or alter server gameplay. `RECONWorldAudioEmitter` owns a pooled set of 3D AudioSources with configurable linear distance attenuation.

### Inspector configuration

Add one `RECONWorldAudioEmitter` to the client gameplay scene. Assign the `Weapon Fire Clips` and `Weapon Reload Clips` arrays using weapon IDs as array indices: element 1 AR, 2 SMG, 3 shotgun, 4 sniper, 5 pistol. Element 0 is unused. Assign `Player Impact Clip` for flesh/player impacts and `World Impact Clip` for level geometry. Adjust source pool size and hearing distances after multi-client profiling.

An `Explosion Clip` and `PlayExplosionAt` presentation hook are included for future explosive gameplay, but no grenade/explosion gameplay event currently invokes it. Do not treat explosion audio as an implemented gameplay feature yet.

Limitations: only the latest impact is retained on each player Ghost, so multiple impacts between client observations may collapse into one cue. Ghost relevancy, update rate, and packet loss can also delay or coalesce presentation. The event position and kind are server-authored, but the system has not yet implemented material-specific surfaces, ricochet/penetration audio, occlusion/obstruction filtering, distance-based low-pass filtering, or per-weapon impact variations. Footsteps and healing remain on their existing presentation bridges.

Validation checklist:
- [ ] Ghost code generation serializes the new integer and float fields.
- [ ] Each weapon ID plays its matching fire/reload clips.
- [ ] Player impacts and world-surface impacts play at the server raycast position.
- [ ] Walls and distance attenuation are perceptually correct.
- [ ] Multiple simultaneous shooters do not exhaust the audio pool.
- [ ] Dedicated server builds exclude client-only audio playback.
- [ ] Test Android audio performance and mix levels with multiple nearby combatants.



## Server-authoritative grenade projectiles

Source files:
- `Assets/RECON/Entities/RECONGrenadeAuthoring.cs`
- `Assets/RECON/Entities/RECONServerGrenadeSystem.cs`
- `Assets/RECON/Entities/RECONClientGrenadeAudioSystem.cs`

### Required Unity setup

1. Create a grenade visual prefab with a root `LocalTransform`, **Ghost Authoring Component**, and `RECONGrenadeGhostAuthoring`. Configure it as a server-authoritative/interpolated Ghost. Use a visible mesh/renderer; do not add a dynamic Rigidbody or a collider on the initial visual-only prefab. The projectile movement is simulated by the server ECS system.
2. Register the grenade prefab in the project's Ghost Collection.
3. Add `RECONGrenadeAuthoring` to an object inside the shared multiplayer Entities SubScene and assign the grenade Ghost prefab.
4. Keep the shared SubScene loaded in both client and dedicated-server worlds. The authoring component bakes the server grenade configuration and prefab entity reference.
5. Add `RECONWorldAudioEmitter` to the client gameplay scene and assign its Explosion Clip.

The prefab should be visual-only for the initial implementation. The server sweeps a ray between projectile positions against the Unity Physics collision world, reflects velocity on collision, applies gravity, and detonates when its fuse expires. Ensure level colliders are present in the server Physics world. This initial projectile sweep has no dedicated grenade collision shape or material-specific bounce tuning.

### Initial tuning

- Launch speed: 14 m/s
- Fuse: 3 seconds
- Gravity: 9.81 m/s²
- Blast radius: 8 m
- Maximum damage at the blast centre: 100
- Linear falloff to zero at the blast radius
- Throw cooldown: 1 second
- Bounce damping: 0.55
- Post-explosion Ghost lifetime: 1.5 seconds
- Inventory starts at zero; grenade pickups add up to four.

The mobile HUD exposes a hold-to-cook GRENADE button and shows the replicated inventory count. Desktop uses **hold T, release to throw**. The fuse cooks while the button/key is held; the server automatically releases the grenade near fuse expiry to prevent indefinite cooking. A successful launch consumes one grenade. Cooking/launch is accepted only while the match is active, the player is alive, inventory is positive, and the server cooldown has elapsed.

### Damage and attribution

The server applies radial damage to every living player Ghost inside the blast radius, including the thrower. Armor absorbs damage before health. Damage feedback and directional indicators are updated from the explosion position. Eliminations record the thrower's current Netcode NetworkId when that player's Ghost still exists; this is a transient connection ID, not a persistent account identity. Damage and kill totals are attributed to the thrower when their Ghost is present.

The client audio system observes the replicated grenade explosion state and calls `RECONWorldAudioEmitter.PlayExplosionAt` at the replicated projectile position. Audio remains presentation-only; no client controls explosion timing or damage.

### Known limitations and validation

This is a first playable implementation, not final production tuning. There is no grenade cooking/hold-to-throw, trajectory preview, animation, hand attachment, fuse UI, smoke/fire effect, occlusion, friendly-fire toggle, team damage rule, anti-cheat telemetry, or material-specific collision response. A projectile can bounce from any collider in the collision world. Explosion events are state-based and may be missed if a Ghost becomes irrelevant before a client observes the event.

Validation checklist:
- [ ] The grenade prefab bakes and appears in the Ghost Collection.
- [ ] The grenade config singleton exists in client and server SubScenes.
- [ ] Server and clients compile with the editor-managed Entities/Netcode/Physics versions.
- [ ] A client throw request creates exactly one server-owned Ghost.
- [ ] Projectile transform replication and collision sweeps are correct.
- [ ] Fuse, radial falloff, armor-first damage, self-damage and kill attribution are correct.
- [ ] Explosion audio plays once at the replicated position.
- [ ] Test simultaneous throws, 100-player load, Ghost relevancy, dedicated-server build and Android HUD/audio.


### Cooking and trajectory preview

- `RECONPlayerInput.GrenadeHeld` carries the held state through Netcode's command stream.
- The server starts the cook timer when a valid hold begins. Releasing launches the projectile with the remaining fuse time; holding to the configured fuse limit causes an automatic release shortly before detonation.
- Mobile uses pointer-down/pointer-up on the GRENADE control. Desktop uses the T key.
- `Assets/Scripts/RECON/RECONGrenadeTrajectoryPreview.cs` is an optional client-only LineRenderer preview. Attach it to the active gameplay camera (or another scene object), assign the camera, and match launch speed/gravity to the shared SubScene's `RECONGrenadeAuthoring`.
- The preview is approximate and cosmetic. It uses regular GameObject Physics linecasts, not the server's Unity Physics collision world; it does not predict ECS-only colliders, bounce, or final server corrections. The server remains authoritative.

### Explosion visual effects

Assign an optional Particle System/VFX prefab to `RECONWorldAudioEmitter.Explosion Vfx Prefab` alongside the explosion audio clip. The client spawns it at the replicated explosion position and destroys the instance after the configured lifetime. Use a self-terminating particle effect and tune the lifetime to its duration. This effect is cosmetic and is not replicated as gameplay state.


## Throwable equipment: fragmentation and smoke

The throwable inventory now supports two separate types:
- **Fragmentation grenade** — hold **T** (mobile FRAG button), release to throw. It performs the configured pressure blast with linear radial falloff, then a deterministic server-side shrapnel burst. Shrapnel travels along evenly distributed ray directions and is stopped by the first physics collider; player hitboxes receive armor-first damage and server-attributed damage/kill events.
- **Smoke grenade** — hold **Y** (mobile SMOKE button), release to throw. It detonates without damage and triggers a client-side smoke cloud VFX at the replicated detonation position.

### Pickup setup

Use `RECONLootItemAuthoring` on Ghost pickup prefabs:
- Kind **7** = fragmentation grenade; Amount adds to the fragmentation inventory (cap from `Maximum Inventory`, default 4).
- Kind **8** = smoke grenade; Amount adds to the smoke inventory (cap from `Maximum Smoke Inventory`, default 3).

Both types share the configured throw cooldown and fuse duration. The inventory begins empty; configure loot table entries for both types in the loot spawner. Client input never decides the projectile type, fuse, blast or damage: the server validates inventory and match state.

### Configuration defaults

- Fragmentation pressure blast: 8 m radius, 100 maximum damage at the centre, linear falloff.
- Shrapnel: 12 rays, 20 m maximum range, 8 damage per player hit, configurable in `RECONGrenadeAuthoring`.
- Smoke cloud: 6 m configured radius, 14 seconds visual lifetime, configurable in `RECONGrenadeAuthoring`.
- Smoke does not damage players.
- Both types share the 3-second fuse, 14 m/s launch speed, gravity, bounce and 1-second throw cooldown.
- Fragmentation and smoke inventory caps are independently configurable.

### Client presentation setup

On the client scene's `RECONWorldAudioEmitter`:
- Assign **Explosion Clip** and optional **Explosion Vfx Prefab** for fragmentation detonations.
- Assign optional **Smoke Deploy Clip** and **Smoke Cloud Vfx Prefab** for smoke detonations.
- Smoke VFX should be a self-contained Particle System or VFX Graph prefab, authored around a 1-unit radius; the runtime scales it to the configured cloud diameter and destroys it after the replicated duration.
- The grenade trajectory preview responds to either throwable hold action. It remains approximate and cosmetic.

### Important gameplay boundary

Smoke currently creates a replicated detonation event and a client-side visual cloud. It does **not yet** block weapon raycasts, server line-of-sight, player vision or targeting. Those require a separate synchronized smoke-volume/visibility implementation and client rendering tests; do not treat the current visual as cover in competitive play. Fragmentation pressure damage currently checks radius without cover occlusion; the shrapnel rays are blocked by the first collider. Team-damage rules are not yet configurable.

Validation checklist additions:
- [ ] Fragmentation and smoke pickup counts stay within their independent caps.
- [ ] Hold/release, fuse auto-release and cooldown work for both types.
- [ ] Shrapnel ray hits are blocked by walls and damage player Ghosts only.
- [ ] Smoke detonation deals no damage and spawns one client cloud.
- [ ] Smoke cloud size/lifetime, particle performance and Android GPU cost are acceptable.
- [ ] Confirm no duplicate detonation effects during Ghost relevancy changes.


## Expanded throwable equipment: flashbangs and proximity mines

Two additional server-validated throwable types are available:
- **Flashbang** — hold **U** (mobile FLASH), release to throw. After its fuse, players within the configured radius receive a replicated flash impairment. Duration falls with distance and facing direction. A physics ray test checks cover; the target player's own hitbox does not count as cover. The local HUD displays a whiteout overlay while the server-replicated impairment remains active. This is a presentation-level whiteout; it does not yet disable firing, movement, camera input or audio.
- **Proximity mine** — hold **I** (mobile MINE), release to throw. It lands, arms after the normal fuse, then triggers when a non-owner living player enters its trigger radius. The mine detonates with a server-authoritative radial damage event. The thrower is ignored by the trigger scan, but can still be hurt by the blast if standing nearby.

### Loot pickup kinds

- Kind **9** = flashbang; maximum inventory 3.
- Kind **10** = proximity mine; maximum inventory 2.

Both are server-validated; items are consumed on launch. The throwable prefab must be a Ghost registered in the Ghost Collection. The same prefab currently represents all throwable types, so use a generic grenade mesh or replace it with a type-aware visual presentation before release.

### New tuning defaults

- Flash radius: 14 m.
- Maximum flash duration: 3 seconds.
- Mine trigger radius: 4 m.
- Mine maximum damage: 65, with linear radial falloff.
- Both use the shared fuse, launch, gravity, bounce and cooldown settings.

### Remaining limitations

- Flashbang whiteout is not yet a full gameplay stun: movement, weapon firing, camera look and sound remain active.
- Proximity mine trigger checks distance to the player Ghost root; it does not yet use a team/faction filter, line-of-sight or an interaction/disarm system.
- Mine blast and fragmentation pressure damage are radial and currently do not account for cover; shrapnel and flash line-of-sight use physics raycasts.
- Mine and flash VFX/audio currently reuse the general explosion presentation. Dedicated arming beep, warning indicator, disarm interaction and unique visual prefabs remain future work.
- Validate all effects, hitbox filtering, Ghost replication, and UI safe areas on Android.

Validation checklist additions:
- [ ] Flashbang duration scales with range and facing; cover blocks the effect.
- [ ] Whiteout fades to clear when server FlashRemaining reaches zero.
- [ ] Proximity mine arms once, ignores its owner for triggering, and detonates only once.
- [ ] Mine blast damage is authoritative and correctly attributed.
- [ ] Inventory caps and pickups for kinds 9 and 10 work.
- [ ] All four throwable buttons are usable on touch without blocking movement/look.

## Connection approval before player Ghost spawn

RECONConnectionApprovalSystems.cs uses Netcode's IApprovalRpcCommand path before a client receives a NetworkId. The client supplies a short-lived opaque admission credential from RECONConnectionCredentials. The server checks it against its preloaded trusted admission buffer, consumes it once, and adds ConnectionApproved plus a server-only RECONApprovedConnection identity. Unknown, missing, or replayed credentials are disconnected.

Only after Netcode completes approval and assigns a NetworkId does the client send RECONGoInGameRequest. The server now requires the approval identity component to spawn a Ghost and assign the trusted squad. The old fallback that inferred admission from NetworkId has been removed.

The credential setter is an integration seam, not a credential issuer. A trusted backend must issue one-time match-bound credentials, deliver them only to the authenticated player, and load the same credentials plus player IDs and squad IDs into the server-owned RECONMatchAdmissionEntry buffer before the server begins accepting connections. No backend credential issuer, secure client delivery, or server roster loader is committed yet.
