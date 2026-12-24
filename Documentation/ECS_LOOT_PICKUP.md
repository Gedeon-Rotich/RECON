# ECS Loot Pickup

Status: Initial server-authoritative pickup path committed. Unity import, Ghost baking, compilation, multiplayer replication and Android tests remain pending.

## Implemented
- Keyboard E and the mobile Pickup button produce a Netcode InputEvent on the player Ghost.
- Keyboard G and the mobile Drop button produce a separate server-validated weapon-drop InputEvent.
- RECONLootItemAuthoring bakes pickup kind, amount and allowed pickup radius.
- RECONServerLootPickupSystem runs on the server and accepts requests only during an active match from living players.
- The server chooses the nearest item within its configured radius and applies health, armor or ammunition within capacity limits.
- A pickup is consumed only when it changes player state. The server destroys the loot entity so Netcode replicates its despawn and prevents duplicate collection.

## Pickup kinds
| Kind | Value | Effect |
|---|---:|---|
| Health | 0 | Restores health up to MaxHealth |
| Armor | 1 | Restores armor up to MaxArmor |
| Ammunition | 2 | Adds reserve ammo to the active weapon |
| Weapon | 3 | Adds a weapon to the first free inventory slot |
| Attachment | 4 | Installs an attachment on the currently selected weapon |

The ECS player now has three replicated weapon slots. Slot 1 starts with an assault rifle; slots 2 and 3 begin empty. Weapon pickup Ghosts can grant an SMG, shotgun, sniper rifle, pistol or another rifle. The server inserts the pickup into the first free slot. If all three slots are occupied, the currently selected slot becomes the replacement target; the server drops the outgoing weapon with its exact ammunition and equips the picked-up weapon in that slot.

## Unity Editor setup
1. Create visible pickup prefabs with appropriate colliders.
2. Add RECONLootItemAuthoring to each prefab and choose its kind, amount and pickup radius.
3. Add Ghost Authoring Component to the same root and configure it as a replicated, non-owned Ghost.
4. Register each pickup prefab in the Netcode Ghost collection.
5. Ensure the server spawns pickup Ghosts into the gameplay world. Do not use the legacy LootSpawner for multiplayer; it uses local Instantiate.
6. Keep the existing mobile Pickup control and three numbered weapon-slot controls in the HUD. Active Input Handling should remain Both for keyboard testing. Keyboard keys 1, 2 and 3 select slots.

The pickup system processes replicated loot Ghosts present in the server ECS world. `RECONServerLootSpawnSystem` creates the initial weighted loot set from the configured spawn points and Ghost prefab table. Weapon drops use the separate **Weapon Drop Prefabs** list on the same `RECONLootSpawnerAuthoring` singleton.

## Security and limitations
- Clients submit only a pickup request, not an entity ID, reward amount or player position.
- The server checks match state, alive state, distance, reward capacity and item existence.
- This first pass uses a simple 3D distance check; line-of-sight, cooldowns, interaction prioritization and anti-cheat telemetry are not included.
- Ammunition pickups currently add reserve rounds to the active weapon, with a temporary 300-round reserve cap. Weapon classes have provisional server-side profiles.
- The system requires NetworkStreamInGame, consistent with existing server gameplay systems.

## Validation checklist
- [ ] Unity 6000.7.0f1 imports and compiles the authoring and system scripts.
- [ ] Ghost baking serializes RECONLootItem fields.
- [ ] A server-spawned pickup appears on all clients.
- [ ] Only one player can collect a given pickup.
- [ ] Out-of-range, eliminated-player and pre-match requests are rejected.
- [ ] Full health/armor pickups remain in the world.
- [ ] Ammo pickup updates the replicated HUD reserve count.
- [ ] Server despawn is visible to every client.
- [ ] Two-client and dedicated-server tests pass.


## Server-side loot spawning

Source files: `RECONLootSpawnerAuthoring.cs` and `RECONServerLootSpawnSystem.cs`.

The spawner authoring component bakes a list of world-space spawn point positions and a weighted table of pickup Ghost prefabs. When the match enters warmup, the dedicated server selects one prefab per spawn point using the configured weights and instantiates the Ghosts. A server-side marker prevents the same world from spawning the initial loot set twice.

### Editor setup
1. Create a `RECON_LootSpawner` GameObject in the shared multiplayer Entities SubScene.
2. Add `RECONLootSpawnerAuthoring`.
3. Create empty child transforms at the locations where loot should appear and assign them to **Spawn Points**. The baked positions are world-space coordinates.
4. Add each health, armor and ammunition pickup Ghost prefab to **Loot Table** and assign a positive weight. Higher weights make an item more likely; weights are relative, not percentages.
5. Every listed prefab must include `RECONLootItemAuthoring`, Ghost Authoring Component and a visible representation. Register each in the Ghost collection.
6. Ensure the shared SubScene is loaded by the dedicated server.

The initial spawn is one item per configured point. This first pass does not yet respawn consumed loot, randomize point occupancy, enforce per-zone loot density, or use biome/building-specific tables. Use enough spawn points to cover the intended playable map and avoid placing them inside geometry.

### Current limitations
- The spawner uses a deterministic configured seed, so the same seed and table produce the same initial sequence. Change the seed between server allocations if varied layouts are desired.
- Spawn points are baked once as world positions; moving the spawner GameObject after baking does not move them.
- This system waits for the first player Ghost to enter warmup. If the match never starts, no loot is created.
- Loot is currently spawned once per server world. A production multi-match process will need a per-match spawn lifecycle/reset.
- Unity Ghost baking, server instantiation, client visibility and dedicated-server execution still require Editor/runtime validation.

