using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>Creates the match's world loot once, using server-baked points and weighted Ghost prefabs.</summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    public partial struct RECONServerLootSpawnSystem : ISystem
    {
        private EntityQuery spawnerQuery;
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
            spawnerQuery = state.GetEntityQuery(ComponentType.ReadOnly<RECONLootSpawner>(), ComponentType.ReadOnly<RECONLootSpawnPoint>(), ComponentType.ReadOnly<RECONLootTableEntry>());
        }
        public void OnUpdate(ref SystemState state)
        {
            if (spawnerQuery.IsEmptyIgnoreFilter) return;
            Entity spawner = spawnerQuery.GetSingletonEntity();
            if (state.EntityManager.HasComponent<RECONLootSpawnedTag>(spawner)) return;
            bool matchStarted = false;
            foreach (var match in SystemAPI.Query<RefRO<RECONMatchRuntime>>().WithAll<RECONPlayerTag>())
                if (match.ValueRO.State >= 1 && match.ValueRO.State <= 2) { matchStarted = true; break; }
            if (!matchStarted) return;
            var points = state.EntityManager.GetBuffer<RECONLootSpawnPoint>(spawner, true);
            var table = state.EntityManager.GetBuffer<RECONLootTableEntry>(spawner, true);
            if (points.Length == 0 || table.Length == 0) return;
            var spawnerData = state.EntityManager.GetComponentData<RECONLootSpawner>(spawner);
            float totalWeight = 0f;
            for (int i = 0; i < table.Length; i++)
                totalWeight += GetEffectiveWeight(state.EntityManager, table[i], spawnerData);
            if (totalWeight <= 0f) return;
            var random = new Unity.Mathematics.Random(math.max(1u, spawnerData.RandomSeed));
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            int spawned = 0;
            for (int p = 0; p < points.Length; p++)
            {
                float roll = random.NextFloat(0f, totalWeight);
                Entity chosenPrefab = Entity.Null;
                for (int i = 0; i < table.Length; i++)
                {
                    var entry = table[i];
                    float effectiveWeight = GetEffectiveWeight(state.EntityManager, entry, spawnerData);
                    if (effectiveWeight <= 0f) continue;
                    roll -= effectiveWeight;
                    if (roll <= 0f) { chosenPrefab = entry.Prefab; break; }
                }
                if (chosenPrefab == Entity.Null) continue;
                Entity loot = ecb.Instantiate(chosenPrefab);
                ecb.SetComponent(loot, LocalTransform.FromPosition(points[p].Position));
                spawned++;
            }
            if (spawned > 0) ecb.AddComponent<RECONLootSpawnedTag>(spawner);
            ecb.Playback(state.EntityManager);
            ecb.Dispose();
        }

        private static float GetEffectiveWeight(EntityManager entityManager, RECONLootTableEntry entry, RECONLootSpawner spawner)
        {
            if (entry.Weight <= 0f || !entityManager.Exists(entry.Prefab) ||
                !entityManager.HasComponent<RECONLootItem>(entry.Prefab))
                return 0f;
            int rarity = math.clamp(entityManager.GetComponentData<RECONLootItem>(entry.Prefab).Rarity, 0, 4);
            float rarityWeight = rarity == 0 ? spawner.CommonWeight :
                rarity == 1 ? spawner.UncommonWeight :
                rarity == 2 ? spawner.RareWeight :
                rarity == 3 ? spawner.EpicWeight : spawner.LegendaryWeight;
            return entry.Weight * rarityWeight;
        }
    }
}
