using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace RECON.Entities
{
    public struct RECONGoInGameRequest : IRpcCommand { }

    /// <summary>
    /// Conservative server-side recovery placement check. It rejects non-finite/out-of-bounds
    /// positions and any candidate whose standing body AABB overlaps baked ECS physics geometry.
    /// </summary>
    internal static class RECONRecoveryPositionSafety
    {
        private const float WorldHorizontalLimit = 10000f;
        private const float MinimumY = -100f;
        private const float MaximumY = 5000f;

        public static bool TryFindSafeTransform(CollisionWorld world, LocalTransform requested, out LocalTransform safe)
        {
            safe = requested;
            float3 origin = requested.Position;
            if (!math.all(math.isfinite(origin))) return false;
            if (!math.all(math.isfinite(requested.Rotation.value))) return false;
            if (math.abs(origin.x) > WorldHorizontalLimit || math.abs(origin.z) > WorldHorizontalLimit ||
                origin.y < MinimumY || origin.y > MaximumY) return false;

            // First try the exact last-known position, then nearby deterministic offsets.
            for (int candidateIndex = 0; candidateIndex < 13; candidateIndex++)
            {
                float3 candidate = origin + GetOffset(candidateIndex);
                if (math.abs(candidate.x) > WorldHorizontalLimit || math.abs(candidate.z) > WorldHorizontalLimit ||
                    candidate.y < MinimumY || candidate.y > MaximumY) continue;

                var input = new OverlapAabbInput
                {
                    Aabb = new Aabb
                    {
                        Min = candidate + new float3(-0.38f, 0.22f, -0.38f),
                        Max = candidate + new float3(0.38f, 1.72f, 0.38f)
                    },
                    Filter = CollisionFilter.Default
                };
                var hits = new NativeList<int>(Allocator.Temp);
                bool blocked = world.OverlapAabb(input, ref hits);
                hits.Dispose();
                if (blocked) continue;

                safe = new LocalTransform
                {
                    Position = candidate,
                    Rotation = math.normalizesafe(requested.Rotation),
                    Scale = math.isfinite(requested.Scale) && requested.Scale > 0.01f ? requested.Scale : 1f
                };
                return true;
            }
            return false;
        }

        private static float3 GetOffset(int index)
        {
            switch (index)
            {
                case 0: return float3.zero;
                case 1: return new float3(1.5f, 0f, 0f);
                case 2: return new float3(-1.5f, 0f, 0f);
                case 3: return new float3(0f, 0f, 1.5f);
                case 4: return new float3(0f, 0f, -1.5f);
                case 5: return new float3(1.1f, 0f, 1.1f);
                case 6: return new float3(-1.1f, 0f, 1.1f);
                case 7: return new float3(1.1f, 0f, -1.1f);
                case 8: return new float3(-1.1f, 0f, -1.1f);
                case 9: return new float3(3f, 0f, 0f);
                case 10: return new float3(-3f, 0f, 0f);
                case 11: return new float3(0f, 0f, 3f);
                default: return new float3(0f, 0f, -3f);
            }
        }
    }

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
            bool hasPhysicsWorld = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physicsWorld);
            networkIdLookup.Update(ref state);
            approvedLookup.Update(ref state);
            var ecb = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (receive, requestEntity) in SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>>()
                         .WithAll<RECONGoInGameRequest>().WithEntityAccess())
            {
                var connection = receive.ValueRO.SourceConnection;
                if (!state.EntityManager.Exists(connection) || !networkIdLookup.HasComponent(connection) ||
                    state.EntityManager.HasComponent<NetworkStreamInGame>(connection))
                {
                    ecb.DestroyEntity(requestEntity);
                    continue;
                }
                if (!approvedLookup.HasComponent(connection))
                {
                    ecb.AddComponent<NetworkStreamRequestDisconnect>(connection);
                    ecb.DestroyEntity(requestEntity);
                    continue;
                }

                var networkId = networkIdLookup[connection].Value;
                var approved = approvedLookup[connection];
                if (approved.SquadId <= 0 || approved.UnityPlayerId.Length == 0)
                {
                    ecb.AddComponent<NetworkStreamRequestDisconnect>(connection);
                    ecb.DestroyEntity(requestEntity);
                    continue;
                }

                RECONPlayerRecoverySnapshot recovery = approved.RecoverySnapshot;
                if (approved.RestoreRecovery)
                {
                    // Physics world may not exist on the first initialization tick. Keep the RPC
                    // pending and retry next tick instead of restoring without collision checks.
                    if (!hasPhysicsWorld) continue;
                    if (!RECONRecoveryPositionSafety.TryFindSafeTransform(
                            physicsWorld.CollisionWorld, recovery.Transform, out var safeTransform))
                    {
                        ecb.AddComponent<NetworkStreamRequestDisconnect>(connection);
                        ecb.DestroyEntity(requestEntity);
                        continue;
                    }
                    recovery.Transform = safeTransform;
                }

                ecb.AddComponent<NetworkStreamInGame>(connection);
                var player = ecb.Instantiate(prefab);
                ecb.SetComponent(player, new GhostOwner { NetworkId = networkId });
                ecb.SetComponent(player, approved.Cosmetics);
                ecb.AddComponent(player, new RECONSquadMembership { SquadId = approved.SquadId });

                if (approved.RestoreRecovery)
                {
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
                        entry.HasEverSpawned = true;
                        entry.PendingConnectionEntity = Entity.Null;
                        entry.InitialAdmissionFailures = 0;
                        entry.ApprovalStartedAtUnixSeconds = 0;
                        entry.ReconnectExpiresAtUnixSeconds = 0;
                        roster[i] = entry;
                        break;
                    }
                }
                ecb.RemoveComponent<RECONApprovedConnection>(connection);
                ecb.DestroyEntity(requestEntity);
            }

            ecb.Playback(state.EntityManager);
            ecb.Dispose();
        }
    }
}