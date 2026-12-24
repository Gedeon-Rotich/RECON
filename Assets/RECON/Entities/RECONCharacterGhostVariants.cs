using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.CharacterController;

namespace RECON.Entities
{
    /// <summary>
    /// Registers the Character Controller package's internal state for Ghost replication.
    /// These variants follow Unity's official Standard Characters Netcode tutorial.
    /// </summary>
    public partial class RECONCharacterGhostVariantSystem : DefaultVariantSystemBase
    {
        protected override void RegisterDefaultVariants(Dictionary<ComponentType, Rule> defaultVariants)
        {
            defaultVariants.Add(
                typeof(KinematicCharacterBody),
                Rule.ForAll(typeof(RECONKinematicCharacterBodyGhostVariant)));

            defaultVariants.Add(
                typeof(CharacterInterpolation),
                Rule.ForAll(typeof(RECONCharacterInterpolationGhostVariant)));

            defaultVariants.Add(
                typeof(TrackedTransform),
                Rule.ForAll(typeof(RECONTrackedTransformGhostVariant)));
        }
    }

    [GhostComponentVariation(typeof(KinematicCharacterBody))]
    [GhostComponent]
    public struct RECONKinematicCharacterBodyGhostVariant
    {
        [GhostField] public float3 RelativeVelocity;
        [GhostField] public bool IsGrounded;
        [GhostField] public Entity ParentEntity;
        [GhostField] public float3 ParentLocalAnchorPoint;
        [GhostField] public float3 ParentVelocity;
    }

    [GhostComponentVariation(typeof(CharacterInterpolation))]
    [GhostComponent(PrefabType = GhostPrefabType.PredictedClient)]
    public struct RECONCharacterInterpolationGhostVariant
    {
    }

    [GhostComponentVariation(typeof(TrackedTransform))]
    [GhostComponent]
    public struct RECONTrackedTransformGhostVariant
    {
        [GhostField] public RigidTransform CurrentFixedRateTransform;
    }
}
