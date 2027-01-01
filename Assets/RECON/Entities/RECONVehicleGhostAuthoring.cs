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
        [SerializeField, Min(0.1f)] private float handbrakeDeceleration = 48f;
        [SerializeField, Min(0.1f)] private float coastDeceleration = 5f;
        [SerializeField, Range(0.1f, 1f)] private float minimumContactAccelerationMultiplier = 0.4f;
        [SerializeField, Min(1f)] private float steeringDegreesPerSecond = 95f;
        [SerializeField, Range(0.2f, 1f)] private float lowSpeedSteeringMultiplier = 0.85f;
        [SerializeField, Range(0.1f, 1f)] private float highSpeedSteeringMultiplier = 0.45f;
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
        [Header("Chassis stability assistance")]
        [SerializeField, Range(5f, 60f)] private float stabilityTiltStartDegrees = 18f;
        [SerializeField, Range(20f, 85f)] private float stabilityTiltFullDegrees = 55f;
        [SerializeField, Range(0.1f, 1f)] private float stabilitySpeedMultiplier = 0.35f;
        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static float SafeValue(float value, float minimum, float maximum, float fallback)
        {
            return IsFinite(value) ? Mathf.Clamp(value, minimum, maximum) : fallback;
        }

        private sealed class Baker : Baker<RECONVehicleGhostAuthoring>
        {
            public override void Bake(RECONVehicleGhostAuthoring authoring)
            {
                Entity entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent<RECONVehicleTag>(entity);
                AddComponent<RECONVehicleDriverSeat>(entity);
                AddComponent(entity, new RECONVehicleMotionAuthorityState
                {
                    Mode = RECONVehicleMotionAuthority.Kinematic,
                    LastMissingRequirements = 7
                });
                AddComponent(entity, new RECONVehiclePhysicsReadiness
                {
                    MissingRequirements = 7,
                    IsReady = false
                });
                byte invalidGroups = 0;
                if (!IsFinite(authoring.forwardSpeed) || authoring.forwardSpeed < 1f ||
                    authoring.forwardSpeed > 80f || !IsFinite(authoring.reverseSpeed) ||
                    authoring.reverseSpeed < 1f || authoring.reverseSpeed > 40f)
                    invalidGroups |= 1;
                if (!IsFinite(authoring.acceleration) || authoring.acceleration < 0.1f ||
                    authoring.acceleration > 80f || !IsFinite(authoring.brakeDeceleration) ||
                    authoring.brakeDeceleration < 0.1f || authoring.brakeDeceleration > 120f ||
                    !IsFinite(authoring.coastDeceleration) || authoring.coastDeceleration < 0.1f ||
                    authoring.coastDeceleration > 60f)
                    invalidGroups |= 2;
                if (!IsFinite(authoring.minimumContactAccelerationMultiplier) ||
                    authoring.minimumContactAccelerationMultiplier < 0.1f ||
                    authoring.minimumContactAccelerationMultiplier > 1f)
                    invalidGroups |= 128;
                if (!IsFinite(authoring.steeringDegreesPerSecond) ||
                    authoring.steeringDegreesPerSecond < 1f ||
                    authoring.steeringDegreesPerSecond > 360f)
                    invalidGroups |= 4;
                if (!IsFinite(authoring.lowSpeedSteeringMultiplier) ||
                    authoring.lowSpeedSteeringMultiplier < 0.2f ||
                    authoring.lowSpeedSteeringMultiplier > 1f ||
                    !IsFinite(authoring.highSpeedSteeringMultiplier) ||
                    authoring.highSpeedSteeringMultiplier < 0.1f ||
                    authoring.highSpeedSteeringMultiplier > 1f ||
                    authoring.highSpeedSteeringMultiplier > authoring.lowSpeedSteeringMultiplier)
                    invalidGroups |= 64;
                if (!IsFinite(authoring.collisionProbeDistance) || authoring.collisionProbeDistance < 0.5f ||
                    authoring.collisionProbeDistance > 20f ||
                    !IsFinite(authoring.collisionProbeHalfWidth) || authoring.collisionProbeHalfWidth < 0.1f ||
                    authoring.collisionProbeHalfWidth > 5f ||
                    !IsFinite(authoring.collisionProbeHeight) || authoring.collisionProbeHeight < 0.1f ||
                    authoring.collisionProbeHeight > 5f ||
                    !IsFinite(authoring.collisionSafetyMargin) || authoring.collisionSafetyMargin < 0.05f ||
                    authoring.collisionSafetyMargin > 3f)
                    invalidGroups |= 8;
                if (!IsFinite(authoring.groundProbeHeight) || authoring.groundProbeHeight < 0.1f ||
                    authoring.groundProbeHeight > 8f ||
                    !IsFinite(authoring.groundProbeDistance) || authoring.groundProbeDistance < 0.2f ||
                    authoring.groundProbeDistance > 12f ||
                    !IsFinite(authoring.groundProbeHalfWidth) || authoring.groundProbeHalfWidth < 0.1f ||
                    authoring.groundProbeHalfWidth > 5f ||
                    !IsFinite(authoring.groundProbeHalfLength) || authoring.groundProbeHalfLength < 0.1f ||
                    authoring.groundProbeHalfLength > 8f)
                    invalidGroups |= 16;
                if (!IsFinite(authoring.maxDriveableSlopeDegrees) ||
                    authoring.maxDriveableSlopeDegrees < 5f || authoring.maxDriveableSlopeDegrees > 60f ||
                    !IsFinite(authoring.steepSlopeSpeedMultiplier) ||
                    authoring.steepSlopeSpeedMultiplier < 0.1f ||
                    authoring.steepSlopeSpeedMultiplier > 1f)
                    invalidGroups |= 32;

                if (!IsFinite(authoring.stabilityTiltStartDegrees) ||
                    authoring.stabilityTiltStartDegrees < 5f || authoring.stabilityTiltStartDegrees > 60f ||
                    !IsFinite(authoring.stabilityTiltFullDegrees) ||
                    authoring.stabilityTiltFullDegrees < 20f || authoring.stabilityTiltFullDegrees > 85f ||
                    authoring.stabilityTiltFullDegrees <= authoring.stabilityTiltStartDegrees ||
                    !IsFinite(authoring.stabilitySpeedMultiplier) ||
                    authoring.stabilitySpeedMultiplier < 0.1f || authoring.stabilitySpeedMultiplier > 1f)
                    invalidGroups |= 128;

                AddComponent(entity, new RECONVehicleDriveConfigStatus
                {
                    InvalidGroups = invalidGroups,
                    IsValid = invalidGroups == 0
                });
                AddComponent(entity, new RECONVehicleDriveConfig
                {
                    ForwardSpeed = SafeValue(authoring.forwardSpeed, 1f, 80f, 28f),
                    ReverseSpeed = SafeValue(authoring.reverseSpeed, 1f, 40f, 8f),
                    Acceleration = SafeValue(authoring.acceleration, 0.1f, 80f, 12f),
                    BrakeDeceleration = SafeValue(authoring.brakeDeceleration, 0.1f, 120f, 24f),
                    HandbrakeDeceleration = SafeValue(authoring.handbrakeDeceleration, 0.1f, 180f, 48f),
                    CoastDeceleration = SafeValue(authoring.coastDeceleration, 0.1f, 60f, 5f),
                    MinimumContactAccelerationMultiplier = SafeValue(
                        authoring.minimumContactAccelerationMultiplier, 0.1f, 1f, 0.4f),
                    SteeringDegreesPerSecond = SafeValue(authoring.steeringDegreesPerSecond, 1f, 360f, 95f),
                    LowSpeedSteeringMultiplier = SafeValue(authoring.lowSpeedSteeringMultiplier, 0.2f, 1f, 0.85f),
                    HighSpeedSteeringMultiplier = SafeValue(authoring.highSpeedSteeringMultiplier, 0.1f, 1f, 0.45f),
                    CollisionProbeDistance = SafeValue(authoring.collisionProbeDistance, 0.5f, 20f, 3.5f),
                    CollisionProbeHalfWidth = SafeValue(authoring.collisionProbeHalfWidth, 0.1f, 5f, 0.8f),
                    CollisionProbeHeight = SafeValue(authoring.collisionProbeHeight, 0.1f, 5f, 0.65f),
                    CollisionSafetyMargin = SafeValue(authoring.collisionSafetyMargin, 0.05f, 3f, 0.45f),
                    GroundProbeHeight = SafeValue(authoring.groundProbeHeight, 0.1f, 8f, 1.1f),
                    GroundProbeDistance = SafeValue(authoring.groundProbeDistance, 0.2f, 12f, 2.2f),
                    GroundProbeHalfWidth = SafeValue(authoring.groundProbeHalfWidth, 0.1f, 5f, 0.75f),
                    GroundProbeHalfLength = SafeValue(authoring.groundProbeHalfLength, 0.1f, 8f, 1.2f),
                    MaxDriveableSlopeDegrees = SafeValue(authoring.maxDriveableSlopeDegrees, 5f, 60f, 32f),
                    SteepSlopeSpeedMultiplier = SafeValue(authoring.steepSlopeSpeedMultiplier, 0.1f, 1f, 0.45f),
                    StabilityTiltStartDegrees = SafeValue(authoring.stabilityTiltStartDegrees, 5f, 60f, 18f),
                    StabilityTiltFullDegrees = SafeValue(authoring.stabilityTiltFullDegrees, 20f, 85f, 55f),
                    StabilitySpeedMultiplier = SafeValue(authoring.stabilitySpeedMultiplier, 0.1f, 1f, 0.35f)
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
