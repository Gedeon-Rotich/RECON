using Unity.Entities;
using Unity.NetCode;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>Attach to both deployable Ghost prefab roots.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONDeployableGhostAuthoring : MonoBehaviour
    {
        private sealed class Baker : Baker<RECONDeployableGhostAuthoring>
        {
            public override void Bake(RECONDeployableGhostAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent<RECONDeployable>(entity);
            }
        }
    }

    /// <summary>
    /// Place once in the shared multiplayer Entities SubScene. Assign both registered Ghost prefabs.
    /// Barricade prefab must include a Unity Physics collider to block movement and weapon raycasts.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONDeployableAuthoring : MonoBehaviour
    {
        [SerializeField] private GameObject tripwireGhostPrefab;
        [SerializeField] private GameObject barricadeGhostPrefab;
        [SerializeField, Range(1, 8)] private int maximumTripwires = 3;
        [SerializeField, Range(1, 4)] private int maximumBarricades = 2;
        [SerializeField, Min(0.75f)] private float placementDistance = 2f;
        [SerializeField, Min(0.1f)] private float placementCooldown = 1.5f;
        [SerializeField, Min(0.5f)] private float tripwireHalfLength = 1.5f;
        [SerializeField, Min(25)] private int barricadeHealth = 250;
        [SerializeField, Min(1)] private int tripwireDamage = 35;

        private sealed class Baker : Baker<RECONDeployableAuthoring>
        {
            public override void Bake(RECONDeployableAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new RECONDeployableConfig
                {
                    TripwirePrefab = authoring.tripwireGhostPrefab != null
                        ? GetEntity(authoring.tripwireGhostPrefab, TransformUsageFlags.Dynamic) : Entity.Null,
                    BarricadePrefab = authoring.barricadeGhostPrefab != null
                        ? GetEntity(authoring.barricadeGhostPrefab, TransformUsageFlags.Dynamic) : Entity.Null,
                    MaximumTripwires = Mathf.Clamp(authoring.maximumTripwires, 1, 8),
                    MaximumBarricades = Mathf.Clamp(authoring.maximumBarricades, 1, 4),
                    PlacementDistance = Mathf.Max(0.75f, authoring.placementDistance),
                    PlacementCooldown = Mathf.Max(0.1f, authoring.placementCooldown),
                    TripwireHalfLength = Mathf.Max(0.5f, authoring.tripwireHalfLength),
                    BarricadeHealth = Mathf.Max(25, authoring.barricadeHealth),
                    TripwireDamage = Mathf.Max(1, authoring.tripwireDamage)
                });
            }
        }
    }
}
