using System.Collections.Generic;
using Unity.Entities;
using Unity.Netcode;

namespace RECON.Entities
{
    /// <summary>
    /// Registers the vehicle gameplay snapshot for Ghost serialization.
    /// Transform replication is configured separately on the vehicle Ghost Authoring Component.
    /// </summary>
    public partial class RECONVehicleGhostVariantSystem : DefaultVariantSystemBase
    {
        protected override void RegisterDefaultVariants(Dictionary<ComponentType, Rule> defaultVariants)
        {
            defaultVariants.Add(
                typeof(RECONVehicleReplicatedState),
                Rule.ForAll(typeof(RECONVehicleReplicatedStateGhostVariant)));
        }
    }

    [GhostComponentVariation(typeof(RECONVehicleReplicatedState))]
    [GhostComponent]
    public struct RECONVehicleReplicatedStateGhostVariant
    {
        [GhostField] public float NormalizedDamage;
        [GhostField] public bool IsTyrePunctured;
        [GhostField] public bool IsDestroyed;
        [GhostField] public uint HornSequence;
        [GhostField] public float HornDurationSeconds;
        [GhostField] public float Speed;
        [GhostField] public float SteeringInput;
        [GhostField] public bool IsGrounded;
        [GhostField] public float GroundSlopeDegrees;
        [GhostField] public float3 GroundNormal;
    }
}
