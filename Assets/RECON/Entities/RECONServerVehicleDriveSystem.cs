using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Server-authoritative arcade vehicle controller. Driver Move.y is throttle/reverse,
    /// Move.x is steering, and Sprint is used as a handbrake while seated.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerVehicleSeatSystem))]
    public partial struct RECONServerVehicleDriveSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            if (dt <= 0f) return;
            bool hasCollisionWorld = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physicsWorld);

            foreach (var (input, owner, driverLink, playerMovement)
                     in SystemAPI.Query<RefRO<RECONPlayerInput>, RefRO<GhostOwner>,
                         RefRO<RECONVehicleDriverLink>, RefRO<RECONPlayerMovementState>>()
                         .WithAll<Simulate, RECONPlayerTag>())
            {
                if (!playerMovement.ValueRO.IsInVehicle)
                    continue;

                Entity vehicle = driverLink.ValueRO.VehicleEntity;
                if (vehicle == Entity.Null || !state.EntityManager.Exists(vehicle) ||
                    !state.EntityManager.HasComponent<RECONVehicleDriverSeat>(vehicle) ||
                    !state.EntityManager.HasComponent<RECONVehicleDriveConfig>(vehicle) ||
                    !state.EntityManager.HasComponent<RECONVehicleReplicatedState>(vehicle) ||
                    !state.EntityManager.HasComponent<LocalTransform>(vehicle))
                    continue;

                // Exactly one movement authority is allowed. Only the explicit Kinematic
                // state may write LocalTransform; ready, dynamic and faulted states fail closed.
                if (!state.EntityManager.HasComponent<RECONVehicleMotionAuthorityState>(vehicle) ||
                    state.EntityManager.GetComponentData<RECONVehicleMotionAuthorityState>(vehicle).Mode !=
                        RECONVehicleMotionAuthority.Kinematic)
                    continue;

                var seat = state.EntityManager.GetComponentData<RECONVehicleDriverSeat>(vehicle);
                if (seat.DriverNetworkId != owner.ValueRO.NetworkId)
                    continue;

                if (!state.EntityManager.HasComponent<RECONVehicleDriveConfigStatus>(vehicle) ||
                    !state.EntityManager.GetComponentData<RECONVehicleDriveConfigStatus>(vehicle).IsValid)
                    continue;

                var config = state.EntityManager.GetComponentData<RECONVehicleDriveConfig>(vehicle);
                float contactAccelerationMultiplier = 1f;
                if (state.EntityManager.HasComponent<RECONVehicleWheelSetupStatus>(vehicle) &&
                    state.EntityManager.GetComponentData<RECONVehicleWheelSetupStatus>(vehicle).IsValid &&
                    state.EntityManager.HasBuffer<RECONVehicleWheelContact>(vehicle))
                {
                    DynamicBuffer<RECONVehicleWheelContact> wheelContacts =
                        state.EntityManager.GetBuffer<RECONVehicleWheelContact>(vehicle);
                    if (wheelContacts.Length == 4)
                    {
                        int groundedWheels = 0;
                        for (int wheelIndex = 0; wheelIndex < wheelContacts.Length; wheelIndex++)
                            if (wheelContacts[wheelIndex].IsGrounded)
                                groundedWheels++;
                        float contactRatio = groundedWheels * 0.25f;
                        contactAccelerationMultiplier = math.lerp(
                            config.MinimumContactAccelerationMultiplier, 1f, contactRatio);
                    }
                }
                var snapshot = state.EntityManager.GetComponentData<RECONVehicleReplicatedState>(vehicle);
                var transform = state.EntityManager.GetComponentData<LocalTransform>(vehicle);
                if (snapshot.IsDestroyed)
                    continue;

                float throttle = math.clamp(input.ValueRO.Move.y, -1f, 1f);
                float steering = math.clamp(input.ValueRO.Move.x, -1f, 1f);
                bool handbrake = input.ValueRO.Sprint;
                float targetSpeed = throttle >= 0f
                    ? throttle * config.ForwardSpeed
                    : throttle * config.ReverseSpeed;

                float speed;
                if (handbrake)
                {
                    // Handbrake is deliberately stronger than ordinary service braking.
                    speed = math.move_towards(snapshot.Speed, 0f,
                        config.HandbrakeDeceleration * dt);
                }
                else if (math.abs(throttle) <= 0.05f)
                {
                    // Releasing the control coasts toward a stop rather than snapping speed.
                    speed = math.move_towards(snapshot.Speed, 0f,
                        config.CoastDeceleration * dt);
                }
                else if (snapshot.Speed * throttle < -0.01f)
                {
                    // Opposite-direction input first brakes to zero. Reversing begins on a
                    // later tick, preventing an abrupt forward-to-reverse speed transition.
                    speed = math.move_towards(snapshot.Speed, 0f,
                        config.BrakeDeceleration * dt);
                }
                else
                {
                    // This is a conservative contact-aware acceleration cap, not tyre
                    // friction or wheel-torque traction control. Wheel samples are from the
                    // latest completed contact-sampling tick.
                    speed = math.move_towards(snapshot.Speed, targetSpeed,
                        config.Acceleration * contactAccelerationMultiplier * dt);
                }
                bool isGrounded = false;
                float groundSlopeDegrees = 0f;
                float3 groundNormal = new float3(0f, 1f, 0f);
                if (hasCollisionWorld)
                {
                    float3 rightForGround = math.mul(transform.Rotation, new float3(1f, 0f, 0f));
                    float3 forwardForGround = math.mul(transform.Rotation, new float3(0f, 0f, 1f));
                    float3 groundProbeCenter = transform.Position + new float3(0f, config.GroundProbeHeight, 0f);
                    float3 normalSum = float3.zero;
                    int groundHits = 0;
                    for (int longitudinal = -1; longitudinal <= 1; longitudinal += 2)
                    {
                        for (int lateral = -1; lateral <= 1; lateral += 2)
                        {
                            float3 start = groundProbeCenter +
                                forwardForGround * (longitudinal * config.GroundProbeHalfLength) +
                                rightForGround * (lateral * config.GroundProbeHalfWidth);
                            var groundRay = new RaycastInput
                            {
                                Start = start,
                                End = start + new float3(0f, -(config.GroundProbeHeight + config.GroundProbeDistance), 0f),
                                Filter = CollisionFilter.Default
                            };
                            if (physicsWorld.CollisionWorld.CastRay(groundRay, out Unity.Physics.RaycastHit groundHit) &&
                                groundHit.Entity != vehicle && groundHit.SurfaceNormal.y > 0.15f)
                            {
                                normalSum += math.normalizesafe(groundHit.SurfaceNormal, new float3(0f, 1f, 0f));
                                groundHits++;
                            }
                        }
                    }
                    isGrounded = groundHits > 0;
                    if (isGrounded)
                    {
                        groundNormal = math.normalizesafe(normalSum, new float3(0f, 1f, 0f));
                        groundSlopeDegrees = math.degrees(math.acos(math.clamp(groundNormal.y, -1f, 1f)));
                        if (groundSlopeDegrees > config.MaxDriveableSlopeDegrees)
                        {
                            float slopeSpeedLimit = math.max(config.ForwardSpeed, config.ReverseSpeed) *
                                math.clamp(config.SteepSlopeSpeedMultiplier, 0.1f, 1f);
                            speed = math.clamp(speed, -slopeSpeedLimit, slopeSpeedLimit);
                        }
                    }
                }
                // Compare chassis-up with the sampled ground normal. This is a coarse
                // chassis-to-ground tilt magnitude (combined pitch/roll), not a pure roll angle.
                // Above the warning threshold, progressively reduce the permitted speed.
                if (isGrounded)
                {
                    float3 chassisUp = math.mul(transform.Rotation, new float3(0f, 1f, 0f));
                    float tiltDot = math.clamp(math.dot(
                        math.normalizesafe(chassisUp, new float3(0f, 1f, 0f)),
                        math.normalizesafe(groundNormal, new float3(0f, 1f, 0f))), -1f, 1f);
                    float chassisTiltDegrees = math.degrees(math.acos(tiltDot));
                    float tiltRisk = math.saturate((chassisTiltDegrees - config.StabilityTiltStartDegrees) /
                        math.max(1f, config.StabilityTiltFullDegrees - config.StabilityTiltStartDegrees));
                    float stabilityMultiplier = math.lerp(1f,
                        config.StabilitySpeedMultiplier, tiltRisk);
                    float stabilitySpeedLimit = math.max(config.ForwardSpeed, config.ReverseSpeed) *
                        stabilityMultiplier;
                    float stabilityLimitedSpeed = math.clamp(speed,
                        -stabilitySpeedLimit, stabilitySpeedLimit);
                    speed = math.move_towards(speed, stabilityLimitedSpeed,
                        config.BrakeDeceleration * dt);
                }
                float speedRatio = math.clamp(math.abs(speed) / math.max(1f, config.ForwardSpeed), 0f, 1f);

                // Preserve useful low-speed manoeuvrability while reducing steering sensitivity
                // as speed rises. Reverse steering naturally changes direction with travel.
                float steeringMultiplier = math.lerp(
                    config.LowSpeedSteeringMultiplier,
                    config.HighSpeedSteeringMultiplier,
                    speedRatio);
                float yaw = steering * config.SteeringDegreesPerSecond *
                            steeringMultiplier * math.sign(math.abs(speed) < 0.05f ? 0f : speed) * dt;
                transform.Rotation = math.normalize(math.mul(transform.Rotation,
                    quaternion.RotateY(math.radians(yaw))));
                float3 forward = math.mul(transform.Rotation, new float3(0f, 0f, 1f));
                float3 travelDirection = forward * (speed < 0f ? -1f : 1f);
                float requestedDistance = math.abs(speed) * dt;
                float allowedDistance = requestedDistance;
                if (hasCollisionWorld && requestedDistance > 0.001f)
                {
                    float3 right = math.mul(transform.Rotation, new float3(1f, 0f, 0f));
                    float3 probeOrigin = transform.Position + new float3(0f, config.CollisionProbeHeight, 0f);
                    for (int probe = -1; probe <= 1; probe++)
                    {
                        float3 start = probeOrigin + right * (probe * config.CollisionProbeHalfWidth);
                        var ray = new RaycastInput
                        {
                            Start = start,
                            End = start + travelDirection * math.min(config.CollisionProbeDistance, requestedDistance + config.CollisionSafetyMargin),
                            Filter = CollisionFilter.Default
                        };
                        if (physicsWorld.CollisionWorld.CastRay(ray, out Unity.Physics.RaycastHit hit) &&
                            hit.Entity != vehicle)
                        {
                            float hitDistance = math.distance(start, hit.Position);
                            allowedDistance = math.min(allowedDistance,
                                math.max(0f, hitDistance - config.CollisionSafetyMargin));
                        }
                    }
                }
                transform.Position += travelDirection * allowedDistance;
                if (allowedDistance + 0.001f < requestedDistance)
                    speed = 0f;

                snapshot.Speed = speed;
                snapshot.SteeringInput = steering;
                snapshot.IsGrounded = isGrounded;
                snapshot.GroundSlopeDegrees = groundSlopeDegrees;
                snapshot.GroundNormal = groundNormal;
                state.EntityManager.SetComponentData(vehicle, transform);
                state.EntityManager.SetComponentData(vehicle, snapshot);
            }
        }
    }
}
