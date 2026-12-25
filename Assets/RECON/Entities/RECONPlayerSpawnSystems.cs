using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>Client request to enter the match. The server creates the player Ghost.</summary>
    public struct RECONGoInGameRequest : IRpcCommand { }

    /// <summary>
    /// The client sends one request after receiving a NetworkId. The server independently
    /// applies admission before enabling its side of the connection or spawning a Ghost.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ThinClientSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [CreateAfter(typeof(RpcSystem))]
    public partial struct RECONGoInGameClientSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RECONPlayerSpawner>();

        public void OnUpdate(ref SystemState state)
        {
            var commandBuffer = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (networkId, connection) in SystemAPI.Query<RefRO<NetworkId>>().WithEntityAccess().WithNone<NetworkStreamInGame>())
            {
                var request = commandBuffer.CreateEntity();
                commandBuffer.AddComponent<RECONGoInGameRequest>(request);
                commandBuffer.AddComponent(request, new SendRpcCommandRequest { TargetConnection = connection });
                commandBuffer.AddComponent<NetworkStreamInGame>(connection);
            }
            commandBuffer.Playback(state.EntityManager);
            commandBuffer.Dispose();
        }
    }

    /// <summary>Admits and spawns authorized connections; rejected connections are disconnected.</summary>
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
            if (prefab == Entity.Null || !state.EntityManager.Exists(prefab)) return;
            networkIdLookup.Update(ref state);
            var commandBuffer = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (receiveRequest, requestEntity) in SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>>().WithAll<RECONGoInGameRequest>().WithEntityAccess())
            {
                var connection = receiveRequest.ValueRO.SourceConnection;
                if (state.EntityManager.Exists(connection) && networkIdLookup.HasComponent(connection) && !state.EntityManager.HasComponent<NetworkStreamInGame>(connection))
                {
                    var networkId = networkIdLookup[connection].Value;
                    int assignedSquadId = networkId;
                    bool admitted = true;
                    // This server-owned roster must be populated by a trusted allocation adapter
                    // after validating authenticated Unity player identity. Clients cannot write it.
                    if (SystemAPI.TryGetSingleton<RECONMatchAdmissionConfig>(out var admissionConfig) && admissionConfig.RequireAdmissionRoster)
                    {
                        admitted = false;
                        if (SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out var admissionEntries))
                        {
                            for (int i = 0; i < admissionEntries.Length; i++)
                            {
                                var entry = admissionEntries[i];
                                if (entry.NetworkId != networkId) continue;
                                admitted = entry.IsAdmitted && entry.SquadId > 0;
                                if (admitted) assignedSquadId = entry.SquadId;
                                break;
                            }
                        }
                    }
                    if (admitted)
                    {
                        commandBuffer.AddComponent<NetworkStreamInGame>(connection);
                        var player = commandBuffer.Instantiate(prefab);
                        commandBuffer.SetComponent(player, new GhostOwner { NetworkId = networkId });
                        commandBuffer.AddComponent(player, new RECONSquadMembership { SquadId = assignedSquadId });
                        var column = networkId % 10;
                        var row = networkId / 10;
                        commandBuffer.SetComponent(player, LocalTransform.FromPosition(new float3(column * 3f, 1f, row * 3f)));
                        commandBuffer.AppendToBuffer(connection, new LinkedEntityGroup { Value = player });
                    }
                    else
                    {
                        // Fail closed: no InGame state and no Ghost; Netcode closes this transport connection.
                        commandBuffer.AddComponent<NetworkStreamRequestDisconnect>(connection);
                    }
                }
                commandBuffer.DestroyEntity(requestEntity);
            }
            commandBuffer.Playback(state.EntityManager);
            commandBuffer.Dispose();
        }
    }
}
