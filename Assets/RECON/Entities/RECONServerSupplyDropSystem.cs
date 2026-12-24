using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Dedicated-server supply drop schedule, crate descent and premium reward release.
    /// Clients never choose drop positions, crate state or reward contents.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerBattleRoyaleMatchSystem))]
    public partial struct RECONServerSupplyDropSystem : ISystem
    {
        private EntityQuery dropQuery;
        private EntityQuery aircraftQuery;
        private EntityQuery parachuteQuery;
        private int activeMatchSequence;
        private int dropsSpawned;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
            dropQuery = state.GetEntityQuery(
                ComponentType.ReadWrite<RECONSupplyDrop>(),
                ComponentType.ReadWrite<LocalTransform>());
            aircraftQuery = state.GetEntityQuery(ComponentType.ReadWrite<RECONSupplyAircraft>(), ComponentType.ReadWrite<LocalTransform>());
            parachuteQuery = state.GetEntityQuery(ComponentType.ReadWrite<RECONSupplyParachute>(), ComponentType.ReadWrite<LocalTransform>());
        }

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingletonEntity<RECONSupplyDropConfig>(out Entity configEntity))
                return;
            var config = state.EntityManager.GetComponentData<RECONSupplyDropConfig>(configEntity);
            if (config.CratePrefab == Entity.Null || config.AircraftPrefab == Entity.Null || config.ParachutePrefab == Entity.Null || !state.EntityManager.Exists(config.CratePrefab) || !state.EntityManager.Exists(config.AircraftPrefab) || !state.EntityManager.Exists(config.ParachutePrefab))
                return;
            if (!state.EntityManager.HasBuffer<RECONSupplyDropSpawnPoint>(configEntity) ||
                !state.EntityManager.HasBuffer<RECONSupplyDropRewardPrefab>(configEntity))
                return;

            RECONMatchRuntime match = default;
            RECONMatchConfig matchConfig = default;
            bool foundMatch = false;
            foreach (var (runtime, rules) in SystemAPI.Query<RefRO<RECONMatchRuntime>, RefRO<RECONMatchConfig>>()
                         .WithAll<RECONPlayerTag>())
            {
                match = runtime.ValueRO;
                matchConfig = rules.ValueRO;
                foundMatch = true;
                break;
            }
            if (!foundMatch)
                return;

            if (match.MatchSequence != activeMatchSequence)
            {
                activeMatchSequence = match.MatchSequence;
                dropsSpawned = 0;
            }

            if (match.State == 2 && dropsSpawned < config.MaximumDrops)
            {
                float elapsed = math.max(0f, matchConfig.MatchDuration - match.RemainingTime);
                float nextDropAt = config.FirstDropDelay + dropsSpawned * config.DropInterval;
                if (elapsed >= nextDropAt)
                {
                    var points = state.EntityManager.GetBuffer<RECONSupplyDropSpawnPoint>(configEntity, true);
                    if (points.Length > 0)
                    {
                        uint seed = math.max(1u, config.RandomSeed + (uint)(match.MatchSequence * 31 + dropsSpawned * 997));
                        var random = new Unity.Mathematics.Random(seed);
                        int pointIndex = random.NextInt(0, points.Length);
                        float3 landing = points[pointIndex].Position;
                        float3 direction = math.normalizesafe(config.AircraftDirection, new float3(0f, 0f, 1f));
                        Entity aircraft = state.EntityManager.Instantiate(config.AircraftPrefab);
                        var aircraftTransform = LocalTransform.FromPosition(landing - direction * config.AircraftLeadDistance + new float3(0f, config.SpawnAltitude, 0f));
                        aircraftTransform.Rotation = quaternion.LookRotationSafe(direction, math.up());
                        state.EntityManager.SetComponentData(aircraft, aircraftTransform);
                        state.EntityManager.SetComponentData(aircraft, new RECONSupplyAircraft
                        {
                            DropSequence = dropsSpawned + 1, LandingPosition = landing, Direction = direction,
                            DistancePastTarget = 0f, HasReleasedCrate = false
                        });
                        dropsSpawned++;
                    }
                }
            }

            using (var aircraftEntities = aircraftQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < aircraftEntities.Length; i++)
                {
                    Entity aircraftEntity = aircraftEntities[i];
                    if (!state.EntityManager.Exists(aircraftEntity)) continue;
                    var aircraft = state.EntityManager.GetComponentData<RECONSupplyAircraft>(aircraftEntity);
                    var aircraftTransform = state.EntityManager.GetComponentData<LocalTransform>(aircraftEntity);
                    float travel = config.AircraftSpeed * SystemAPI.Time.DeltaTime;
                    if (!aircraft.HasReleasedCrate)
                    {
                        aircraftTransform.Position += aircraft.Direction * travel;
                        if (math.dot(aircraft.LandingPosition - aircraftTransform.Position, aircraft.Direction) <= 0f)
                        {
                            Entity crate = state.EntityManager.Instantiate(config.CratePrefab);
                            state.EntityManager.SetComponentData(crate, LocalTransform.FromPosition(aircraft.LandingPosition + new float3(0f, config.SpawnAltitude, 0f)));
                            state.EntityManager.SetComponentData(crate, new RECONSupplyDrop
                            {
                                IsLanded = false, DropSequence = aircraft.DropSequence, ParachuteDeployed = false,
                                LandingY = aircraft.LandingPosition.y, RewardsSpawned = false
                            });
                            aircraft.HasReleasedCrate = true;
                        }
                    }
                    else
                    {
                        aircraftTransform.Position += aircraft.Direction * travel;
                        aircraft.DistancePastTarget += travel;
                    }
                    if (aircraft.HasReleasedCrate && aircraft.DistancePastTarget >= config.AircraftExitDistance)
                    {
                        state.EntityManager.DestroyEntity(aircraftEntity);
                        continue;
                    }
                    state.EntityManager.SetComponentData(aircraftEntity, aircraftTransform);
                    state.EntityManager.SetComponentData(aircraftEntity, aircraft);
                }
            }

            using var crates = dropQuery.ToEntityArray(Allocator.Temp);
            var rewards = state.EntityManager.GetBuffer<RECONSupplyDropRewardPrefab>(configEntity, true);
            for (int i = 0; i < crates.Length; i++)
            {
                Entity crate = crates[i];
                if (!state.EntityManager.Exists(crate))
                    continue;
                var drop = state.EntityManager.GetComponentData<RECONSupplyDrop>(crate);
                var transform = state.EntityManager.GetComponentData<LocalTransform>(crate);
                if (!drop.IsLanded)
                {
                    float height = transform.Position.y - drop.LandingY;
                    if (!drop.ParachuteDeployed && height <= config.ParachuteDeployHeight)
                    {
                        drop.ParachuteDeployed = true;
                        Entity canopy = state.EntityManager.Instantiate(config.ParachutePrefab);
                        state.EntityManager.SetComponentData(canopy, LocalTransform.FromPosition(transform.Position + new float3(0f, 4f, 0f)));
                        state.EntityManager.SetComponentData(canopy, new RECONSupplyParachute { Crate = crate });
                    }
                    float speed = drop.ParachuteDeployed ? config.DescentSpeed : config.FreefallSpeed;
                    transform.Position.y = math.max(drop.LandingY, transform.Position.y - speed * SystemAPI.Time.DeltaTime);
                    if (transform.Position.y <= drop.LandingY + 0.001f)
                    {
                        transform.Position.y = drop.LandingY;
                        drop.IsLanded = true;
                    }
                    state.EntityManager.SetComponentData(crate, transform);
                    state.EntityManager.SetComponentData(crate, drop);
                }

                if (!drop.IsLanded || !drop.IsOpened || drop.RewardsSpawned)
                    continue;

                int spawnedRewards = 0;
                uint rewardSeed = math.max(1u, config.RandomSeed + (uint)(drop.DropSequence * 7919));
                var rewardRandom = new Unity.Mathematics.Random(rewardSeed);
                for (int rewardIndex = 0; rewardIndex < rewards.Length &&
                     spawnedRewards < config.RewardCount; rewardIndex++)
                {
                    // Only Epic and Legendary loot can be assigned to the supply crate.
                    // The server validates this from the baked pickup Ghost, not from a client request.
                    var entry = rewards[rewardRandom.NextInt(0, rewards.Length)];
                    if (!state.EntityManager.Exists(entry.Prefab) ||
                        !state.EntityManager.HasComponent<RECONLootItem>(entry.Prefab))
                        continue;
                    var item = state.EntityManager.GetComponentData<RECONLootItem>(entry.Prefab);
                    if (item.Rarity < 3 || item.Rarity > 4)
                        continue;

                    Entity reward = state.EntityManager.Instantiate(entry.Prefab);
                    float angle = rewardRandom.NextFloat(0f, math.PI * 2f);
                    float radius = rewardRandom.NextFloat(0.8f, 2.2f);
                    float3 offset = new float3(math.cos(angle) * radius, 0.35f, math.sin(angle) * radius);
                    state.EntityManager.SetComponentData(reward,
                        LocalTransform.FromPosition(transform.Position + offset));
                    item.ExclusiveSquadId = drop.RewardSquadId;
                    item.ExclusiveUntil = drop.RewardUnlockAt;
                    state.EntityManager.SetComponentData(reward, item);
                    spawnedRewards++;
                }
                drop.RewardsSpawned = true;
                state.EntityManager.SetComponentData(crate, drop);
            }
        }
            using (var parachutes = parachuteQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < parachutes.Length; i++)
                {
                    Entity canopy = parachutes[i];
                    if (!state.EntityManager.Exists(canopy)) continue;
                    var link = state.EntityManager.GetComponentData<RECONSupplyParachute>(canopy);
                    if (!state.EntityManager.Exists(link.Crate) || !state.EntityManager.HasComponent<RECONSupplyDrop>(link.Crate))
                    {
                        state.EntityManager.DestroyEntity(canopy);
                        continue;
                    }
                    if (state.EntityManager.GetComponentData<RECONSupplyDrop>(link.Crate).IsLanded)
                    {
                        state.EntityManager.DestroyEntity(canopy);
                        continue;
                    }
                    float3 position = state.EntityManager.GetComponentData<LocalTransform>(link.Crate).Position;
                    state.EntityManager.SetComponentData(canopy, LocalTransform.FromPosition(position + new float3(0f, 4f, 0f)));
                }
            }

    }
}
