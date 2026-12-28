# RECON Visual Realism Foundation

## Purpose
This milestone establishes a configurable scene-lighting baseline and an Android-aware quality governor. It does not claim photorealism by itself: realistic art requires imported, licensed models, physically based textures, animation clips, terrain and environment audio.

## Server-validated cover stance

The ECS Character Controller accepts a cover-toggle request through the Netcode input command. Entry requires a chest-height physics ray to find a near-vertical surface directly ahead within a bounded distance. The server evaluates the same request against its own collision world and replicates the resulting cover state and surface normal; a client request alone cannot assert that cover was found. While attached, movement is constrained to the wall tangent. If the surface is no longer present, cover state clears. The mobile HUD builder adds a COVER button; keyboard testing uses C. Aircraft insertion clears cover state.

This first pass does not snap the player to the wall, transition around corners, validate weapon peeks, or switch camera shoulders. Those remain follow-up work and require Unity physics/runtime testing.

## Install
1. Open the Unity project and run **RECON → Visuals → Install Realism Foundation**.
2. Assign the gameplay camera and the scene's directional sun to `RECONVisualEnvironmentProfile`.
3. Keep the scene's intended skybox; the profile intentionally does not replace it.
4. Tune fog density and ambient colors for the actual map scale and weather.
5. Add reflection probes to important interiors and reflective surfaces, then bake them for static environments.
6. Use PBR materials with correctly authored albedo/base-color, normal, metallic/roughness (or smoothness) and ambient-occlusion maps. Avoid using one generic material for every surface.
7. Configure URP or HDRP in the Unity project only after checking the installed Unity package version and the target Android GPU. Do not mix incompatible pipeline assets.

## Runtime quality governor
- Device selection uses system RAM, graphics memory and processor count as a coarse initial estimate, not a benchmark.
- Mobile starts at BatterySaver, Balanced or High. Desktop starts at High.
- Mobile adaptation observes average frame time with hysteresis; sustained slow frames lower the tier and sustained fast frames may raise it, capped at High on mobile.
- BatterySaver targets 30 FPS, Balanced 45 FPS, and High/Ultra target the configured 60 FPS ceiling.
- The tiers tune LOD bias, shadow distance/resolution/cascades, MSAA, anisotropic filtering, reflection probes, streaming texture budget and particle raycast budget.
- These are built-in Unity quality settings. A URP/HDRP asset may have its own render-scale, renderer-feature and shadow settings that must be configured in the active pipeline asset as well.
- Do not attach or run this manager on dedicated server scenes. It disables itself in batch mode.

## Realism art checklist
- Characters: high-quality rigged models, skin/hair/cloth materials, facial and hand detail, correct scale, retargeted locomotion/weapon animation and IK.
- Weapons: licensed detailed meshes, correct proportions, physically based metal/polymer/wood materials, optic glass, moving reload parts, recoil animation and sound.
- World: terrain heightmaps, layered ground materials, vegetation density/LOD, roads, buildings, interior props, water and weather.
- Lighting: HDR sky, sun direction/intensity, baked indirect lighting, local reflection probes, contact shadows and restrained fog.
- Camera: calibrated FOV, weapon sway/recoil, ADS optics, exposure and restrained post-processing.
- Audio: distance attenuation, occlusion, indoor/outdoor reverb, material-specific footsteps, weapon tails, wind and ambience.
- Mobile: LOD groups, occlusion culling, texture streaming, GPU profiling, thermal tests and stable frame pacing.

## Validation status
Source committed only. No Unity Editor compile, active render-pipeline inspection, scene bake, Android device profiling, or visual comparison has been performed. Realism cannot be judged until actual art assets and the target render pipeline are present.


## Generated world blockout
Run **RECON → World → Generate Terrain and Road Blockout** from the Unity Editor.
- Generates a deterministic Perlin/fractal-noise heightmap with configurable seed, resolution, map size and elevation.
- Creates a terrain collider and editable TerrainData asset under `Assets/RECONGenerated/World`.
- Creates a terrain-following road mesh with a MeshCollider and a pipeline-compatible blockout material when a supported shader is available.
- Creates four named POI transform anchors for later building/loot/mission placement.
- Rebuilding requires the explicit **Replace previous generated world** option. Review and save the active scene after generation.

This is a greybox foundation only. It does not supply real terrain textures, vegetation, buildings, water, roadsides, erosion simulation, terrain streaming or final collision/navigation. Add licensed PBR terrain layers and art assets, then profile the target Android device. Do not mistake procedural noise for a finished natural landscape.


