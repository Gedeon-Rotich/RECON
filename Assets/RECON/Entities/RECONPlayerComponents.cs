using Unity.Entities;
using Unity.Netcode;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Identifies an ECS player entity owned and spawned by the dedicated server.
    /// This component is intentionally separate from the existing MonoBehaviour prototype.
    /// </summary>
    public struct RECONPlayerTag : IComponentData
    {
    }

    /// <summary>
    /// Minimal replicated player vitals. Damage and armor changes must be authored by the server.
    /// </summary>
    public struct RECONPlayerVitals : IComponentData
    {
        [GhostField] public int Health;
        [GhostField] public int Armor;
    }

    [DisallowMultipleComponent]
    public sealed class RECONPlayerAuthoring : MonoBehaviour
    {
        [SerializeField, Min(1)] private int startingHealth = 200;
        [SerializeField, Min(0)] private int startingArmor = 0;

        private sealed class Baker : Unity.Entities.Baker<RECONPlayerAuthoring>
        {
            public override void Bake(RECONPlayerAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);

                AddComponent<RECONPlayerTag>(entity);
                AddComponent(entity, new RECONPlayerVitals
                {
                    Health = Mathf.Max(1, authoring.startingHealth),
                    Armor = Mathf.Max(0, authoring.startingArmor)
                });
            }
        }
    }
}
