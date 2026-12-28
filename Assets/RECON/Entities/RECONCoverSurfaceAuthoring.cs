using Unity.Entities;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Explicit marker for static or non-destructible environment colliders that may
    /// be used as tactical cover. The collider and marker must bake onto the same entity.
    /// </summary>
    public struct RECONCoverSurface : IComponentData { }

    [DisallowMultipleComponent]
    public sealed class RECONCoverSurfaceAuthoring : MonoBehaviour
    {
        private sealed class Baker : Baker<RECONCoverSurfaceAuthoring>
        {
            public override void Bake(RECONCoverSurfaceAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                AddComponent<RECONCoverSurface>(entity);
            }
        }
    }
}