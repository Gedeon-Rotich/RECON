using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    public struct RECONGoInGameRequest : IRpcCommand { }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ThinClientSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [CreateAfter(typeof(RpcSystem))]
    public partial struct RECONGoInGameClientSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RECONPlayerSpawner>();
        public void OnUpdate(ref SystemState state)
        {
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (_, connection) in SystemAPI.Query<RefRO<NetworkId>>().WithEntityAccess().WithNone<NetworkStreamInGame>())
            {
                var request = ecb.CreateEntity();
                ecb.AddComponent<RECONGoInGameRequest>(request);
                ecb.AddComponent(request, new SendRpcCommandRequest { TargetConnection = connection });
                ecb.AddComponent<NetworkStreamInGame>(connection);
            }
            ecb.Playback(state.EntityManager); ecb.Dispose();
        }
    }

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
            networkIdLookup.Update(ref state); approvedLookup.Update(ref state);
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (receive, requestEntity) in SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>>().WithAll<RECONGoInGameRequest>().WithEntityAccess())
            {
                var connection = receive.ValueRO.SourceConnection;
                if (!state.EntityManager.Exists(connection) || !networkIdLookup.HasComponent(connection) ||
                    state.EntityManager.HasComponent<NetworkStreamInGame>(connection))
                { ecb.DestroyEntity(requestEntity); continue; }
                if (!approvedLookup.HasComponent(connection))
                { ecb.AddComponent<NetworkStreamRequestDisconnect>(connection); ecb.DestroyEntity(requestEntity); continue; }
                var networkId = networkIdLookup[connection].Value;
                var approved = approvedLookup[connection];
                if (approved.SquadId <= 0 || approved.UnityPlayerId.Length == 0)
                { ecb.AddComponent<NetworkStreamRequestDisconnect>(connection); ecb.DestroyEntity(requestEntity); continue; }

                ecb.AddComponent<NetworkStreamInGame>(connection);
                var player = ecb.Instantiate(prefab);
                ecb.SetComponent(player, new GhostOwner { NetworkId = networkId });
                ecb.AddComponent(player, new RECONSquadMembership { SquadId = approved.SquadId });
                if (approved.RestoreRecovery)
                {
                    var recovery = approved.RecoverySnapshot;
                    recovery.Vitals.IsHealing = false;
                    recovery.Vitals.HealProgress = 0f;
                    recovery.Vitals.HealItemKind = 0;
                    recovery.Vitals.HealEndTime = 0f;
                    recovery.Vitals.HealStartDamageSequence = 0;
                    recovery.Vitals.FlashRemaining = 0f;
                    recovery.WeaponState.IsReloading = false;
                    recovery.WeaponState.IsAiming = false;
                    recovery.WeaponState.RecoilPitch = 0f;
                    recovery.WeaponState.RecoilYaw = 0f;
                    recovery.WeaponState.LastShotTime = 0f;
                    recovery.WeaponState.NextAllowedShotTime = 0f;
                    recovery.WeaponState.ReloadEndTime = 0f;
                    recovery.Movement.VerticalVelocity = 0f;
                    recovery.Movement.IsGrounded = false;
                    recovery.Movement.IsCrouching = false;
                    ecb.SetComponent(player, recovery.Vitals);
                    ecb.SetComponent(player, recovery.Inventory);
                    ecb.SetComponent(player, recovery.CombatStats);
                    ecb.SetComponent(player, recovery.WeaponState);
                    ecb.SetComponent(player, recovery.Movement);
                    ecb.SetComponent(player, recovery.Transform);
                }
                else
                {
                    int column = networkId % 10, row = networkId / 10;
                    ecb.SetComponent(player, LocalTransform.FromPosition(new float3(column * 3f, 1f, row * 3f)));
                }
                ecb.AppendToBuffer(connection, new LinkedEntityGroup { Value = player });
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
                ecb.RemoveComponent<RECONApprovedConnection>(connection);
                ecb.DestroyEntity(requestEntity);
            }
            ecb.Playback(state.EntityManager); ecb.Dispose();
        }
    }
}