## Three-slot weapon inventory

The player Ghost carries a replicated fixed three-slot inventory. Slot 1 starts with the configured starter rifle; slots 2 and 3 are empty. Each slot stores weapon class, magazine ammunition and reserve ammunition. The server is authoritative for slot contents and switching.

### Supported weapon classes
| Class ID | Weapon | Server profile (damage / rate / magazine) |
|---:|---|---|
| 1 | Assault rifle | 25 / 8 shots per second / 30 |
| 2 | SMG | 18 / 12 shots per second / 35 |
| 3 | Shotgun | 12 per pellet ray hit / 1.1 shots per second / 8 |
| 4 | Sniper rifle | 90 / 0.8 shots per second / 5 |
| 5 | Pistol | 22 / 4 shots per second / 15 |

These are prototype tuning values, not final balance. The current hitscan implementation applies one raycast damage event; the shotgun profile is therefore a provisional single-hit profile, not a multi-pellet spread implementation.

### Switching and HUD
- Mobile numbered buttons 1–3 and keyboard keys 1–3 send a slot request through the player input command.
- The dedicated server accepts only populated slot indices, saves the outgoing weapon's ammo, loads the selected slot's ammo and applies that weapon's server profile.
- Switching is rejected while a reload is in progress.
- The ECS HUD displays the active weapon, all three slot labels and the selected weapon's installed attachment categories.
- The player can hold up to three weapons. Each weapon slot stores its own optic, barrel, magazine and grip attachment IDs. Attachment pickups are server-authoritative and replace an existing attachment in the same category.

### Weapon pickup prefab
Set `RECONLootItemAuthoring` to **Weapon**, then select the desired **Weapon Class**. For ordinary world pickups, leave magazine/reserve overrides unset so the server uses that class's default profile. Dropped weapons carry exact ammunition overrides. The server inserts a pickup into the first free slot; with a full inventory, select the slot to replace using 1/2/3 and tap PICKUP. The outgoing weapon is spawned as a world pickup, then the new weapon is equipped.

### Validation still required
- [ ] Unity compiles the new Ghost inventory component and input field.
- [ ] The three inventory slots replicate to clients.
- [ ] Mobile buttons and keyboard keys 1–3 select only populated slots.
- [ ] Ammo is preserved when switching away and back.
- [ ] Each weapon uses the expected fire cadence, damage, range and magazine capacity.
- [ ] Weapon pickups fill a free slot; when full, selecting a slot and picking up a weapon drops the outgoing weapon with exact ammo and attachments and equips the new one.
- [ ] Dedicated server rejects malformed or unpopulated slot requests.
## Server-authoritative weapon dropping

`RECONServerWeaponDropSystem.cs` handles the Drop request on the dedicated server after the weapon simulation system.

### Configure drop prefabs
1. Create one replicated, non-owned Ghost pickup prefab for each weapon class you want players to drop.
2. Each prefab must include `RECONLootItemAuthoring` configured as **Weapon**, its matching **Weapon Class**, and the Ghost Authoring Component. Register it in the Ghost collection.
3. On the same `RECONLootSpawnerAuthoring` object in the shared multiplayer SubScene, populate **Weapon Drop Prefabs** with the class ID and matching prefab for every supported weapon.
4. Keep these prefabs registered and available to both client and dedicated-server Ghost collections.

### Drop behavior
- Press **G** on keyboard or tap the mobile **DROP** control to drop the currently selected weapon.
- The server rejects drops outside an active match, from eliminated players, during reload, when the selected slot is empty, or when no matching drop Ghost prefab is configured.
- The server spawns the weapon pickup slightly in front of the player and carries the exact current magazine and reserve counts into the world pickup.
- The dropped slot is cleared. If another weapon remains, the server automatically equips the next populated slot. If no weapon remains, firing is disabled until the player picks up another weapon.
- Another player can collect the dropped Ghost through the existing server pickup system. The exact dropped ammunition is restored to the new owner's slot.
- Dropped weapons use the configured Ghost prefab visuals and pickup radius. Add a collider and suitable visual model to each prefab.

### Remaining limitations
- The current implementation drops only the selected weapon; there is no inventory drag/drop or slot-specific drop selection.
- No drop cooldown, world despawn timer, weapon collision settling or weapon-specific ammo pools yet. Full-inventory replacement uses the currently selected slot and requires a matching old-weapon Ghost in **Weapon Drop Prefabs**.
- The server does not yet enforce a minimum distance from walls or prevent drops inside inaccessible geometry.
- Validate Ghost prefab registration, server spawning, replicated despawn/pickup, ammo preservation and simultaneous player drops in Unity.

## Weapon attachments and customization

The ECS inventory now stores four attachment categories independently for each of the three weapon slots. The server owns installation and the resulting weapon statistics. Attachment state is replicated with the player Ghost, survives weapon switching, and is copied into dropped weapon pickups. Replacing a weapon drops the old weapon with its attachments; collecting that dropped weapon restores them.

### Attachment pickup setup

1. Create a visible pickup prefab with a collider, RECONLootItemAuthoring, Ghost Authoring Component and Ghost collection registration.
2. Set **Pickup Kind** to **Attachment**.
3. Choose **Attachment Category** and **Attachment Id**.
4. Add the prefab to the weighted **Loot Table** on RECONLootSpawnerAuthoring.
5. Ensure the shared multiplayer SubScene is loaded on the server and clients.

The pickup installs on the currently selected weapon. One attachment can occupy each category per weapon; a new pickup replaces the existing attachment in that category. Installation is rejected if the player has no weapon equipped or is reloading.

### Prototype attachment effects

