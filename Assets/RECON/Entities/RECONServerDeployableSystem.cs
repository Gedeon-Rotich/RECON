using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Server-authoritative placement, tripwire triggering and barricade lifecycle.
    /// Tripwires apply server-authoritative armor-first damage and report results to their owner.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerGrenadeSystem))]
    public partial struct RECONServerDeployableSystem : ISystem
    {
        private EntityQuery playerQuery;
        private EntityQuery deployableQuery;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
            state.RequireForUpdate<RECONDeployableConfig>();
            playerQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<RECONPlayerInput>(),
                ComponentType.ReadWrite<RECONPlayerVitals>(),
                ComponentType.ReadOnly<RECONPlayerTag>(),
                ComponentType.ReadOnly<RECONMatchRuntime>(),
                ComponentType.ReadOnly<RECONDeployablePlacementState>(),
                ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<GhostOwner>());
            deployableQuery = state.GetEntityQuery(
                ComponentType.ReadWrite<RECONDeployable>(),
                ComponentType.ReadWrite<LocalTransform>());
        }

        public void OnUpdate(ref SystemState state)
        {
            var config = SystemAPI.GetSingleton<RECONDeployableConfig>();
            float now = (float)SystemAPI.Time.ElapsedTime;
            using var players = playerQuery.ToEntityArray(Allocator.Temp);

            // Placement requests contain only an action. The server chooses prefab and position.
            for (int i = 0; i < players.Length; i++)
            {
                Entity player = players[i];
                if (!state.EntityManager.Exists(player))
                    continue;

                var input = state.EntityManager.GetComponentData<RECONPlayerInput>(player);
                int kind = input.DeployTripwire.IsSet ? 1 : input.DeployBarricade.IsSet ? 2 : 0;
                if (kind == 0)
                    continue;

                var vitals = state.EntityManager.GetComponentData<RECONPlayerVitals>(player);
                var match = state.EntityManager.GetComponentData<RECONMatchRuntime>(player);
                var placement = state.EntityManager.GetComponentData<RECONDeployablePlacementState>(player);
                var playerTransform = state.EntityManager.GetComponentData<LocalTransform>(player);
                var owner = state.EntityManager.GetComponentData<GhostOwner>(player);
                if (match.State != 2 || vitals.IsEliminated || vitals.Health <= 0 ||
                    now < placement.NextAllowedTime)
                    continue;

                int count = kind == 1 ? vitals.Tripwires : vitals.Barricades;
                Entity prefab = kind == 1 ? config.TripwirePrefab : config.BarricadePrefab;
                if (count <= 0 || prefab == Entity.Null || !state.EntityManager.Exists(prefab))
                    continue;

                float3 forward = math.normalizesafe(math.mul(playerTransform.Rotation, new float3(0f, 0f, 1f)));
                float3 position = playerTransform.Position + forward * config.PlacementDistance;
                Entity placed = state.EntityManager.Instantiate(prefab);
                state.EntityManager.SetComponentData(placed,
                    LocalTransform.FromPositionRotationScale(position, playerTransform.Rotation, 1f));
                state.EntityManager.SetComponentData(placed, new RECONDeployable
                {
                    OwnerNetworkId = owner.NetworkId,
                    Kind = kind,
                    Triggered = false,
                    TriggerSequence = 0,
                    Health = kind == 2 ? config.BarricadeHealth : 1,
                    MaxHealth = kind == 2 ? config.BarricadeHealth : 1,
                    WireHalfLength = kind == 1 ? config.TripwireHalfLength : 0f
                });

                if (kind == 1)
                    vitals.Tripwires = math.max(0, vitals.Tripwires - 1);
                else
                    vitals.Barricades = math.max(0, vitals.Barricades - 1);
                state.EntityManager.SetComponentData(player, vitals);
                placement.NextAllowedTime = now + config.PlacementCooldown;
                state.EntityManager.SetComponentData(player, placement);
            }

            // Tripwires trigger once when a non-owner player crosses their horizontal segment.
            using var deployables = deployableQuery.ToEntityArray(Allocator.Temp);
            for (int d = 0; d < deployables.Length; d++)
            {
                Entity trapEntity = deployables[d];
                if (!state.EntityManager.Exists(trapEntity))
                    continue;
                var trap = state.EntityManager.GetComponentData<RECONDeployable>(trapEntity);
                if (trap.Kind != 1 || trap.Triggered)
                    continue;

                var trapTransform = state.EntityManager.GetComponentData<LocalTransform>(trapEntity);
                float3 axis = math.normalizesafe(math.mul(trapTransform.Rotation, new float3(1f, 0f, 0f)));
                float3 start = trapTransform.Position - axis * trap.WireHalfLength;
                float3 end = trapTransform.Position + axis * trap.WireHalfLength;
                float3 segment = end - start;
                float segmentLengthSq = math.max(0.0001f, math.lengthsq(segment));

                for (int p = 0; p < players.Length; p++)
                {
                    Entity candidate = players[p];
                    if (!state.EntityManager.Exists(candidate))
                        continue;
                    var candidateOwner = state.EntityManager.GetComponentData<GhostOwner>(candidate);
                    var candidateVitals = state.EntityManager.GetComponentData<RECONPlayerVitals>(candidate);
                    if (candidateOwner.NetworkId == trap.OwnerNetworkId ||
                        candidateVitals.IsEliminated || candidateVitals.Health <= 0)
                        continue;

                    float3 point = state.EntityManager.GetComponentData<LocalTransform>(candidate).Position +
                                   new float3(0f, 0.7f, 0f);
                    float t = math.saturate(math.dot(point - start, segment) / segmentLengthSq);
                    float distanceSq = math.distancesq(point, start + segment * t);
                    if (distanceSq <= 0.45f * 0.45f)
                    {
                        trap.Triggered = true;
                        trap.TriggerSequence++;
                        state.EntityManager.SetComponentData(trapEntity, trap);

                        // Damage is calculated and applied only by the dedicated server.
                        int damage = math.max(1, config.TripwireDamage);
                        int armorBefore = candidateVitals.Armor;
                        int armorDamage = math.min(candidateVitals.Armor, damage);
                        candidateVitals.Armor -= armorDamage;
                        int healthDamage = math.min(candidateVitals.Health, damage - armorDamage);
                        candidateVitals.Health -= healthDamage;
                        int actualDamage = armorDamage + healthDamage;
                        candidateVitals.DamageReceived += actualDamage;
                        candidateVitals.LastArmorDamage = armorDamage;
                        candidateVitals.LastHealthDamage = healthDamage;
                        candidateVitals.LastDamageSource = 6;
                        candidateVitals.DamageFeedbackSequence++;
                        if (armorBefore > 0 && candidateVitals.Armor <= 0)
                            candidateVitals.ArmorBreakSequence++;

                        float3 towardTrap = trapTransform.Position - point;
                        towardTrap.y = 0f;
                        towardTrap = math.normalizesafe(towardTrap);
                        quaternion inverseFacing = math.inverse(state.EntityManager.GetComponentData<LocalTransform>(candidate).Rotation);
                        float3 localDamageDirection = math.mul(inverseFacing, towardTrap);
                        candidateVitals.DamageDirectionX = localDamageDirection.x;
                        candidateVitals.DamageDirectionZ = localDamageDirection.z;
                        candidateVitals.DamageDirectionSequence++;

                        bool eliminated = candidateVitals.Health <= 0;
                        if (eliminated && !candidateVitals.IsEliminated)
                        {
                            candidateVitals.IsEliminated = true;
                            candidateVitals.LastKillerNetworkId = trap.OwnerNetworkId;
                            candidateVitals.EliminationSequence++;
                        }
                        state.EntityManager.SetComponentData(candidate, candidateVitals);

                        // Credit actual damage to the owner and publish an identity-free event.
                        for (int ownerIndex = 0; ownerIndex < players.Length; ownerIndex++)
                        {
                            Entity trapOwner = players[ownerIndex];
                            if (!state.EntityManager.Exists(trapOwner))
                                continue;
                            var owner = state.EntityManager.GetComponentData<GhostOwner>(trapOwner);
                            if (owner.NetworkId != trap.OwnerNetworkId)
                                continue;

                            var ownerVitals = state.EntityManager.GetComponentData<RECONPlayerVitals>(trapOwner);
                            ownerVitals.TripwireEventSequence++;
                            ownerVitals.LastTripwireDamage = actualDamage;
                            ownerVitals.LastTripwireElimination = eliminated;
                            state.EntityManager.SetComponentData(trapOwner, ownerVitals);

                            if (state.EntityManager.HasComponent<RECONCombatStats>(trapOwner))
                            {
                                var ownerStats = state.EntityManager.GetComponentData<RECONCombatStats>(trapOwner);
                                ownerStats.DamageDealt += actualDamage;
                                if (eliminated)
                                    ownerStats.Kills++;
                                state.EntityManager.SetComponentData(trapOwner, ownerStats);
                            }
                            break;
                        }
                        break;
                    }
                }
            }
        }
    }
}
