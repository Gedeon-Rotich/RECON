using Unity.Entities;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Bakes the replicated gameplay snapshot onto the root entity of a vehicle Ghost prefab.
    /// Add Ghost Authoring Component to the same prefab root and register the prefab in Ghost Collection.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONVehicleGhostAuthoring : MonoBehaviour
    {
        private sealed class Baker : Baker<RECONVehicleGhostAuthoring>
        {
            public override void Bake(RECONVehicleGhostAuthoring authoring)
            {
                Entity entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent<RECONVehicleTag>(entity);
                AddComponent<RECONVehicleDriverSeat>(entity);
                AddComponent(entity, new RECONVehicleReplicatedState
                {
                    NormalizedDamage = 0f,
                    IsTyrePunctured = false,
                    IsDestroyed = false,
                    HornSequence = 0,
                    HornDurationSeconds = 0f
                });
            }
        }
    }
}
