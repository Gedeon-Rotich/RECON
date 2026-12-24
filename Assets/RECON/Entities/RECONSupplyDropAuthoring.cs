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
        [GhostField] public bool ParachuteDeployed;
        [GhostField] public bool IsOpening;
        [GhostField] public bool IsOpened;
        [GhostField] public bool IsContested;
        [GhostField] public float OpenProgress;
        [GhostField] public int OpeningPlayerNetworkId;
        [GhostField] public int OpeningSquadId;
        [GhostField] public int RewardSquadId;
        [GhostField] public float RewardUnlockAt;
        public float LandingY;
        public Entity OpeningPlayer;
        public float3 OpeningStartPosition;
        public float OpeningStartedAt;
        public float ContestUntil;
        public int OpeningDamageSequence;
        public bool RewardsSpawned;
        public bool ClientPresentedBeacon;
        // Client-only edge guards: these never influence server gameplay.
        public bool ClientPresentedOpening;
        public bool ClientPresentedOpened;
        public bool ClientPresentedContest;
        public bool ClientPresentationInitialized;
    }

    public struct RECONSupplyDropConfig : IComponentData
    {
        public Entity CratePrefab;
        public Entity AircraftPrefab;
        public Entity ParachutePrefab;
        public float FirstDropDelay;
        public float DropInterval;
        public float SpawnAltitude;
        public float DescentSpeed;
        public float FreefallSpeed;
        public float ParachuteDeployHeight;
        public float AircraftSpeed;
        public float AircraftLeadDistance;
        public float AircraftExitDistance;
        public float3 AircraftDirection;
        public int MaximumDrops;
        public int RewardCount;
        public uint RandomSeed;
    }

    public struct RECONSupplyDropSpawnPoint : IBufferElementData { public float3 Position; }

    /// <summary>Server-side flight path state on a replicated aircraft Ghost.</summary>
    public struct RECONSupplyAircraft : IComponentData
    {
        [GhostField] public int DropSequence;
        public float3 LandingPosition;
        public float3 Direction;
        public float DistancePastTarget;
        public bool HasReleasedCrate;
        public bool ClientPresentedFlyoverAudio;
    }

    /// <summary>Server-side link from the parachute Ghost to the descending crate.</summary>
    public struct RECONSupplyParachute : IComponentData { public Entity Crate; }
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

    /// <summary>Add to the root of the replicated supply aircraft Ghost prefab.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONSupplyAircraftGhostAuthoring : MonoBehaviour
    {
        private sealed class Baker : Baker<RECONSupplyAircraftGhostAuthoring>
        {
            public override void Bake(RECONSupplyAircraftGhostAuthoring authoring)
            {
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), new RECONSupplyAircraft());
            }
        }
    }

    /// <summary>Add to the root of the replicated parachute canopy Ghost prefab.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONSupplyParachuteGhostAuthoring : MonoBehaviour
    {
        private sealed class Baker : Baker<RECONSupplyParachuteGhostAuthoring>
        {
            public override void Bake(RECONSupplyParachuteGhostAuthoring authoring)
            {
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), new RECONSupplyParachute());
            }
        }
    }

    /// <summary>Place once in the shared multiplayer SubScene; configures server drop schedule and premium rewards.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONSupplyDropAuthoring : MonoBehaviour
    {
        [SerializeField] private GameObject crateGhostPrefab;
        [SerializeField] private GameObject aircraftGhostPrefab;
        [SerializeField] private GameObject parachuteGhostPrefab;
        [SerializeField] private Vector3 aircraftDirection = Vector3.forward;
        [SerializeField, Min(10f)] private float aircraftLeadDistance = 350f;
        [SerializeField, Min(10f)] private float aircraftExitDistance = 350f;
        [SerializeField, Min(1f)] private float aircraftSpeed = 55f;
        [SerializeField, Min(1f)] private float freefallSpeed = 18f;
        [SerializeField, Min(1f)] private float parachuteDeployHeight = 75f;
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
                Entity aircraft = authoring.aircraftGhostPrefab != null
                    ? GetEntity(authoring.aircraftGhostPrefab, TransformUsageFlags.Dynamic)
                    : Entity.Null;
                Entity parachute = authoring.parachuteGhostPrefab != null
                    ? GetEntity(authoring.parachuteGhostPrefab, TransformUsageFlags.Dynamic)
                    : Entity.Null;
                Vector3 authoredDirection = authoring.aircraftDirection.sqrMagnitude > 0.001f
                    ? authoring.aircraftDirection.normalized : Vector3.forward;

                AddComponent(entity, new RECONSupplyDropConfig
                {
                    CratePrefab = crate,
                    AircraftPrefab = aircraft,
                    ParachutePrefab = parachute,
                    AircraftDirection = new float3(authoredDirection.x, 0f, authoredDirection.z),
                    AircraftLeadDistance = math.max(10f, authoring.aircraftLeadDistance),
                    AircraftExitDistance = math.max(10f, authoring.aircraftExitDistance),
                    AircraftSpeed = math.max(1f, authoring.aircraftSpeed),
                    FreefallSpeed = math.max(1f, authoring.freefallSpeed),
                    ParachuteDeployHeight = math.max(1f, authoring.parachuteDeployHeight),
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
                if (crate == Entity.Null || aircraft == Entity.Null || parachute == Entity.Null || points.Length == 0 || rewards.Length == 0)
                    Debug.LogError("RECON Supply Drop needs crate, aircraft and parachute Ghost prefabs, at least one spawn point and premium reward Ghost prefabs.", authoring);
            }
        }
    }
}