| Category | ID | Effect |
|---|---:|---|
| Optic | 1 | +10% weapon range |
| Optic | 2 | +20% weapon range |
| Barrel | 1 | +10% weapon range |
| Barrel | 2 | +15% weapon range |
| Magazine | 1 | +50% magazine capacity |
| Magazine | 2 | +25% magazine capacity |
| Grip | 1 | 15% faster reload |
| Grip | 2 | 25% faster reload |

These are provisional gameplay modifiers, not final balance. Optics currently modify server weapon range only; visual scope zoom, ADS reticles, recoil, weapon meshes, attachment animations and sound suppression are not implemented. The HUD shows installed category IDs on the selected weapon.

### Attachment validation checklist

- [ ] Attachment Ghost prefabs bake and replicate their category and ID.
- [ ] Server rejects invalid category/ID values and attachment pickups when no weapon is equipped.
- [ ] Installing an attachment replaces only that category on the selected weapon.
- [ ] Attachment effects apply to server weapon stats and persist after switching away and back.
- [ ] Dropping, swapping and collecting a weapon preserves its attachment IDs.
- [ ] Client HUD shows the replicated attachment state.
- [ ] Unity compilation, Ghost serialization and dedicated-server/client tests pass.


## Spread, recoil and aiming down sights

- Holding the existing AIM control (or desktop right mouse button) switches the local ECS camera to its aim distance, shoulder offset and aim FOV.
- The client command carries only AimHeld and clamped camera pitch. The dedicated server calculates the shot direction, deterministic cone sample and recoil.
- Weapon classes have distinct base spread and recoil/recovery tuning. ADS reduces spread; it also slightly reduces per-shot recoil.
- Grip attachments reduce per-shot recoil while retaining their existing reload-speed bonus.
- The HUD appends ADS while the server-replicated weapon state reports that the player is aiming.

This is an initial deterministic hitscan model, not a complete weapon presentation system. Local camera/weapon kick, crosshair bloom, optic-specific zoom, scope reticles, lag compensation and aim-pitch rate validation remain outstanding. Tune spread/recoil values with actual mobile device tests before competitive release.


## Visual recoil, crosshair and optic zoom

- Server-replicated recoil pitch/yaw drives a smoothed local camera presentation offset. The camera does not write gameplay state or submit its visual offset as client-authored recoil.
- A four-segment HUD crosshair expands with recoil and tightens while aiming.
- Optic attachment ID 1 selects a red-dot FOV while ADS; ID 2 selects a magnified FOV. No optic uses the standard ADS FOV.
- Optic zoom and crosshair changes are client presentation only; the server still calculates all hit directions and damage.

The FOV and bloom values require device testing and tuning. A rendered scope reticle, weapon model animation and optic-specific ballistic zeroing are not included yet.


## Healing consumables (ECS)

Loot kinds `5` and `6` are Bandage and Medkit. A bandage pickup adds one item up to a five-item cap; a medkit adds one up to a three-item cap. Configure their Ghost loot prefabs with `RECONLootItemAuthoring`, Kind Bandage/Medkit, and an amount value is not used. Players request use with the HUD **HEAL** button or keyboard `H`. The server prefers a bandage when available, otherwise a medkit. A bandage channels for 2.5 seconds and restores up to 40 health; a medkit channels for 5 seconds and restores up to 100 health. Healing never exceeds MaxHealth.

The server consumes the item only after successful completion. Any new damage event (including safe-zone damage), firing, or movement interrupts the channel and preserves the item. The server owns the timer, inventory count, cancellation, and health change; clients only submit a one-shot request and display replicated progress. Current limits: no healing while at full health, no armor restoration, no revive, no use while eliminated or outside an active match, and no animation/hand prop yet. Set up separate bandage and medkit Ghost prefabs and include both in the loot table to make them spawn.


## Grenade pickups

Grenades use pickup kind **7**. Configure a world pickup prefab with `RECONLootItemAuthoring`, set Kind to Grenade, and choose the amount. The server adds the amount to the player's replicated grenade inventory up to the current four-grenade cap. Full inventories reject the pickup and leave it in the world. The pickup prefab must be a Ghost and registered in the Ghost Collection like other networked loot.

Grenade pickup and throw are server-authoritative. The mobile HUD has a hold-to-cook GRENADE action; desktop uses **hold T, release to throw**. The initial inventory is zero, so players must find grenade loot. A successful throw consumes one grenade and observes the server cooldown. Clients cannot spawn projectiles or submit damage values.


### Throwable pickup types

- Kind **7**: fragmentation grenade; adds to the grenade inventory, up to the configured fragmentation cap.
- Kind **8**: smoke grenade; adds to the separate smoke inventory, up to the configured smoke cap.

Create separate Ghost pickup prefabs for each type and add both to the weighted loot table. Fragmentation is held with **T** (mobile FRAG); smoke is held with **Y** (mobile SMOKE). Release to throw; the server starts the fuse while held and consumes the relevant inventory item on launch. Smoke currently creates a visual cloud but does not yet provide bullet/vision occlusion.


### Advanced throwable pickup kinds

- Kind **9**: flashbang (maximum inventory 3).
- Kind **10**: proximity mine (maximum inventory 2).

Assign separate weighted loot table entries and use the existing Ghost pickup prefab setup. Flashbang is held with **U** (mobile FLASH); proximity mine is held with **I** (mobile MINE). Flashbang applies a distance/facing-scaled whiteout through replicated player state. Mines arm after landing and trigger on a nearby non-owner player. Both are validated and consumed by the server.

### Mine counterplay