## Prefab-driven environment dressing
After generating the terrain and road, run **RECON → World → Dress Terrain with Prefabs**.
- Assign a licensed tree prefab. Trees are stored as Unity Terrain tree instances, not thousands of standalone GameObjects.
- Assign an optional rock prefab; a bounded number of rock instances are placed outside road and POI clearance zones.
- Assign an optional building prefab; one instance is placed at each generated `POI_` anchor.
- Tree placement uses deterministic random seed, terrain slope filtering, road clearance and POI exclusion.
- Existing tree instances are preserved by default; clearing them is an explicit opt-in. Replacing the dressing root is also explicit.

Use optimized prefabs with LOD Groups, correct scale, mobile-friendly materials and simple collision. This tool does not create vegetation or architecture assets, terrain texture layers, building interiors, navmesh, water or a finished map. Check prefab origin/pivot and collider setup before generating. Large rock/building counts can affect draw calls; profile the Android target.


## Modular enterable buildings
Run **RECON → World → Generate Enterable Building** in the Unity Editor.
- Select a POI anchor in the scene before generation to place the building at that location; otherwise it starts at world origin.
- Required prefabs: floor slab, wall segment and door. Optional prefabs: ceiling, window segment, stairs and furniture.
- Configure footprint, wall height/thickness, floor-to-floor height, 1–5 floors, wall segmentation and window frequency.
- The generator creates separate shell/floor and interior-prop roots plus an entry interaction anchor.
- Furniture placements use a deterministic seed. The generator does not create meshes or materials; supplied prefabs retain their own materials, colliders and components.

For server-authoritative doors, the door prefab must be authored as a Netcode Ghost with the correct physics collider and `RECONDestructibleAuthoring` configured as kind 2. The server door system validates interaction distance, match state, player survival and keycard requirements. A visual door prefab without that Ghost/collider setup is decorative only.

This is a modular layout starter, not an architectural solver: inspect wall pivots and segment dimensions, ensure the door opening aligns, add interior navigation and lighting, and validate stair traversal. Furniture is placed with simple random positions; manually refine clipping and gameplay cover. No finished building art or interior assets are included.


## Material-specific environmental damage
Destructible Ghost prefabs now expose a replicated surface material:
- `0`: concrete
- `1`: wood
- `2`: glass
- `3`: metal

Every accepted server-side weapon hit advances a damage sequence and computes a damage stage from remaining structural health (light, heavy, critical). Client presentation baselines counters on first observation to avoid replaying historical damage effects after a late join. Configure the scene's `RECONWorldAudioEmitter` with four matching impact clips and three optional staged crack/deformation VFX prefabs.

The existing destruction sequence still owns the final break event; windows use the window-break audio/VFX slot, while other structures use the structure-break slot. Effects are client-only and do not modify health, collision or match outcomes.

Important limitations: staged effects are currently spawned at the Ghost root, not the precise ray-hit point; the server does not yet replicate a surface normal or per-hit contact position. A stage event is sequence-based, so multiple hits between network snapshots may be represented by the latest stage only. Glass shard physics, debris pooling, material-specific penetration, persistent damaged meshes and structural collapse simulation are not implemented. Supply lightweight, short-lived VFX suitable for Android.


## Server-authoritative bullet penetration
Weapon raycasts now walk collision results from nearest to farthest. Each destructible Ghost has a configurable penetration resistance. Weapon penetration energy is server-selected by weapon type; when a round passes a destructible surface, remaining energy is reduced and subsequent player/prop damage is attenuated. Non-destructible world geometry and deployable barricades remain blockers. The server still owns ammo, hit selection, prop health and player damage.

Suggested starting resistance values (tune against actual collider thickness and weapon feel):
- Glass: 0.15
- Wood: 0.45
- Concrete: 2.5
- Metal: 3.0

Suggested weapon penetration energy:
- Assault rifle: 1.35
- SMG: 0.65
- Shotgun: 0.30
- Sniper rifle: 2.80
- Pistol: 0.45

These values are abstract gameplay units, not real ammunition specifications. The weapon can pass through a surface only when its remaining energy exceeds that surface's resistance. Every successful penetration reduces subsequent damage to 68% of the previous amount. Explosion damage also advances the replicated damage-stage state.

Limitations: the current physics raycast result list supplies hit surfaces, but the system does not measure exact physical thickness or model angle-dependent penetration. Resistance is a prefab-authored tuning value. Non-destructible terrain/building geometry remains opaque. No structural collapse or debris simulation is claimed in this milestone; those require dedicated physics-safe fragments and further server load testing.


