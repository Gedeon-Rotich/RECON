using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>Replicated health/state for a destructible level prop. Kind: 1 wall, 2 door, 3 window, 4 explosive barrel.</summary>
    public struct RECONDestructible : IComponentData
    {
        [GhostField] public int Kind;
        [GhostField] public int Health;
        [GhostField] public int MaxHealth;
        [GhostField] public bool IsDestroyed;
        [GhostField] public int DestructionSequence;
        [GhostField] public int SurfaceMaterial; // 0 concrete, 1 wood, 2 glass, 3 metal
        [GhostField] public float PenetrationResistance;
        [GhostField] public float3 WeakPointLocalCenter;
        [GhostField] public float WeakPointRadius;
        [GhostField] public float WeakPointDamageMultiplier;
        [GhostField] public int DamageSequence;
        [GhostField] public byte DamageStage; // 0 pristine, 1 light, 2 heavy, 3 critical
        [GhostField] public float BlastRadius;
        [GhostField] public int BlastDamage;
        [GhostField] public float ChainReactionRadius;
        [GhostField] public int StructuralNodeId;
        [GhostField] public int RequiredSupportNodeId;
        [GhostField] public bool SupportFailureProcessed;
        [GhostField] public bool DoorOpen;
        [GhostField] public bool DoorLocked;
        [GhostField] public int RequiredKeycard; // 0 none, 1 blue, 2 red, 3 gold
        [GhostField] public float DespawnRemaining;
        public int ClientPresentedSequence;
        public int ClientPresentedDamageSequence;
        public bool ClientHasPresentedDamage;
    }

    /// <summary>
    /// Add to the root of a replicated Ghost prop with a baked Unity Physics collider.
    /// The collider entity hit by weapon raycasts must carry this component.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONDestructibleAuthoring : MonoBehaviour
    {
        [SerializeField, Range(1, 4)] private int kind = 1;
        [SerializeField, Range(0, 3)] private int surfaceMaterial;
        [SerializeField, Min(0.05f)] private float penetrationResistance = 0.8f;
        [Header("Optional server-authoritative weak point")]
        [SerializeField] private Vector3 weakPointLocalCenter;
        [SerializeField, Min(0f)] private float weakPointRadius;
        [SerializeField, Min(1f)] private float weakPointDamageMultiplier = 2.5f;
        [SerializeField, Min(1)] private int health = 150;
        [Header("Optional structural support link")]
        [SerializeField, Min(0)] private int structuralNodeId;
        [SerializeField, Min(0)] private int requiredSupportNodeId;
        [SerializeField, Min(1f)] private float blastRadius = 8f;
        [SerializeField, Min(1)] private int blastDamage = 100;
        [SerializeField, Min(0f)] private float chainReactionRadius = 5f;
        [SerializeField] private bool doorLocked;
        [SerializeField, Range(0, 3)] private int requiredKeycard;

        private sealed class Baker : Baker<RECONDestructibleAuthoring>
        {
            public override void Bake(RECONDestructibleAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                if (authoring.kind != 4)
                    AddComponent<RECONCoverSurface>(entity);

                AddComponent(entity, new RECONDestructible
                {
                    Kind = Mathf.Clamp(authoring.kind, 1, 4),
                    SurfaceMaterial = Mathf.Clamp(authoring.surfaceMaterial, 0, 3),
                    PenetrationResistance = Mathf.Max(0.05f, authoring.penetrationResistance),
                    WeakPointLocalCenter = new float3(authoring.weakPointLocalCenter.x, authoring.weakPointLocalCenter.y, authoring.weakPointLocalCenter.z),
                    WeakPointRadius = Mathf.Max(0f, authoring.weakPointRadius),
                    WeakPointDamageMultiplier = Mathf.Max(1f, authoring.weakPointDamageMultiplier),
                    Health = Mathf.Max(1, authoring.health),
                    StructuralNodeId = Mathf.Max(0, authoring.structuralNodeId),
                    RequiredSupportNodeId = Mathf.Max(0, authoring.requiredSupportNodeId),
                    MaxHealth = Mathf.Max(1, authoring.health),
                    BlastRadius = Mathf.Max(1f, authoring.blastRadius),
                    BlastDamage = Mathf.Max(1, authoring.blastDamage),
                    ChainReactionRadius = Mathf.Max(0f, authoring.chainReactionRadius),
                    DoorLocked = authoring.doorLocked,
                    RequiredKeycard = Mathf.Clamp(authoring.requiredKeycard, 0, 3)
                });
            }
        }
    }
}