- Armed mines within 12 metres are detected from replicated mine Ghosts and shown as a red HUD warning with a relative bearing and distance. This is client-side presentation only; the server still owns mine state and triggering.
- Press **F** or tap **DISARM** to request disarming. The server selects the nearest armed mine within 2.25 metres and despawns only that mine. A request cannot target a client-supplied entity or position; eliminated players cannot disarm.
- The mobile DISARM button is always visible in this prototype HUD. It only succeeds when an armed mine is close enough. Mine warning visibility depends on the mine Ghost being relevant to the client.
- No disarm progress/channel, enemy-only restriction, mine ownership/team filtering, warning beep, or anti-cheat telemetry is included yet. Unity Ghost replication and multi-client behavior still require runtime validation.

### Tripwires and barricades

- Pickup kind **11** grants tripwire charges (cap 3); kind **12** grants barricade charges (cap 2).
- Press **O** or tap **WIRE** to place a tripwire ahead of the player. It spans 3 metres and triggers once when a non-owner player crosses within 0.45 metres of its line. The server applies configurable armor-first damage (default 35), reports actual damage/eliminations to the owner without revealing the victim's identity, and credits the owner's combat totals.
- Press **P** or tap **COVER** to place a barricade ahead of the player. The barricade prefab needs a Ghost Authoring Component, `RECONDeployableGhostAuthoring`, and a baked Unity Physics collider. Weapon hits reduce its 250-point default durability until it despawns.
- Add `RECONDeployableAuthoring` once to the shared multiplayer Entities SubScene and assign both prefabs. Register both in the Ghost Collection. Placement uses a server-validated forward offset and cooldown. The server raycasts down to snap the item to walkable ground, rejects steep surfaces and obstructed approach paths, prevents overlap with existing deployables, and avoids spawning inside another player. Placement rotation follows the ground normal. The client shows a lightweight placement footprint preview; it is advisory only, while the server performs the final checks.


### Deployable placement validation and preview

`RECONServerDeployableSystem` now requires the Unity Physics world and validates each request before consuming an item:
- A downward server raycast must find a surface with an upward normal of at least 0.75.
- The approach corridor must be clear of blocking colliders.
- The placement footprint must not overlap another deployable or another player's body.
- The placed Ghost is snapped to the hit point and rotated to align with the ground.
- Failed requests do not consume the tripwire/barricade or start the cooldown.

The local preview draws a wire line and barricade footprint near the player's forward placement point when the corresponding inventory is available. Its collision test is only a visual hint; the server remains authoritative and may reject a preview that differs due to latency, collider setup or physics-world differences.


## Destructible environment props

Source files: RECONDestructibleAuthoring.cs, RECONServerWeaponSystem.cs, and RECONServerDestructibleSystem.cs.

Add RECONDestructibleAuthoring to the root of a replicated Ghost prop and add a baked Unity Physics collider to that same entity. The collider hit by the server weapon raycast must be the entity carrying RECONDestructible; child collider entities need a forwarding/hitbox component before they can damage the root prop.

Kind values:
- **1 — Wall section:** weapon damage reduces health; at zero the Ghost despawns.
- **2 — Door:** weapon damage reduces health; at zero the Ghost despawns. This prototype does not animate a door opening.
- **3 — Window:** weapon damage reduces health; at zero the Ghost despawns. Glass shards and repair are not included.
- **4 — Explosive barrel:** weapon damage reduces health; at zero the server applies a radial blast and despawns the barrel. Default tuning is 150 health, 8 metre radius and 100 maximum damage, with linear distance falloff and armor-first damage.

All health changes and destruction decisions are server-authoritative. Clients receive Ghost state/despawn updates. Explosive-barrel damage is labelled EXPLOSIVE PROP in the damage HUD and is treated as environmental damage (no player kill credit). This pass does not yet include blast line-of-sight, fire propagation, structural collapse, material-specific weapon resistance, physical glass shards, or repair.

### Editor setup
1. Create a visible prop prefab with its collider and RECONDestructibleAuthoring on the collider entity/root.
2. Add Ghost Authoring Component and register the prefab in the Ghost Collection.
3. Set Kind, Health, Blast Radius and Blast Damage in the authoring component. Blast values are used only for kind 4.
4. Ensure the Ghost prefab is available to both client and dedicated-server worlds and that its Physics collider is baked into the same entity.
5. Place instances in the shared multiplayer SubScene. Static unbaked scene colliders can still block shots, but cannot be damaged by this system.

### Validation checklist
- [ ] Unity compiles and bakes each destructible Ghost.
- [ ] Server weapon raycasts hit the same entity that carries RECONDestructible.
- [ ] Wall, door and window Ghosts despawn at zero health on every client.
- [ ] Barrel blast damage falls off with distance, damages armor before health and despawns once.
- [ ] Repeated shots cannot damage an already destroyed barrel.
- [ ] Dedicated-server and two-client tests confirm no client can author damage or destruction.

## Explosive environment chain reactions

`RECONDestructibleAuthoring` now exposes a Chain Reaction Radius for kind 4 explosive barrels. When a barrel detonates, the server applies its radial damage to nearby players and destructible props. Nearby barrels inside the chain radius are marked destroyed and resolve their own blast in the same server simulation pass when encountered, allowing cascades through groups of barrels. Weak wall/door/window props inside the blast radius take the same distance-falloff damage and despawn when their health reaches zero.

Chain reactions are server-authoritative. Each barrel is marked destroyed before its blast is processed, preventing repeat detonation. The chain radius is independent of the blast damage radius; set it to zero to disable barrel-to-barrel chaining. Initial authoring default is 5 metres.

