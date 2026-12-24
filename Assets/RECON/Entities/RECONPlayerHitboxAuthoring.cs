using Unity.Entities;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Add to a child GameObject that has its own Physics Shape Authoring collider.
    /// The child collider entity is mapped back to the player Ghost root during baking.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONPlayerHitboxAuthoring : MonoBehaviour
    {
        [SerializeField, Range(1f, 4f)] private float headDamageMultiplier = 2f;

        private sealed class Baker : Baker<RECONPlayerHitboxAuthoring>
        {
            public override void Bake(RECONPlayerHitboxAuthoring authoring)
            {
                Transform root = authoring.transform.root;
                Entity hitboxEntity = GetEntity(TransformUsageFlags.Dynamic);
                Entity playerEntity = GetEntity(root, TransformUsageFlags.Dynamic);

                AddComponent(hitboxEntity, new RECONPlayerHitbox
                {
                    PlayerEntity = playerEntity,
                    Region = 1,
                    DamageMultiplier = Mathf.Clamp(authoring.headDamageMultiplier, 1f, 4f)
                });
            }
        }
    }
}
