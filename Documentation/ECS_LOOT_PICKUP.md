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