Current limitations: no line-of-sight occlusion for blast damage, no fire propagation, no persistent burning/fuel puddles, no debris physics, no blast impulse, and no dedicated chain-reaction sound/VFX. Prop damage uses the barrel's blast damage and radius. This system currently treats environmental blast eliminations as world damage rather than crediting the player who shot the first barrel.

### Validation checklist
- [ ] Two barrels inside the chain radius both detonate exactly once.
- [ ] A barrel outside chain radius but inside blast radius takes damage and can be destroyed by sufficient blast damage.
- [ ] Weak destructible props lose health by distance falloff and despawn at zero.
- [ ] Players receive armor-first blast damage and the EXPLOSIVE PROP HUD source.
- [ ] Multiple cascades do not double-apply damage or access already-destroyed entities.
- [ ] Dedicated-server and multi-client tests confirm replicated prop despawns and no client-authored explosions.

## Interactive doors and building entry

Source: RECONServerDoorInteractionSystem.cs, RECONDestructibleAuthoring.cs, RECONPlayerMovementSystems.cs, MobileInput.cs, MobileControlButton.cs, and RECONMobileHUDBuilder.cs.

Destructible kind 2 is also an interactive door. Configure Door Locked on the authoring component. An unlocked door can be toggled open/closed by the nearest player within 2.5 metres using K on keyboard or the DOOR mobile control. The server chooses the nearest eligible door, checks its lock state, toggles the replicated DoorOpen state, and rotates its LocalTransform by 90 degrees around its root pivot. All clients receive the Ghost transform/state update.

Locked doors reject interaction but can still be destroyed by weapon damage. Door opening is a direct state/rotation toggle in this prototype; there is no smooth animation, key/keycard inventory, lockpicking, sound cue, hinge-side selection, or access permission system. Place the door root pivot at the hinge and ensure its collider is on the same Ghost entity so the collider rotates with the door. Keep the door root's transform hierarchy simple; nested child collider entities are not rotated independently by this system.

### Editor setup
1. Add RECONDestructibleAuthoring to the door Ghost root and set Kind to 2.
2. Set Health and Door Locked as required.
3. Place the root pivot at the hinge edge; orient its closed forward axis consistently.
4. Add a baked Unity Physics collider to the same Ghost entity and register the prefab in the Ghost Collection.
5. Rebuild the mobile HUD prefab using RECON > UI > Create Mobile HUD to include the DOOR control.
6. Place doors in the shared multiplayer SubScene so the server and clients bake the same Ghost prefab.

### Validation checklist
- [ ] K and DOOR control toggle an unlocked door within 2.5 metres.
- [ ] Locked doors reject interaction and remain destructible by weapons.
- [ ] The door collider rotates with the Ghost root and no longer blocks the doorway when open.
- [ ] Multiple nearby doors select the nearest door deterministically enough for the test layout.
- [ ] Dedicated server and two-client tests confirm identical door state and transform.
- [ ] Android safe-area testing confirms the DOOR control does not overlap other controls.

## Window glass and structure break presentation

`RECONServerWeaponSystem` now leaves destroyed wall/door/window Ghosts alive for 0.65 seconds after lethal damage. The replicated `IsDestroyed` and `DestructionSequence` fields let each client play one local break effect before the server despawns the Ghost. The client presentation system does not decide damage or destruction; those remain server-authoritative.

`RECONWorldAudioEmitter` now exposes optional `Window Break Clip`, `Window Break VFX Prefab`, `Structure Break Clip`, and `Structure Break VFX Prefab` fields. Assign a glass-shatter sound and a particle prefab for windows. Assign a suitable concrete/wood/metal break sound and dust/debris-style particle prefab for walls and doors. Prefabs are instantiated locally at the replicated prop position and destroyed after the configured VFX lifetime.

Physical glass shards, persistent rubble, navmesh updates, structural collapse, and repair/building reset are not implemented. Effects are cosmetic and do not create networked debris or alter collision independently. The destroyed prop collider remains until the brief Ghost despawn completes; if this causes an undesirable delay in doorway/window traversal, tune the 0.65-second server presentation window after playtesting.

### Validation checklist
- [ ] A window reaches zero health and all clients receive one glass-break effect.
- [ ] A wall or door reaches zero health and plays the configured structure effect.
- [ ] A late-joining/relevancy-entering client does not repeatedly replay an already presented event.
- [ ] The server despawns the destroyed prop after the presentation window.
- [ ] Missing optional audio/VFX references do not break gameplay.
- [ ] Test with two clients and a dedicated server; confirm no client can author destruction.

## Keycards and secure loot rooms

Pickup kind **13** is a reusable access keycard. Set `Keycard Type` on `RECONLootItemAuthoring`: **1 = Blue**, **2 = Red**, **3 = Gold**. The keycard pickup must be a Ghost prefab registered in the Ghost Collection and included in the shared multiplayer loot table. A successful pickup sets the corresponding bit in the player's replicated `KeycardMask`; duplicate cards are rejected and remain in the world. Cards are retained for the match and are not consumed when opening doors.

To create a secure loot room:
1. Build the room with normal static level geometry and place its door at the entrance.
2. Add `RECONDestructibleAuthoring` to the replicated door Ghost root. Set Kind **2**, enable **Door Locked**, and set **Required Keycard** to 1 (Blue), 2 (Red), or 3 (Gold).
3. Put high-value loot spawn points inside the room, behind the locked door. Use a separate loot spawner/table for the room if you want a distinct rare-loot distribution. The normal server loot spawn system spawns the configured Ghost pickups; it does not need a separate room-unlock reward callback.
4. Add keycard Ghost prefabs to the shared loot table at a lower weight than ordinary supplies if they should be rare. Ensure each prefab's `RECONLootItemAuthoring` uses Kind Keycard and the intended card colour.
5. Keep the locked door and its room loot in the shared multiplayer Entities SubScene so server and clients bake the same Ghost prefabs and geometry.

