# RECON ECS Player Ghost Foundation

Status: First ECS player authoring, prefab reference, and server-side spawn request systems are committed. Unity import, code generation, compilation, Ghost baking, and multiplayer runtime tests are still pending.

## Files

- `Assets/RECON/Entities/RECONPlayerComponents.cs`: player tag, replicated health/armor data, and authoring Baker.
- `Assets/RECON/Entities/RECONPlayerSpawnerAuthoring.cs`: bakes the player Ghost prefab reference into a spawner singleton.
- `Assets/RECON/Entities/RECONPlayerSpawnSystems.cs`: client sends a Go-In-Game RPC; server validates the connection and creates one owned player Ghost.

## How the first spawn works

1. Netcode for Entities creates client/server worlds using its default bootstrap.
2. Once a client connection has a `NetworkId`, the client sends `RECONGoInGameRequest`.
3. The server checks that the source connection still exists, has a `NetworkId`, and is not already marked `NetworkStreamInGame`.
4. The server instantiates the configured player Ghost prefab, assigns `GhostOwner.NetworkId`, gives it a temporary staging position, and marks the connection in-game.
5. The server attaches the spawned Ghost to the connection's `LinkedEntityGroup`, so it is cleaned up with the connection.
6. Duplicate or stale requests are discarded. A client never directly instantiates its own authoritative player.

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
- This first pass verifies the live connection and prevents duplicate spawns; it does not yet validate a Matchmaker allocation roster, account identity, party membership, ban status, or server-issued join token.
- `NetworkId` is a temporary connection identifier, not a persistent player account ID. Never use it for saved progression or identity.
- Health and armor are replicated fields, but no damage system has been migrated yet. Only server systems should modify them.
- The current spawn location is a deterministic test grid, not a production spawn algorithm.
- This foundation is not yet connected to the existing lobby's Edgegap/Matchmaker assignment flow.
- The client-side system currently sends the first in-game request after a network connection has a `NetworkId`; production will gate this on successful server allocation-ticket validation and match readiness.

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
- [ ] Dedicated Server build works without client-only presentation components.

## References

- Unity Netcode for Entities client/server worlds: https://docs.unity.cn/Packages/com.unity.netcode@latest/manual/client-server-worlds.html
- Unity Multiplayer Services with Netcode for Entities (Ghost authoring, spawner and Go-In-Game RPC flow): https://docs.unity.com/en-us/mps-sdk/build-with-netcode-for-entities
- Unity Netcode 7.0 namespace and API migration notes: https://discussions.unity.com/t/unity-netcode-announcements/1736319
