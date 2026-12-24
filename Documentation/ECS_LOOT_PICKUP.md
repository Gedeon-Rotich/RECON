# ECS Loot Pickup

Status: Initial server-authoritative pickup path committed. Unity import, Ghost baking, compilation, multiplayer replication and Android tests remain pending.

## Implemented
- Keyboard E and the existing mobile Pickup button produce a Netcode InputEvent on the player Ghost.
- RECONLootItemAuthoring bakes pickup kind, amount and allowed pickup radius.
- RECONServerLootPickupSystem runs on the server and accepts requests only during an active match from living players.
- The server chooses the nearest item within its configured radius and applies health, armor or ammunition within capacity limits.
- A pickup is consumed only when it changes player state. The server destroys the loot entity so Netcode replicates its despawn and prevents duplicate collection.

## Pickup kinds
| Kind | Value | Effect |
|---|---:|---|
| Health | 0 | Restores health up to MaxHealth |
| Armor | 1 | Restores armor up to MaxArmor |
| Ammunition | 2 | Adds starter-weapon reserve ammo |

Weapon pickups are intentionally deferred. The ECS player currently has one starter weapon profile, not a replicated multi-slot inventory.

## Unity Editor setup
1. Create visible pickup prefabs with appropriate colliders.
2. Add RECONLootItemAuthoring to each prefab and choose its kind, amount and pickup radius.
3. Add Ghost Authoring Component to the same root and configure it as a replicated, non-owned Ghost.
4. Register each pickup prefab in the Netcode Ghost collection.
5. Ensure the server spawns pickup Ghosts into the gameplay world. Do not use the legacy LootSpawner for multiplayer; it uses local Instantiate.
6. Keep the existing mobile Pickup control in the HUD. Active Input Handling should remain Both for keyboard testing.

The system processes loot entities present in the server ECS world. A server-side deterministic loot-table/spawn-point system is still required; this commit does not instantiate pickup Ghosts or convert the legacy LootSpawner.

## Security and limitations
- Clients submit only a pickup request, not an entity ID, reward amount or player position.
- The server checks match state, alive state, distance, reward capacity and item existence.
- This first pass uses a simple 3D distance check; line-of-sight, cooldowns, interaction prioritization and anti-cheat telemetry are not included.
- Ammunition targets the single starter weapon reserve and has a temporary 300-round cap.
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