During an active match, a living player within 2.5 metres can press **K** or tap **DOOR**. The server selects the nearest intact door. If it is locked, the server checks that same player's replicated keycard mask against the door's required card. A matching card unlocks and opens the door in the same interaction. A missing or incorrect card leaves it locked. Keycards are reusable and may open multiple doors of the matching colour. Unlocked doors can be toggled open/closed as before. Existing generic locked doors with no valid required keycard remain locked; set Required Keycard to 1–3 to make a locked door keycard-accessible.

The HUD displays carried BLUE, RED and GOLD keycards. The card inventory is replicated with player vitals; clients cannot submit a claimed card type or unlock result. The server validates the interaction, match state, player life state, range, door state and keycard requirement.

Current limitations: keycards are not dropped on elimination, traded, consumed, or persisted between matches. There is no keypad, lockpicking, access alarm, room-specific loot respawn, or automatic loot guarantee. The secure-room pattern is created by placing configured loot spawn points behind a keycard-locked door; choose the loot table weights and spawn-point layout in the editor.

### Validation checklist
- [ ] Blue, red and gold keycard Ghost pickups set the correct replicated inventory bits.
- [ ] Duplicate keycards do not get consumed twice.
- [ ] A blue card opens only blue doors; red and gold cards do not cross-unlock.
- [ ] A matching card unlocks and opens a door in one interaction; the card remains in inventory.
- [ ] A player without the correct card cannot unlock the door.
- [ ] Dead players and pre-match players cannot operate secure doors.
- [ ] Loot behind the door is spawned by the server and can be collected normally after entry.
- [ ] Dedicated-server and two-client tests confirm no client can forge a keycard or door state.

## Five-tier loot rarity and spawn economy

Every ECS pickup Ghost now carries a replicated rarity tier through `RECONLootItem.Rarity`. Set **Rarity** on `RECONLootItemAuthoring` for each prefab:

| Tier | Numeric value | Suggested role |
|---|---:|---|
| Common | 0 | Basic ammunition and routine supplies |
| Uncommon | 1 | Better supplies and entry-level attachments |
| Rare | 2 | Stronger weapons and useful attachments |
| Epic | 3 | High-impact equipment and premium attachments |
| Legendary | 4 | Scarce top-tier equipment and secure-room rewards |

The server loot spawner combines each prefab's existing **Loot Table Weight** with a tier multiplier on `RECONLootSpawnerAuthoring`. Default relative multipliers are Common **1.0**, Uncommon **0.55**, Rare **0.22**, Epic **0.08**, and Legendary **0.025**. These are relative weights, not guaranteed percentages; the actual probability also depends on the number and base weights of prefabs in each tier. Set a tier multiplier to zero to disable that tier in that spawner. Keep the total loot table broad enough that every spawn point has at least one eligible prefab.

### Suggested map economy

- Use separate `RECONLootSpawnerAuthoring` instances/tables for ordinary buildings, high-risk compounds and secure rooms, each with its own spawn points and tier multipliers.
- Ordinary buildings should be dominated by Common and Uncommon items. Rare should be occasional; Epic and Legendary should be scarce.
- Put Epic/Legendary weapon and attachment Ghosts behind Red/Gold keycard doors, and tune their room-specific table independently.
- Keep consumables, ammunition and deployables in the ordinary pool so a player can gear up without finding a premium weapon.
- Avoid treating rarity as a substitute for weapon balance: rarity currently changes spawn frequency only. It does not increase damage, magazine size, armor, healing, attachment strength or weapon stats.

The same rarity data is Ghost-replicated with the pickup. Existing pickup validation and inventory caps remain unchanged. This milestone does not yet add a shop, currency, buyback/selling, or guaranteed rarity pity system. Supply drops use a separate server-authoritative reward table so ordinary map loot remains predictable and balanced.

### Rarity validation checklist

- [ ] Each pickup prefab has the intended Rarity value baked into its Ghost.
- [ ] A Common pickup can spawn when Common weight is positive.
- [ ] Setting a tier multiplier to zero prevents that tier from spawning from that table.
- [ ] Increasing a tier multiplier increases its relative selection chance without changing the base prefab weight.
- [ ] A zero/invalid tier weight cannot cause a missing-prefab spawn.
- [ ] Separate ordinary and secure-room tables produce their configured rarity distributions.
- [ ] Two-client and dedicated-server tests confirm that only the server chooses and instantiates loot.
- [ ] Unity compilation, Ghost baking and Android presentation tests pass.


## Aircraft flyover and parachute delivery

The server-authoritative supply drop now uses three replicated Ghost prefabs: the crate, the aircraft and the parachute canopy. Configure all three on `RECONSupplyDropAuthoring` in the shared multiplayer Entities SubScene.

### Prefab setup

- **Aircraft:** Add Ghost Authoring Component, configure as a replicated non-owned Ghost, add `RECONSupplyAircraftGhostAuthoring`, and register it in the Ghost Collection. Orient the aircraft mesh nose along local +Z so it faces the configured flyover direction.
- **Crate:** Keep Ghost Authoring Component and `RECONSupplyDropGhostAuthoring` on the crate root, and register it in the Ghost Collection.
- **Parachute:** Add Ghost Authoring Component, configure as a replicated non-owned Ghost, add `RECONSupplyParachuteGhostAuthoring`, and register it in the Ghost Collection. Use a canopy mesh with suspension lines; the server positions the canopy four metres above its linked crate.
- Assign all three prefabs to `RECONSupplyDropAuthoring`, together with premium reward Ghost prefabs and map landing points.