## Structural collapse and debris presentation
- When a wall, door, window or other non-explosive destructible reaches zero health, the dedicated server removes its `PhysicsCollider` through a deferred EntityCommandBuffer. The next physics-world build no longer treats the destroyed prop as a solid blocker.
- The replicated `IsDestroyed` and `DestructionSequence` still keep the Ghost available briefly (0.65 seconds) so clients can receive the event before despawn.
- Explosive damage applies the same collision removal to destroyed non-explosive props. Explosive barrels retain their own chain-reaction path and are not prematurely stripped of their collider.
- Clients trigger the existing break sound/VFX plus optional collapse-dust and lightweight debris prefabs through `RECONWorldAudioEmitter`. Assign short-lived, low-poly or particle-only effects in the scene. These effects are presentation-only; do not give them gameplay colliders, Ghost components or authoritative damage scripts.
- This milestone removes the destroyed prop's server collision; it does not yet create persistent rubble, physically simulated debris, structural load transfer, multi-piece wall fracture, or client-side replacement of the intact mesh before despawn. Those require dedicated fragment assets and separate performance/network budgets.
- Validation remains source-level until the Unity project is opened: confirm `PhysicsCollider` removal is supported by the project's Entities/Unity Physics versions, test the next-tick collision rebuild, verify Ghost despawn timing, and profile debris effects on Android.


### Bounded visual debris fragments
The structural-collapse emitter can optionally spawn a small set of supplied fragment prefabs:
- Configure up to 12 fragments per collapse event and a global active-fragment ceiling (default 48).
- Fragments receive a short visual Rigidbody impulse and spin, then are removed after the configured lifetime (default 2.5 seconds).
- All fragment colliders are disabled before physics begins. These fragments therefore cannot block players, bullets or vehicles and do not replicate gameplay state.
- Keep fragment prefabs low-poly, small and visually distinct from intact building parts. Leave the array empty to use dust/debris particle effects only.
- The cap is per client emitter, so a busy firefight cannot create an unbounded debris population. This is a bounded instantiate/destroy implementation, not an object pool; profile allocation spikes on target Android devices before increasing the cap.


## Destructible mesh-state replacement
Add `RECONDestructibleVisualRegistry` to the gameplay presentation scene and configure one binding per destructible kind. Configure each destructible Ghost prefab as logic-only (no visible renderer) when using these replacement proxies, otherwise the original mesh and proxy will overlap:
- Assign a complete intact visual prefab and complete replacement prefabs for light, heavy and critical damage. Use separate meshes/materials for cracked plaster, splintered wood, fractured concrete, bent metal or progressively shattered glass.
- The destroyed visual prefab replaces the previous mesh when the server-replicated destruction sequence changes. Model real holes into the broken wall/window mesh so players can see and shoot through the opening after the server removes its collider.
- Each binding supports a local offset and rotation. Initial state is also applied to late joiners, so they see the correct intact/damaged/destroyed model without replaying old damage effects.
- Replacement models are client-side, have colliders disabled and are subject to a scene-wide active visual cap (default 256). Proxies follow Ghost transforms and are removed when their Ghost disappears. The registry reuses its entity tracking buffers to avoid allocating a new tracking set every simulation frame.
- The proxy prefab supplies the complete visible mesh; the ECS Ghost retains the authoritative physics collider and health. Do not put gameplay scripts, Ghost components or active colliders on visual prefabs. The server remains responsible for collision removal, health and match outcomes.
- This does not procedurally fracture arbitrary meshes. Broken-state geometry must be authored and licensed, and the scene must not also render the original Ghost mesh.


## Specialized glass and door break presentation
The client destruction presenter now selects a dedicated break effect from the replicated Ghost state:
- Glass surfaces (material ID 2) and window props (kind 3) trigger a configurable sharp shatter cue and optional shard-burst VFX.
- Door props (kind 2) trigger a configurable hinge-failure cue and optional falling-door visual.
- Other structural props continue using the general collapse audio, dust and bounded debris path.
- Configure the two new audio clips and render-only VFX prefabs on the scene's `RECONWorldAudioEmitter`. Keep shard/falling-door effects short-lived and lightweight; they must not carry gameplay colliders, Ghosts or damage scripts.
- The effects only play after the client observes the server-replicated destruction sequence. Clients cannot break doors or glass by invoking these methods; health and collider removal remain server-owned.

This is a presentation milestone, not a physical hinge simulation: the supplied falling-door prefab must animate its own visual fall. The server currently removes the destroyed door collider rather than simulating hinge joints, and glass shards are visual-only. Validate prefab pivots, animation timing, audio distance and Android particle cost in Unity.


## Server-authoritative structural weak points
Destructible prefabs can optionally define one spherical weak-point region in local space:
- Set **Weak Point Radius** above zero to enable it; zero disables the feature.
- Set **Weak Point Local Center** to the vulnerable location relative to the destructible Ghost's origin.
- Set **Weak Point Damage Multiplier** to the intended bonus (default 2.5×; minimum 1×).
- The dedicated server transforms the actual physics hit position into the prop's local space and checks the configured radius. A valid weak-point hit applies the multiplier to that prop's health damage before normal damage-stage and destruction handling.
- The fields are Ghost-replicated for consistent configuration/state visibility, but the client cannot claim a weak-point hit or choose the multiplier. Explosive area damage does not receive the direct-hit weak-point bonus.

