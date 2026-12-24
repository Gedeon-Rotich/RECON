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

                    commandBuffer.AddComponent<NetworkStreamInGame>(connection);

                    var player = commandBuffer.Instantiate(prefab);
                    commandBuffer.SetComponent(player, new GhostOwner
                    {
                        NetworkId = networkId
                    });
                    // Until authenticated party-to-match squad assignment is wired in,
                    // each player starts in a unique solo squad. Backend can replace this
                    // with the shared party squad ID before match start.
                    commandBuffer.AddComponent(player, new RECONSquadMembership
                    {
                        SquadId = networkId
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

                // Repeated or stale requests are discarded; they never create a second player.
                commandBuffer.DestroyEntity(requestEntity);
            }

            commandBuffer.Playback(state.EntityManager);
            commandBuffer.Dispose();
        }
    }
}
