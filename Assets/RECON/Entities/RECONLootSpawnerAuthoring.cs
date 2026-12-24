using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RECON.Entities
{
    public struct RECONLootSpawner : IComponentData { public uint RandomSeed; }
    public struct RECONLootSpawnPoint : IBufferElementData { public float3 Position; }
    public struct RECONLootTableEntry : IBufferElementData { public Entity Prefab; public float Weight; }
    public struct RECONLootSpawnedTag : IComponentData { }

    /// <summary>Bakes server loot spawn points and a weighted table of Ghost pickup prefabs.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONLootSpawnerAuthoring : MonoBehaviour
    {
        [System.Serializable] private struct LootEntry { public GameObject prefab; [Min(0.01f)] public float weight; }
        [SerializeField] private Transform[] spawnPoints;
        [SerializeField] private LootEntry[] lootTable;
        [SerializeField, Min(1)] private uint randomSeed = 73421;
        private sealed class Baker : Baker<RECONLootSpawnerAuthoring>
        {
            public override void Bake(RECONLootSpawnerAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new RECONLootSpawner { RandomSeed = math.max(1u, authoring.randomSeed) });
                var points = AddBuffer<RECONLootSpawnPoint>(entity);
                if (authoring.spawnPoints != null)
                    foreach (var point in authoring.spawnPoints)
                        if (point != null) points.Add(new RECONLootSpawnPoint { Position = point.position });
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
