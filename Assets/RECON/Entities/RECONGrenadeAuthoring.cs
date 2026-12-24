using Unity.Entities;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>Attach to the grenade Ghost prefab root so instantiated projectiles contain replicated state.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONGrenadeGhostAuthoring : MonoBehaviour
    {
        private sealed class Baker : Baker<RECONGrenadeGhostAuthoring>
        {
            public override void Bake(RECONGrenadeGhostAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent<RECONGrenade>(entity);
            }
        }
    }

    /// <summary>
    /// Place once in the shared multiplayer Entities SubScene and assign a Ghost prefab.
    /// The prefab must also be registered in the project's Ghost Collection.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONGrenadeAuthoring : MonoBehaviour
    {
        [SerializeField] private GameObject grenadeGhostPrefab;
        [SerializeField, Min(1f)] private float launchSpeed = 14f;
        [SerializeField, Min(0.5f)] private float fuseSeconds = 3f;
        [SerializeField, Min(0f)] private float gravity = 9.81f;
        [SerializeField, Min(0.5f)] private float blastRadius = 8f;
        [SerializeField, Min(1f)] private float maximumDamage = 100f;
        [SerializeField, Min(0.1f)] private float throwCooldown = 1f;
        [SerializeField, Range(0f, 1f)] private float bounceDamping = 0.55f;
        [SerializeField, Min(0.25f)] private float postExplosionLifetime = 1.5f;
        [SerializeField, Range(1, 8)] private int maximumInventory = 4;
        [Header("Smoke Grenade")]
        [SerializeField, Min(1f)] private float smokeCloudDuration = 14f;
        [SerializeField, Min(1f)] private float smokeCloudRadius = 6f;
        [SerializeField, Range(1, 8)] private int maximumSmokeInventory = 3;
        [Header("Fragmentation")]
        [SerializeField, Range(4, 48)] private int fragmentCount = 12;
        [SerializeField, Min(1f)] private float fragmentRange = 20f;
        [SerializeField, Range(1, 25)] private int fragmentDamage = 8;
        [Header("Flashbang")]
        [SerializeField, Min(1f)] private float flashRadius = 14f;
        [SerializeField, Min(0.1f)] private float flashDuration = 3f;
        [Header("Proximity Mine")]
        [SerializeField, Min(1f)] private float mineTriggerRadius = 4f;
        [SerializeField, Min(0f)] private float mineDamage = 65f;

        private sealed class Baker : Baker<RECONGrenadeAuthoring>
        {
            public override void Bake(RECONGrenadeAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                var prefab = authoring.grenadeGhostPrefab != null
                    ? GetEntity(authoring.grenadeGhostPrefab, TransformUsageFlags.Dynamic)
                    : Entity.Null;
                AddComponent(entity, new RECONGrenadeConfig
                {
                    Prefab = prefab,
                    LaunchSpeed = Mathf.Max(1f, authoring.launchSpeed),
                    FuseSeconds = Mathf.Max(0.5f, authoring.fuseSeconds),
                    Gravity = Mathf.Max(0f, authoring.gravity),
                    BlastRadius = Mathf.Max(0.5f, authoring.blastRadius),
                    MaximumDamage = Mathf.Max(1f, authoring.maximumDamage),
                    ThrowCooldown = Mathf.Max(0.1f, authoring.throwCooldown),
                    BounceDamping = Mathf.Clamp01(authoring.bounceDamping),
                    PostExplosionLifetime = Mathf.Max(0.25f, authoring.postExplosionLifetime),
                    MaximumInventory = Mathf.Clamp(authoring.maximumInventory, 1, 8),
                    SmokeCloudDuration = Mathf.Max(1f, authoring.smokeCloudDuration),
                    SmokeCloudRadius = Mathf.Max(1f, authoring.smokeCloudRadius),
                    MaximumSmokeInventory = Mathf.Clamp(authoring.maximumSmokeInventory, 1, 8),
                    FragmentCount = Mathf.Clamp(authoring.fragmentCount, 4, 48),
                    FragmentRange = Mathf.Max(1f, authoring.fragmentRange),
                    FragmentDamage = Mathf.Clamp(authoring.fragmentDamage, 1, 25),
                    FlashRadius = Mathf.Max(1f, authoring.flashRadius),
                    FlashDuration = Mathf.Max(0.1f, authoring.flashDuration),
                    MineTriggerRadius = Mathf.Max(1f, authoring.mineTriggerRadius),
                    MineDamage = Mathf.Max(0f, authoring.mineDamage)
                });
            }
        }
    }
}