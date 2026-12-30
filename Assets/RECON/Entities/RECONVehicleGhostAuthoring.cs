using Unity.Entities;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Bakes the replicated gameplay snapshot onto the root entity of a vehicle Ghost prefab.
    /// Add Ghost Authoring Component to the same prefab root and register the prefab in Ghost Collection.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONVehicleGhostAuthoring : MonoBehaviour
    {
        [Header("Server driving")]
        [SerializeField, Min(1f)] private float forwardSpeed = 28f;
        [SerializeField, Min(1f)] private float reverseSpeed = 8f;
        [SerializeField, Min(0.1f)] private float acceleration = 12f;
        [SerializeField, Min(0.1f)] private float brakeDeceleration = 24f;
        [SerializeField, Min(0.1f)] private float coastDeceleration = 5f;
        [SerializeField, Min(1f)] private float steeringDegreesPerSecond = 95f;
        [SerializeField, Min(0.5f)] private float collisionProbeDistance = 3.5f;
        [SerializeField, Min(0.1f)] private float collisionProbeHalfWidth = 0.8f;
        [SerializeField, Min(0.1f)] private float collisionProbeHeight = 0.65f;
        [SerializeField, Min(0.05f)] private float collisionSafetyMargin = 0.45f;
        [Header("Ground contact and slope limits")]
        [SerializeField, Min(0.1f)] private float groundProbeHeight = 1.1f;
        [SerializeField, Min(0.2f)] private float groundProbeDistance = 2.2f;
        [SerializeField, Min(0.1f)] private float groundProbeHalfWidth = 0.75f;
        [SerializeField, Min(0.1f)] private float groundProbeHalfLength = 1.2f;
        [SerializeField, Range(5f, 60f)] private float maxDriveableSlopeDegrees = 32f;
        [SerializeField, Range(0.1f, 1f)] private float steepSlopeSpeedMultiplier = 0.45f;
        private sealed class Baker : Baker<RECONVehicleGhostAuthoring>
        {
            public override void Bake(RECONVehicleGhostAuthoring authoring)
            {
                Entity entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent<RECONVehicleTag>(entity);
                AddComponent<RECONVehicleDriverSeat>(entity);\n                AddComponent(entity, new RECONVehiclePhysicsReadiness\n                {\n                    MissingRequirements = 7,\n                    IsReady = false\n                });
                AddComponent(entity, new RECONVehicleDriveConfig
                {
                    ForwardSpeed = Mathf.Max(1f, authoring.forwardSpeed),
                    ReverseSpeed = Mathf.Max(1f, authoring.reverseSpeed),
                    Acceleration = Mathf.Max(0.1f, authoring.acceleration),
                    BrakeDeceleration = Mathf.Max(0.1f, authoring.brakeDeceleration),
                    CoastDeceleration = Mathf.Max(0.1f, authoring.coastDeceleration),
                    SteeringDegreesPerSecond = Mathf.Max(1f, authoring.steeringDegreesPerSecond),
                    CollisionProbeDistance = Mathf.Max(0.5f, authoring.collisionProbeDistance),
                    CollisionProbeHalfWidth = Mathf.Max(0.1f, authoring.collisionProbeHalfWidth),
                    CollisionProbeHeight = Mathf.Max(0.1f, authoring.collisionProbeHeight),
                    CollisionSafetyMargin = Mathf.Max(0.05f, authoring.collisionSafetyMargin),
                    GroundProbeHeight = Mathf.Max(0.1f, authoring.groundProbeHeight),
                    GroundProbeDistance = Mathf.Max(0.2f, authoring.groundProbeDistance),
                    GroundProbeHalfWidth = Mathf.Max(0.1f, authoring.groundProbeHalfWidth),
                    GroundProbeHalfLength = Mathf.Max(0.1f, authoring.groundProbeHalfLength),
                    MaxDriveableSlopeDegrees = Mathf.Clamp(authoring.maxDriveableSlopeDegrees, 5f, 60f),
                    SteepSlopeSpeedMultiplier = Mathf.Clamp01(authoring.steepSlopeSpeedMultiplier)
                });
                AddComponent(entity, new RECONVehicleReplicatedState
                {
                    NormalizedDamage = 0f,
                    IsTyrePunctured = false,
                    IsDestroyed = false,
                    HornSequence = 0,
                    HornDurationSeconds = 0f,
                    Speed = 0f,
                    SteeringInput = 0f,
                    IsGrounded = false,
                    GroundSlopeDegrees = 0f,
                    GroundNormal = Vector3.up
                });
            }
        }
    }
}