Use this for authored weak panels, exposed support joints or vulnerable machinery housings. Keep the radius smaller than the target feature and validate the prefab pivot/scale. This is a single spherical zone per prop, not arbitrary per-triangle hit zones or a structural engineering simulation. No Unity physics/runtime validation has been performed yet.


## Structural support propagation
A destructible can optionally participate in a hand-authored support graph:
- Give a support section a unique positive **Structural Node Id**.
- On each section that depends on it, set **Required Support Node Id** to that support's node ID.
- When the support is destroyed, the dedicated server marks matching dependent sections destroyed, removes their physics colliders, and retains their Ghost destruction state briefly for client mesh/effect presentation.
- A dependent section can itself have a Structural Node Id, allowing a controlled multi-stage cascade on subsequent simulation updates. Each source is processed once.
- Leave both IDs at zero for ordinary independent props. IDs must be unique within the match's loaded destructible set; avoid reusing IDs for unrelated buildings.

This is an explicit one-parent support-link graph, not automatic structural analysis, force simulation or arbitrary mesh fracture. Cascades are intentionally authored and server-owned. Validate graph IDs and prefab collision in Unity before enabling this on a live map. No Unity compile, physics runtime or multiplayer test has been performed.


## Deployable barricade damage and cover lifecycle
Deployable barricades now replicate health damage stages. Server-confirmed weapon hits advance the damage sequence and stage (light, heavy, critical); the client plays the configured wood/material damage sound and VFX using the existing world audio emitter. When health reaches zero, the server removes the barricade physics collider through a deferred command buffer, keeps the Ghost briefly for presentation, then despawns it after 0.65 seconds. Barricades remain bullet blockers while alive; destroyed barricades no longer block movement or shots after collider removal. This is not yet a cover-peeking or stance-height system, and it does not spawn persistent rubble. Configure the barricade prefab's MaxHealth and wood damage assets, then test collision rebuild and presentation in Unity.


## Tactical crouch camera and lean controls
The local ECS camera now reads the locally owned player's replicated crouch state and smoothly lowers its pivot while crouched. Lean is camera presentation only: hold Q/E on desktop or the generated LEAN L/LEAN R touch controls on mobile. The camera eases a small lateral shoulder offset and roll, then recentres on release. This does not move the server-authoritative player collider, does not extend weapon hitboxes, and does not grant the player extra cover protection; those require a separate server-side stance/peek mechanic. Regenerate the mobile HUD with RECON → UI → Create Mobile HUD to add the two lean buttons. Validate camera clipping, aim alignment, multi-touch and first-/third-person consistency in Unity.


## Server-authoritative crouch and lean firing origin
Lean input is included in the Netcode player command and clamped to -1/0/+1 by the server. Lean is accepted only while aiming. The replicated movement state drives the server hitscan muzzle origin: crouching lowers it, and leaning shifts it laterally by a fixed bounded amount. The local camera only animates lean while aiming, matching the server's acceptance rule. Clients cannot submit a muzzle position or damage multiplier. This is an initial firing-origin mechanic, not full body hitbox peeking: the player capsule is unchanged and the server does not yet ray-test whether an actual wall is beside the player. A future cover-awareness pass must add obstruction validation before granting any concealment advantage. Test muzzle alignment, wall clipping, prediction and Ghost smoothing in Unity.


## Server-validated cover-side leaning
The dedicated server now probes horizontally from the player's torso toward the requested lean side. A non-self collider must be detected between 0.28 m and 0.70 m for that side to qualify as nearby cover. If there is no qualifying side surface, the server resets lean to neutral; the accepted lean state is replicated and the camera follows that state. The server still performs the normal hitscan from the accepted firing origin, so intervening walls remain shot blockers. This is a conservative proximity gate, not a complete corner/edge solver: it does not classify material, prove that the player is fully concealed, or guarantee a safe peek angle. Validate with actual cover prefabs and network prediction in Unity.


## Wall-aware character-controller movement
The predicted character-controller input path now casts a short chest-height probe in the requested planar movement direction. It ignores the owning player's collider, selects the nearest remaining hit, and removes only the component of movement directed into that surface normal. Tangential movement is preserved, allowing the controller to slide along nearby walls instead of repeatedly pushing directly into them. The character controller remains responsible for final capsule collision and step handling; this probe is an input assist, not a replacement for collision resolution. The check runs only when the physics-world singleton is available. Validate corners, doorways, ramps, other player bodies, prediction rollback and mobile performance in Unity.
