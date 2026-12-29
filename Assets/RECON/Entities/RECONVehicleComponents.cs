using Unity.Entities;
using Unity.Netcode;

namespace RECON.Entities
{
    /// <summary>Marks the root entity of a networked RECON vehicle Ghost.</summary>
    public struct RECONVehicleTag : IComponentData
    {
    }

    /// <summary>
    /// Server-authored vehicle state replicated to clients.
    /// Only server gameplay systems may write this component.
    /// HornSequence is an event counter; increment once for each accepted horn press.
    /// </summary>
    [GhostComponent]
    public struct RECONVehicleReplicatedState : IComponentData
    {
        [GhostField] public float NormalizedDamage;
        [GhostField] public bool IsTyrePunctured;
        [GhostField] public bool IsDestroyed;
        [GhostField] public uint HornSequence;
        [GhostField] public float HornDurationSeconds;
    }
}
