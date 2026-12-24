using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using UnityEngine;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>Replicated presentation state for a descending or landed supply crate.</summary>
    public struct RECONSupplyDrop : IComponentData
    {
        [GhostField] public bool IsLanded;
        [GhostField] public int DropSequence;
        public float LandingY;
        public bool RewardsSpawned;
    }

    public struct RECONSupplyDropConfig : IComponentData
    {
        public Entity CratePrefab;
        public float FirstDropDelay;
        public float DropInterval;
        public float SpawnAltitude;
        public float DescentSpeed;
        public int MaximumDrops;
        public int RewardCount;
        public uint RandomSeed;
    }

    public struct RECONSupplyDropSpawnPoint : IBufferElementData { public float3 Position; }
    public struct RECONSupplyDropRewardPrefab : IBufferElementData { public Entity Prefab; }

    /// <summary>Add to the root of the replicated crate Ghost prefab.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONSupplyDropGhostAuthoring : MonoBehaviour
    {
        private sealed class Baker : Baker<RECONSupplyDropGhostAuthoring>
        {
            public override void Bake(RECONSupplyDropGhostAuthoring authoring)
            {
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), new RECONSupplyDrop());
            }
        }
    }

    /// <summary>Place once in the shared multiplayer SubScene; configures server drop schedule and premium rewards.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONSupplyDropAuthoring : MonoBehaviour
    {
        [SerializeField] private GameObject crateGhostPrefab;
        [SerializeField] private Transform[] spawnPoints;
        [SerializeField] private GameObject[] premiumRewardGhostPrefabs;
        [SerializeField, Min(1f)] private float firstDropDelay = 180f;
        [SerializeField, Min(30f)] private float dropInterval = 240f;
        [SerializeField, Min(1f)] private float spawnAltitude = 100f;
        [SerializeField, Min(0.1f)] private float descentSpeed = 8f;
        [SerializeField, Range(1, 4)] private int maximumDrops = 2;
        [SerializeField, Range(1, 5)] private int rewardCount = 3;
        [SerializeField, Min(1)] private uint randomSeed = 192837;

        private sealed class Baker : Baker<RECONSupplyDropAuthoring>
        {
            public override void Bake(RECONSupplyDropAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                Entity crate = authoring.crateGhostPrefab != null
                    ? GetEntity(authoring.crateGhostPrefab, TransformUsageFlags.Dynamic)
                    : Entity.Null;
                AddComponent(entity, new RECONSupplyDropConfig
                {
                    CratePrefab = crate,
                    FirstDropDelay = math.max(1f, authoring.firstDropDelay),
                    DropInterval = math.max(30f, authoring.dropInterval),
                    SpawnAltitude = math.max(1f, authoring.spawnAltitude),
                    DescentSpeed = math.max(0.1f, authoring.descentSpeed),
                    MaximumDrops = math.clamp(authoring.maximumDrops, 1, 4),
                    RewardCount = math.clamp(authoring.rewardCount, 1, 5),
                    RandomSeed = math.max(1u, authoring.randomSeed)
                });
                var points = AddBuffer<RECONSupplyDropSpawnPoint>(entity);
                if (authoring.spawnPoints != null)
                    foreach (var point in authoring.spawnPoints)
                        if (point != null)
                            points.Add(new RECONSupplyDropSpawnPoint { Position = point.position });
                var rewards = AddBuffer<RECONSupplyDropRewardPrefab>(entity);
                if (authoring.premiumRewardGhostPrefabs != null)
                    foreach (var prefab in authoring.premiumRewardGhostPrefabs)
                        if (prefab != null)
                            rewards.Add(new RECONSupplyDropRewardPrefab
                            {
                                Prefab = GetEntity(prefab, TransformUsageFlags.Dynamic)
                            });
                if (crate == Entity.Null || points.Length == 0 || rewards.Length == 0)
                    Debug.LogError("RECON Supply Drop needs a crate Ghost prefab, at least one spawn point and premium reward Ghost prefabs.", authoring);
            }
        }
    }
}
