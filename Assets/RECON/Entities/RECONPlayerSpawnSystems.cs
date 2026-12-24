using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Client request to enter the match. The server, not the client, creates the player Ghost.
    /// </summary>
    public struct RECONGoInGameRequest : IRpcCommand
    {
    }

    /// <summary>
    /// Once a client has a NetworkId, request entry into the simulation exactly once.
    /// The client marks its connection InGame so it does not send duplicate requests.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ThinClientSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [CreateAfter(typeof(RpcSystem))]
    public partial struct RECONGoInGameClientSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RECONPlayerSpawner>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var commandBuffer = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (networkId, connection) in
                     SystemAPI.Query<RefRO<NetworkId>>()
                         .WithEntityAccess()
                         .WithNone<NetworkStreamInGame>())
            {
                var request = commandBuffer.CreateEntity();
                commandBuffer.AddComponent<RECONGoInGameRequest>(request);
                commandBuffer.AddComponent(request, new SendRpcCommandRequest
                {
                    TargetConnection = connection
                });

                commandBuffer.AddComponent<NetworkStreamInGame>(connection);
            }

            commandBuffer.Playback(state.EntityManager);
            commandBuffer.Dispose();
        }
    }

    /// <summary>
    /// Validates the requesting connection exists, marks it InGame and spawns its owned Ghost.
    /// This is the only system in this foundation that instantiates a player.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [CreateAfter(typeof(RpcSystem))]
    public partial struct RECONGoInGameServerSystem : ISystem
    {
        private ComponentLookup<NetworkId> networkIdLookup;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RECONPlayerSpawner>();
            networkIdLookup = state.GetComponentLookup<NetworkId>(true);
        }

        public void OnUpdate(ref SystemState state)
        {
            var prefab = SystemAPI.GetSingleton<RECONPlayerSpawner>().PlayerPrefab;
            if (prefab == Entity.Null || !state.EntityManager.Exists(prefab))
                return;

            networkIdLookup.Update(ref state);
            var commandBuffer = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (receiveRequest, requestEntity) in
                     SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>>()
                         .WithAll<RECONGoInGameRequest>()
                         .WithEntityAccess())
            {
                var connection = receiveRequest.ValueRO.SourceConnection;

                if (state.EntityManager.Exists(connection) &&
                    networkIdLookup.HasComponent(connection) &&
                    !state.EntityManager.HasComponent<NetworkStreamInGame>(connection))
                {
                    var networkId = networkIdLookup[connection].Value;
                    int assignedSquadId = networkId;
                    bool admitted = true;

                    // In production, a trusted allocation adapter populates this server-only
                    // roster after validating the authenticated Unity player identity against
                    // the signed match allocation payload. Clients cannot write this buffer.
                    if (SystemAPI.TryGetSingleton<RECONMatchAdmissionConfig>(out var admissionConfig) &&
                        admissionConfig.RequireAdmissionRoster)
                    {
                        admitted = false;
                        if (SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out var admissionEntries))
                        {
                            for (int i = 0; i < admissionEntries.Length; i++)
                            {
                                var entry = admissionEntries[i];
                                if (entry.NetworkId != networkId)
                                    continue;
                                admitted = entry.IsAdmitted && entry.SquadId > 0;
                                if (admitted)
                                    assignedSquadId = entry.SquadId;
                                break;
                            }
                        }
                    }

                    if (admitted)
                    {
                        commandBuffer.AddComponent<NetworkStreamInGame>(connection);

                        var player = commandBuffer.Instantiate(prefab);
                        commandBuffer.SetComponent(player, new GhostOwner
                        {
                            NetworkId = networkId
                        });
                        commandBuffer.AddComponent(player, new RECONSquadMembership
                        {
                            SquadId = assignedSquadId
                        });

                        // Deterministic temporary staging positions prevent all test players overlapping.
                        var column = networkId % 10;
                        var row = networkId / 10;
                        commandBuffer.SetComponent(player, LocalTransform.FromPosition(
                            new float3(column * 3f, 1f, row * 3f)));

                        // Destroy the spawned player automatically when its owning connection is removed.
                        commandBuffer.AppendToBuffer(connection, new LinkedEntityGroup
                        {
                            Value = player
                        });
                    }
                    else
                    {
                        // Fail closed: an unlisted connection is not admitted to a production match.
                        // The transport adapter should disconnect it and log the allocation mismatch.
                    }
                }

                // Repeated, stale, or unadmitted requests are discarded; they never create a second player.
                commandBuffer.DestroyEntity(requestEntity);
            }

            commandBuffer.Playback(state.EntityManager);
            commandBuffer.Dispose();
        }
    }
}
