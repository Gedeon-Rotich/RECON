# RECON Vehicle Ghost Foundation

Status: vehicle root authoring and a compact replicated gameplay-state contract are committed. This is the first ECS/Netcode bridge for the MonoBehaviour vehicle audio presentation controller. It does not yet implement vehicle driving, physics authority, damage calculation, horn input validation, vehicle spawning, or a client presentation adapter.

## Source

- `Assets/RECON/Entities/RECONVehicleComponents.cs`: vehicle tag and server-authored replicated state.
- `Assets/RECON/Entities/RECONVehicleGhostAuthoring.cs`: Baker that adds the tag and state to a vehicle Ghost prefab root.
- `Assets/RECON/Entities/RECONVehicleGhostVariants.cs`: registers the state Ghost variant.
- `Assets/Scripts/RECON/RECONVehicleAudioController.cs`: existing local audio presenter; its `ApplyReplicatedAudioState` method is the intended presentation target.

## Replicated fields

| Field | Meaning | Authority |
|---|---|---|
| `NormalizedDamage` | Clamped 0–1 vehicle damage level | Dedicated server |
| `IsTyrePunctured` | Current puncture state | Dedicated server |
| `IsDestroyed` | Terminal destruction state | Dedicated server |
| `HornSequence` | Monotonically incremented accepted horn-event counter | Dedicated server |
| `HornDurationSeconds` | Audible duration for the latest accepted horn event | Dedicated server |

The horn sequence is event-like: clients compare it with the previous snapshot and must not replay the same sequence. Damage, puncture and destruction are state-like and may be reapplied safely. The server must clamp damage and horn duration and must never accept a client-supplied sequence or damage value.

## Vehicle prefab setup

1. Create the vehicle prefab with its visual hierarchy and physics root.
2. Add `RECONVehicleGhostAuthoring` and Netcode's **Ghost Authoring Component** to the root entity GameObject.
3. Configure the Ghost as a server-owned interpolated Ghost for remote clients. Do not enable owner prediction until a validated driver-ownership and prediction model exists.
4. Ensure the prefab's transform/physics representation is suitable for the project's chosen vehicle simulation. The Ghost transform configuration must replicate the root transform.
5. Register the prefab in the project's Ghost Collection and ensure the collection is available to client and server worlds.
6. Bake the prefab and inspect the generated Ghost schema for all five state fields.

## Required next integration

- Implement a server-owned vehicle simulation and a validated driver-to-vehicle association.
- Accept horn requests only from the current authorized driver, enforce a server cooldown, and increment `HornSequence` on accepted press events.
- Calculate collision damage and tyre punctures from server physics contacts; clients must never report impact damage.
- Add a client presentation system that observes Ghost snapshots and calls `RECONVehicleAudioController.ApplyReplicatedAudioState` on the matching visual instance.
- Handle late join and first-snapshot baselines so a vehicle already destroyed does not replay old one-shot audio.
- Add server vehicle spawn/despawn lifecycle and cleanup of driver associations.

## Validation status

Source only. Unity compilation, source-generated Ghost serialization, Ghost baking, prefab registration, transform replication, dedicated-server execution, client presentation and multiplayer tests are pending. Do not treat the presence of these components as proof that vehicles are currently networked in a running build.

## Server-validated horn request milestone

`RECONPlayerInput.VehicleHorn` is a one-shot request. The request carries no target vehicle, driver identity, event sequence or duration. The server resolves the vehicle only through the server-maintained `RECONVehicleDriverLink`, checks the vehicle seat's `DriverNetworkId` against the requesting player's `GhostOwner.NetworkId`, requires an active match and living player, rejects destroyed vehicles, and applies a server-side cooldown. Only then does it increment the replicated horn sequence and set the fixed audible duration.

The vehicle authoring Baker adds an initially empty `RECONVehicleDriverSeat`. A future authoritative seat-entry/exit system must set and clear both the vehicle seat's driver ID and the player's `RECONVehicleDriverLink` atomically. Until that exists, horn requests are intentionally rejected because no player is authorized to drive a vehicle. The current system does not implement seat entry, vehicle movement, or audio presentation.
