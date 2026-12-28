using Unity.Entities;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Baked singleton that tells the server which player Ghost prefab to spawn.
    /// Place this authoring object in the shared Entities SubScene.
    /// </summary>
    public struct RECONPlayerSpawner : IComponentData
    {
        public Entity PlayerPrefab;
    }

    [DisallowMultipleComponent]
    public sealed class RECONPlayerSpawnerAuthoring : MonoBehaviour
    {
        [SerializeField] private GameObject playerGhostPrefab;

        private sealed class Baker : Unity.Entities.Baker<RECONPlayerSpawnerAuthoring>
        {
            public override void Bake(RECONPlayerSpawnerAuthoring authoring)
            {
                if (authoring.playerGhostPrefab == null)
                {
                    Debug.LogError("RECON Player Spawner: assign the Player Ghost Prefab before baking.", authoring);
                    return;
                }

                var entity = GetEntity(TransformUsageFlags.None);
                var prefabEntity = GetEntity(authoring.playerGhostPrefab, TransformUsageFlags.Dynamic);
                AddComponent(prefabEntity, new RECONPlayerRedeploymentState());
                AddComponent(prefabEntity, new RECONAircraftPlayerState());
                AddComponent(prefabEntity, new RECONPlayerCosmeticState());

                AddComponent(entity, new RECONPlayerSpawner
                {
                    PlayerPrefab = prefabEntity
                });
            }
        }
    }
}
