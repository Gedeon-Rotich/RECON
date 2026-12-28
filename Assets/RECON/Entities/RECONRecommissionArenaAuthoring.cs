using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Baked server arena layout for Recommission's isolated 1v1 elimination duel.
    /// The two spawn points must be physically separated and inside the arena bounds.
    /// </summary>
    public struct RECONRecommissionArenaConfig : IComponentData
    {
        public float3 Center;
        public float3 PlayerOneSpawn;
        public float3 PlayerTwoSpawn;
        public float ArenaRadius;
        public float DuelTimeLimitSeconds;
        public float ReturnAboveAircraftMeters;
        public float ReturnAboveEliminationMeters;
    }

    [DisallowMultipleComponent]
    public sealed class RECONRecommissionArenaAuthoring : MonoBehaviour
    {
        [Header("Arena layout")]
        [SerializeField] private Transform arenaCenter;
        [SerializeField] private Transform playerOneSpawn;
        [SerializeField] private Transform playerTwoSpawn;
        [SerializeField, Min(5f)] private float arenaRadius = 35f;

        [Header("Duel rules")]
        [SerializeField, Min(15f)] private float duelTimeLimitSeconds = 90f;

        [Header("Winning redeployment")]
        [SerializeField, Min(1f)] private float returnAboveAircraftMeters = 8f;
        [SerializeField, Min(1f)] private float returnAboveEliminationMeters = 12f;

        private sealed class Baker : Baker<RECONRecommissionArenaAuthoring>
        {
            public override void Bake(RECONRecommissionArenaAuthoring authoring)
            {
                if (authoring.arenaCenter == null ||
                    authoring.playerOneSpawn == null ||
                    authoring.playerTwoSpawn == null)
                {
                    Debug.LogError(
                        "RECON Recommission Arena: assign center and both duel spawn transforms before baking.",
                        authoring);
                    return;
                }

                float3 center = authoring.arenaCenter.position;
                float3 spawnOne = authoring.playerOneSpawn.position;
                float3 spawnTwo = authoring.playerTwoSpawn.position;
                float minimumSeparation = math.max(4f, authoring.arenaRadius * 0.35f);
                if (math.distance(spawnOne, spawnTwo) < minimumSeparation)
                {
                    Debug.LogError(
                        "RECON Recommission Arena: duel spawn points are too close together.",
                        authoring);
                    return;
                }

                if (math.distance(center, spawnOne) > authoring.arenaRadius ||
                    math.distance(center, spawnTwo) > authoring.arenaRadius)
                {
                    Debug.LogError(
                        "RECON Recommission Arena: both duel spawn points must be inside the configured arena radius.",
                        authoring);
                    return;
                }

                var entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new RECONRecommissionArenaConfig
                {
                    Center = center,
                    PlayerOneSpawn = spawnOne,
                    PlayerTwoSpawn = spawnTwo,
                    ArenaRadius = math.max(5f, authoring.arenaRadius),
                    DuelTimeLimitSeconds = math.max(15f, authoring.duelTimeLimitSeconds),
                    ReturnAboveAircraftMeters = math.max(1f, authoring.returnAboveAircraftMeters),
                    ReturnAboveEliminationMeters = math.max(1f, authoring.returnAboveEliminationMeters)
                });
            }
        }
    }
}
