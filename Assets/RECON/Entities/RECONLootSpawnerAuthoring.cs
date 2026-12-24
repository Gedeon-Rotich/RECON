using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RECON.Entities
{
    public struct RECONLootSpawner : IComponentData
    {
        public uint RandomSeed;
        public float CommonWeight;
        public float UncommonWeight;
        public float RareWeight;
        public float EpicWeight;
        public float LegendaryWeight;
    }
    public struct RECONLootSpawnPoint : IBufferElementData { public float3 Position; }
    public struct RECONLootTableEntry : IBufferElementData { public Entity Prefab; public float Weight; }
    public struct RECONWeaponDropPrefab : IBufferElementData { public int WeaponClass; public Entity Prefab; }
    public struct RECONLootSpawnedTag : IComponentData { }

    /// <summary>Bakes server loot spawn points and a weighted table of Ghost pickup prefabs.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONLootSpawnerAuthoring : MonoBehaviour
    {
        [System.Serializable] private struct LootEntry { public GameObject prefab; [Min(0.01f)] public float weight; }
        [System.Serializable] private struct WeaponDropEntry { [Range(1, 5)] public int weaponClass; public GameObject prefab; }
        [SerializeField] private Transform[] spawnPoints;
        [SerializeField] private LootEntry[] lootTable;
        [SerializeField] private WeaponDropEntry[] weaponDropPrefabs;
        [SerializeField, Min(1)] private uint randomSeed = 73421;
        [Header("Rarity Spawn Multipliers (relative weights)")]
        [SerializeField, Min(0f)] private float commonWeight = 1f;
        [SerializeField, Min(0f)] private float uncommonWeight = 0.55f;
        [SerializeField, Min(0f)] private float rareWeight = 0.22f;
        [SerializeField, Min(0f)] private float epicWeight = 0.08f;
        [SerializeField, Min(0f)] private float legendaryWeight = 0.025f;
        private sealed class Baker : Baker<RECONLootSpawnerAuthoring>
        {
            public override void Bake(RECONLootSpawnerAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new RECONLootSpawner
                {
                    RandomSeed = math.max(1u, authoring.randomSeed),
                    CommonWeight = math.max(0f, authoring.commonWeight),
                    UncommonWeight = math.max(0f, authoring.uncommonWeight),
                    RareWeight = math.max(0f, authoring.rareWeight),
                    EpicWeight = math.max(0f, authoring.epicWeight),
                    LegendaryWeight = math.max(0f, authoring.legendaryWeight)
                });
                var points = AddBuffer<RECONLootSpawnPoint>(entity);
                if (authoring.spawnPoints != null)
                    foreach (var point in authoring.spawnPoints)
                        if (point != null) points.Add(new RECONLootSpawnPoint { Position = point.position });
                var drops = AddBuffer<RECONWeaponDropPrefab>(entity);
                if (authoring.weaponDropPrefabs != null)
                    foreach (var entry in authoring.weaponDropPrefabs)
                    {
                        if (entry.prefab == null || entry.weaponClass < 1 || entry.weaponClass > 5) continue;
                        drops.Add(new RECONWeaponDropPrefab { WeaponClass = entry.weaponClass, Prefab = GetEntity(entry.prefab, TransformUsageFlags.Dynamic) });
                    }
                var table = AddBuffer<RECONLootTableEntry>(entity);
                if (authoring.lootTable != null)
                    foreach (var entry in authoring.lootTable)
                    {
                        if (entry.prefab == null || entry.weight <= 0f) continue;
                        var prefabEntity = GetEntity(entry.prefab, TransformUsageFlags.Dynamic);
                        table.Add(new RECONLootTableEntry { Prefab = prefabEntity, Weight = entry.weight });
                    }
                if (points.Length == 0 || table.Length == 0)
                    Debug.LogError("RECON Loot Spawner needs at least one valid spawn point and one weighted Ghost prefab.", authoring);
            }
        }
    }
}