### Flyover and descent defaults

| Setting | Default |
|---|---:|
| Aircraft lead distance before landing point | 350 m |
| Aircraft exit distance after release | 350 m |
| Aircraft speed | 55 m/s |
| Spawn altitude | 100 m |
| Free-fall speed | 18 m/s |
| Parachute deployment height | 75 m above landing point |
| Parachute descent speed | 8 m/s |

The configured flyover direction is normalized and kept horizontal. The aircraft crosses the landing point, releases the crate overhead, then continues beyond the target before despawning. The crate free-falls until it reaches the parachute deployment height. The server spawns the canopy Ghost, then moves it above the crate until the crate lands; the canopy is then despawned. Crate state, aircraft movement, canopy movement and reward spawning are server-authoritative and replicated to clients.

### Validation checklist

- [ ] Aircraft, crate and parachute Ghosts bake in the shared multiplayer SubScene.
- [ ] Aircraft travels along the configured direction, crosses the landing point and despawns after the exit distance.
- [ ] Crate releases at the landing point's horizontal coordinates and configured altitude.
- [ ] Parachute deploys at the configured height and follows the crate.
- [ ] Canopy despawns after the crate lands.
- [ ] Clients observe consistent aircraft, crate and canopy transforms.
- [ ] Dedicated-server and two-client tests confirm clients cannot spawn or redirect supply drops.
- [ ] Unity compilation, Ghost baking, and Android rendering tests pass.

Aircraft engine audio, smoke beacon, crate-opening interaction, minimap icon, team lock and supply-drop contest rules remain future work.


## Supply-drop smoke beacon, aircraft audio and minimap marker

The client presentation layer now adds three local cues without changing server authority:

- **Aircraft audio:** When a client first observes a supply aircraft Ghost, it plays the configured 3D flyover audio cue at the aircraft's position. Set a suitable aircraft engine/flyover clip and tune the audio distance on `RECONWorldAudioEmitter`. The default audible range is 900 metres. The clip is a one-shot pass-by cue, not a continuously attached engine loop.
- **Landing beacon:** When a replicated crate first reaches its landed state, the client spawns the configured smoke beacon VFX at the crate position. Assign a looping particle-system prefab to **Supply Beacon VFX Prefab** on `RECONWorldAudioEmitter`. The default local lifetime is 90 seconds; tune the prefab's emission, colour, size and particle lifetime to match the map's visibility and performance budget.
- **Minimap marker:** The top-right minimap now plots the nearest replicated supply crate using its world X/Z coordinates and the configured map centre/size. The marker is orange-red while inbound and amber after landing. The existing HUD bearing/distance text remains available when the crate is outside the minimap bounds.

### Scene setup and map calibration

1. Ensure each client gameplay scene has one `RECONWorldAudioEmitter`.
2. Assign **Supply Aircraft Flyover Clip** and **Supply Beacon VFX Prefab**. Missing optional references safely skip that presentation.
3. Set **Supply Beacon Lifetime** to the desired duration. The beacon is cosmetic and local to each client; it is not a damage volume or authoritative smoke grenade.
4. On `RECONNavigationHUD`, set **Map World Center** and **Map World Size** to match the actual level texture/world bounds. The marker uses the same X/Z-to-map conversion as the player and safe-zone ring.
5. Keep the crate Ghost relevant to clients who should see the beacon and map marker. The snapshot selects the nearest replicated crate.

The aircraft cue and beacon are each presented once per locally observed Ghost. A client joining while a crate is already landed can still create the beacon from the replicated landed state. This milestone does not add a continuous moving aircraft engine loop, minimap aircraft icon before crate release, world-space smoke replication as a gameplay obstruction, beacon damage, or squad-aware contest rules.

### Validation checklist

- [ ] A client hears one aircraft flyover cue when the aircraft Ghost first becomes relevant.
- [ ] Aircraft audio attenuates over the configured long distance and does not use the short-range combat pool.
- [ ] A crate landing creates one smoke beacon on each observing client.
- [ ] A late-joining client sees the landed crate beacon without replaying the aircraft cue if the aircraft is already gone.
- [ ] The minimap marker tracks the nearest crate at the correct X/Z location.
- [ ] The marker changes colour after landing and hides when outside the configured map bounds.
- [ ] The existing player marker, compass and safe-zone ring continue to work.
- [ ] Unity compilation, Ghost replication, audio attenuation, VFX lifetime and Android frame-time tests pass.


## Contested supply crate interaction

Premium rewards are no longer released automatically when the crate lands. The crate must be opened by a living player during an active match.

### Player interaction

- **Keyboard:** press `B` while within 3.5 metres of a landed, unopened supply crate.
- **Android:** use the contextual **OPEN CRATE** button, which appears when the local player is close enough.
- Opening takes **6 uninterrupted seconds**.
- The player must remain within 3.5 metres, stay essentially stationary, and not fire.
- Taking damage, moving away, firing, dying or the match leaving the active state cancels the attempt and resets progress.
- The server owns the opener reference, start position, start time and damage-sequence baseline. Clients only receive replicated opening state and progress.

### Contest rules

A second player who interacts with a crate while another player is opening it contests the objective. The server cancels the current attempt, resets progress and applies a two-second contest lock before another attempt can begin. This creates an opportunity to interrupt an exposed opener; damage and combat remain the main way to pressure an opponent who is already holding the interaction.

The current contest check is player-versus-player and does not yet distinguish squadmates from enemies. Squad-aware access rules can be added when authoritative squad membership is available to the gameplay Ghosts.

### Reward release

