using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>Client request to spawn after Netcode has approved the connection.</summary>
    public struct RECONGoInGameRequest : IRpcCommand { }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ThinClientSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [CreateAfter(typeof(RpcSystem))]
    public partial struct RECONGoInGameClientSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RECONPlayerSpawner>();

        public void OnUpdate(ref SystemState state)
        {
            var commandBuffer = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (_, connection) in SystemAPI.Query<RefRO<NetworkId>>()
                         .WithEntityAccess().WithNone<NetworkStreamInGame>())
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

    /// <summary>
    /// Spawns only connections carrying the server-created identity component added by the
    /// approval system. No NetworkId-to-roster guess or development fallback is accepted.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [CreateAfter(typeof(RpcSystem))]
    public partial struct RECONGoInGameServerSystem : ISystem
    {
        private ComponentLookup<NetworkId> networkIdLookup;
        private ComponentLookup<RECONApprovedConnection> approvedLookup;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RECONPlayerSpawner>();
            networkIdLookup = state.GetComponentLookup<NetworkId>(true);
            approvedLookup = state.GetComponentLookup<RECONApprovedConnection>(true);
        }

        public void OnUpdate(ref SystemState state)
        {
            var prefab = SystemAPI.GetSingleton<RECONPlayerSpawner>().PlayerPrefab;
            if (prefab == Entity.Null || !state.EntityManager.Exists(prefab)) return;

            networkIdLookup.Update(ref state);
            approvedLookup.Update(ref state);
            var commandBuffer = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (receiveRequest, requestEntity) in SystemAPI
                         .Query<RefRO<ReceiveRpcCommandRequest>>()
                         .WithAll<RECONGoInGameRequest>().WithEntityAccess())
            {
                var connection = receiveRequest.ValueRO.SourceConnection;
                if (!state.EntityManager.Exists(connection) ||
                    !networkIdLookup.HasComponent(connection) ||
                    state.EntityManager.HasComponent<NetworkStreamInGame>(connection))
                {
                    commandBuffer.DestroyEntity(requestEntity);
                    continue;
                }

                if (!approvedLookup.HasComponent(connection))
                {
                    commandBuffer.AddComponent<NetworkStreamRequestDisconnect>(connection);
                    commandBuffer.DestroyEntity(requestEntity);
                    continue;
                }

                var networkId = networkIdLookup[connection].Value;
                var approved = approvedLookup[connection];
                if (approved.SquadId <= 0 || approved.UnityPlayerId.Length == 0)
                {
                    commandBuffer.AddComponent<NetworkStreamRequestDisconnect>(connection);
                    commandBuffer.DestroyEntity(requestEntity);
                    continue;
                }

                commandBuffer.AddComponent<NetworkStreamInGame>(connection);
                var player = commandBuffer.Instantiate(prefab);
                commandBuffer.SetComponent(player, new GhostOwner { NetworkId = networkId });
                commandBuffer.AddComponent(player, new RECONSquadMembership { SquadId = approved.SquadId });

                var column = networkId % 10;
                var row = networkId / 10;
                commandBuffer.SetComponent(player, LocalTransform.FromPosition(new float3(column * 3f, 1f, row * 3f)));
                commandBuffer.AppendToBuffer(connection, new LinkedEntityGroup { Value = player });

                if (SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out var roster))
                {
                    for (int i = 0; i < roster.Length; i++)
                    {
                        var entry = roster[i];
                        if (!entry.UnityPlayerId.Equals(approved.UnityPlayerId)) continue;
                        entry.NetworkId = networkId;
                        entry.ReconnectExpiresAtUnixSeconds = 0;
                        roster[i] = entry;
                        break;
                    }
                }

                commandBuffer.RemoveComponent<RECONApprovedConnection>(connection);
                commandBuffer.DestroyEntity(requestEntity);
            }

            commandBuffer.Playback(state.EntityManager);
            commandBuffer.Dispose();
        }
    }
}
