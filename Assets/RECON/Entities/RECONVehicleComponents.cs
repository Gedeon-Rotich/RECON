using Unity.Entities;
using Unity.Netcode;

namespace RECON.Entities
{
    /// <summary>Marks the root entity of a networked RECON vehicle Ghost.</summary>
    public struct RECONVehicleTag : IComponentData
    {
    }

    /// <summary>
    /// Server-maintained seat authorization. DriverNetworkId is zero when the seat is empty.
    /// NextHornAllowedTime uses server simulation time and is never replicated.
    /// </summary>
    public struct RECONVehicleDriverSeat : IComponentData
    {
        public int DriverNetworkId;
        public float NextHornAllowedTime;
    }

    /// <summary>
    /// Server-only link added to a player entity by the authoritative seat-entry flow.
    /// Clients cannot assign this link through player input.
    /// </summary>
    public struct RECONVehicleDriverLink : IComponentData
    {
        public Entity VehicleEntity;
    }

    /// <summary>One baked seat anchor and its server-owned occupant assignment.</summary>
    [InternalBufferCapacity(4)]
    public struct RECONVehicleSeatSlot : IBufferElementData
    {
        public Entity AnchorEntity;
        public int OccupantNetworkId;
        public byte SeatIndex;
    }

    /// <summary>Server-only player-to-vehicle seat assignment.</summary>
    public struct RECONVehicleOccupantLink : IComponentData
    {
        public Entity VehicleEntity;
        public byte SeatIndex;
    }

    /// <summary>Server-only tuning for the authoritative kinematic vehicle controller.</summary>
    public struct RECONVehicleDriveConfig : IComponentData
    {
        public float ForwardSpeed;
        public float ReverseSpeed;
        public float Acceleration;
        public float BrakeDeceleration;
        public float HandbrakeDeceleration;
        public float CoastDeceleration;
        public float MinimumContactAccelerationMultiplier;
        public float SteeringDegreesPerSecond;
        public float LowSpeedSteeringMultiplier;
        public float HighSpeedSteeringMultiplier;
        public float CollisionProbeDistance;
        public float CollisionProbeHalfWidth;
        public float CollisionProbeHeight;
        public float CollisionSafetyMargin;
        public float GroundProbeHeight;
        public float GroundProbeDistance;
        public float GroundProbeHalfWidth;
        public float GroundProbeHalfLength;
        public float MaxDriveableSlopeDegrees;
        public float SteepSlopeSpeedMultiplier;
        public float StabilityTiltStartDegrees;
        public float StabilityTiltFullDegrees;
        public float StabilitySpeedMultiplier;
    }

    /// <summary>
    /// Bake-time validation for server vehicle drive tuning.
    /// Bit 0 = speed limits, bit 1 = acceleration/braking, bit 2 = steering,
    /// bit 3 = obstacle probes, bit 4 = ground probes, bit 5 = slope settings,
    /// bit 6 = speed-sensitive steering, bit 7 = braking/coasting, contact-assist and stability-assist values.
    /// </summary>
    public struct RECONVehicleDriveConfigStatus : IComponentData
    {
        public byte InvalidGroups;
        public bool IsValid;
    }

    /// <summary>
    /// Server-updated preflight flags for the vehicle root physics body.
    /// Bit 0 = PhysicsMass missing, bit 1 = PhysicsVelocity missing,
    /// bit 2 = PhysicsCollider missing, bit 3 = non-dynamic or invalid mass/inertia,
    /// bit 4 = collider blob not created, bit 5 = non-finite linear or angular velocity.
    /// </summary>
    public struct RECONVehiclePhysicsReadiness : IComponentData
    {
        public byte MissingRequirements;
        public bool IsReady;
    }

    /// <summary>
    /// Server-owned vehicle movement authority. Kinematic uses the arcade controller;
    /// ReadyInactive has passed preflight but deliberately has no active movement controller;
    /// Dynamic is reserved for the future physics controller; Faulted disables both paths.
    /// </summary>
    public enum RECONVehicleMotionAuthority : byte
    {
        Kinematic = 0,
        ReadyInactive = 1,
        Dynamic = 2,
        Faulted = 3
    }

    /// <summary>Explicit server-side handoff state; never client-authored.</summary>
    public struct RECONVehicleMotionAuthorityState : IComponentData
    {
        public RECONVehicleMotionAuthority Mode;
        public byte LastMissingRequirements;
    }

    /// <summary>
    /// Bake-time validation result for the four-wheel suspension layout.
    /// MissingAnchorMask and DuplicateAnchorMask use bits 0..3 for FL, FR, RL, RR.
    /// </summary>
    public struct RECONVehicleWheelSetupStatus : IComponentData
    {
        public byte MissingAnchorMask;
        public byte DuplicateAnchorMask;
        public bool InvalidTuning;
        public bool IsValid;
    }

    /// <summary>Per-wheel baked setup and server-sampled contact state.</summary>
    [InternalBufferCapacity(4)]
    public struct RECONVehicleWheelContact : IBufferElementData
    {
        public Entity AnchorEntity;
        public byte WheelIndex;
        public float Radius;
        public float SuspensionRestLength;
        public float SuspensionTravel;
        public float SpringStiffness;
        public float DamperStrength;
        public float Compression;
        public float PreviousCompression;
        public float CompressionVelocity;
        public float EstimatedSupportForce;
        public bool IsGrounded;
        public float3 GroundNormal;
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
        [GhostField] public float Speed;
        [GhostField] public float SteeringInput;
        [GhostField] public bool IsGrounded;
        [GhostField] public float GroundSlopeDegrees;
        [GhostField] public float3 GroundNormal;
    }
}