Only after the server marks the crate opened does the existing supply-drop system instantiate its configured Epic/Legendary reward pickups. The crate cannot release its reward set twice. Rewards remain normal server-spawned loot Ghosts and are collected through the existing server pickup system; clients cannot choose reward prefabs or contents.

### Validation checklist

- [ ] A crate cannot be opened before landing or after it has already opened.
- [ ] Only living players in an active match can start an opening.
- [ ] Opening takes six seconds and replicates progress.
- [ ] Movement, firing, damage, elimination, leaving range or match completion interrupts the opener.
- [ ] A second player's interaction cancels the current attempt and applies the contest lock.
- [ ] Rewards do not spawn on landing; they spawn once after server-confirmed opening.
- [ ] Android contextual button appears only in interaction range.
- [ ] Dedicated-server tests confirm no client can mark a crate opened or select its rewards.
- [ ] Test with two clients, including simultaneous interaction requests and opener disconnect.
- [ ] Unity compilation, Ghost baking, multiplayer replication and Android HUD tests pass.

Known limitation: there is no squad-aware interaction ownership yet, and the opener is not automatically locked into an animation. The player must remain stationary by gameplay validation; a dedicated opening animation can be connected later.


## Supply crate opening, contest and reward presentation

The client presentation system now reacts to the replicated crate state without taking part in opening validation or reward selection.

Configure these optional fields on the scene's `RECONWorldAudioEmitter`:

- **Supply Crate Opening Clip:** short latch/metal mechanism sound when a crate enters the opening state.
- **Supply Crate Opening Animation Prefab:** local animated lid/hinge overlay aligned to the crate pivot. Use an animation that plays once and has no gameplay collider or network authority. The effect is spawned once when opening begins and cleaned up after the configured lifetime.
- **Supply Crate Contested Clip / VFX:** warning cue and local visual pulse when the server marks the crate contested.
- **Supply Crate Opened Clip / Reveal VFX:** reward reveal cue and optional burst when the replicated `IsOpened` state becomes true.

The presentation system keeps local one-shot guards on each observed crate Ghost. The opening cue can play again after a cancelled attempt is restarted; the contest cue can play again after the contested state clears and is raised again. The reveal cue plays once per locally observed crate. Missing clips or prefabs are safely ignored.

The opening animation prefab is a cosmetic overlay, not a networked lid transform. For a fully articulated lid that remains open, create a dedicated crate visual prefab/animation controller and connect its open state to the Ghost presentation layer in a later visual-integration pass. Keep the authoritative crate collider and reward spawning on the server.

### Validation checklist

- [ ] Opening audio and lid animation play once when a crate begins opening.
- [ ] Cancelling and restarting an opening plays the opening cue again.
- [ ] A contest produces one warning cue/VFX per contested event.
- [ ] Successful opening plays one reveal cue/VFX after replicated `IsOpened`.
- [ ] Late joiners do not replay opening/reveal history as new events where the Ghost is first observed already in that state.
- [ ] Missing optional audio/VFX assets do not throw errors or affect rewards.
- [ ] Effects are local-only and have no gameplay collider or network authority.
- [ ] Android performance and spatial audio are tested with multiple nearby crates.


## Squad-aware supply crate opening and reward protection

The supply crate now replicates the opener's network ID and squad ID. The server reads both from the player Ghost; clients cannot claim a squad or opener identity in the interaction request.

### Squad membership integration

`RECONSquadMembership` is a replicated player component with a server-assigned `SquadId`. The current player-spawn foundation initializes each player to a unique solo squad using its network ID. This is deliberately fail-closed: until authenticated party membership is passed into the match server, players are treated as separate squads rather than accidentally sharing loot access.

When the party/match backend is connected, it must assign the same non-zero squad ID to every member of the validated party before match start. Never accept a client-supplied arbitrary squad ID. The backend should validate party membership and host authority, then provide the mapping to the dedicated server.

### Opening and reward protection

- The replicated crate exposes `OpeningPlayerNetworkId` and `OpeningSquadId` while an opening is in progress, allowing the HUD/presentation layer to identify the opener without exposing unrelated player identity during ordinary damage.
- On successful opening, the server records the opener's squad as `RewardSquadId`.
- Spawned premium reward Ghosts carry `ExclusiveSquadId` and `ExclusiveUntil`.
- For the first **30 seconds** after opening, only members of the opener's squad can collect those rewards.
- After the protection window expires, any living player may collect remaining rewards.
- The pickup system checks the restriction both while choosing the nearest pickup and immediately before applying it. A blocked pickup is not consumed.

The protection is squad-based, not individual ownership. If the opener is eliminated after the crate opens, surviving squadmates can still collect the protected rewards.

### Important integration limitation

The current standalone ECS spawn path assigns unique solo squad IDs because authenticated party-to-match squad mapping is not yet wired into the player Ghost spawn RPC. Therefore the 30-second protection currently behaves as opener-only in standalone testing. It becomes shared with teammates once the trusted backend assigns a common squad ID to party members. Do not present squad sharing as production-ready until that integration is complete.

### Validation checklist

- [ ] Every spawned player receives a non-zero server-assigned SquadId.
- [ ] Standalone players receive unique IDs and cannot access another player's protected crate rewards.
- [ ] Backend-assigned party members receive the same SquadId before match start.
- [ ] A party member can collect protected rewards after the opener is eliminated.
- [ ] An enemy cannot collect protected rewards during the 30-second window.
- [ ] Any player can collect remaining rewards after the protection expires.
- [ ] A client cannot alter its own SquadId or a reward's exclusive fields.
- [ ] Dedicated-server, party matchmaking, Ghost replication and two-squad tests pass.
