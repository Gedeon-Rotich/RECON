using Unity.Collections;
using Unity.Entities;
using Unity.CharacterController;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Physics;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Transfers the compact Netcode command payload into the Character Controller's
    /// fixed-step control component. It runs in prediction on the client and server.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedFixedStepSimulationSystemGroup), OrderFirst = true)]
    public partial struct RECONCharacterControllerInputSystem : ISystem
    {
        private static float3 ProjectMovementAlongCover(
            CollisionWorld collisionWorld, Entity playerEntity, float3 playerPosition, float3 desiredMove)
        {
            float3 planarMove = new float3(desiredMove.x, 0f, desiredMove.z);
            float moveLength = math.length(planarMove);
            if (moveLength < 0.001f)
                return desiredMove;

            float3 direction = planarMove / moveLength;
            float3 chest = playerPosition + new float3(0f, 0.95f, 0f);
            var probe = new RaycastInput
            {
                Start = chest,
                End = chest + direction * 0.65f,
                Filter = new CollisionFilter
                {
                    BelongsTo = uint.MaxValue,
                    CollidesWith = uint.MaxValue,
                    GroupIndex = 0
                }
            };

            using (var hits = new NativeList<RaycastHit>(4, Allocator.Temp))
            {
                if (!collisionWorld.CastRay(probe, ref hits))
                    return desiredMove;

                int nearestIndex = -1;
                float nearestFraction = float.MaxValue;
                for (int i = 0; i < hits.Length; i++)
                {
                    var candidate = hits[i];
                    if (candidate.Entity == playerEntity || candidate.Fraction >= nearestFraction)
                        continue;

                    nearestIndex = i;
                    nearestFraction = candidate.Fraction;
                }

                if (nearestIndex < 0)
                    return desiredMove;

                float3 wallNormal = hits[nearestIndex].SurfaceNormal;
                wallNormal.y = 0f;
                wallNormal = math.normalizesafe(wallNormal);
                if (math.lengthsq(wallNormal) < 0.25f)
                    return desiredMove;

                float intoWall = math.dot(planarMove, wallNormal);
                if (intoWall < 0f)
                    planarMove -= wallNormal * intoWall;

                return new float3(planarMove.x, desiredMove.y, planarMove.z);
            }
        }

        private static bool TryFindCoverNormal(CollisionWorld world, ComponentLookup<RECONCoverSurface> coverSurfaces, Entity player, float3 position, float3 facing, out float3 normal)
        {
            normal = float3.zero;
            float3 direction = math.normalizesafe(new float3(facing.x, 0f, facing.z));
            if (math.lengthsq(direction) < 0.5f) return false;
            const float distance = 0.95f;
            float3 chest = position + new float3(0f, 0.95f, 0f);
            var ray = new RaycastInput { Start = chest, End = chest + direction * distance,
                Filter = new CollisionFilter { BelongsTo = uint.MaxValue, CollidesWith = uint.MaxValue, GroupIndex = 0 } };
            using (var hits = new NativeList<RaycastHit>(4, Allocator.Temp))
            {
                if (!world.CastRay(ray, ref hits)) return false;
                int nearest = -1; float fraction = float.MaxValue;
                for (int i = 0; i < hits.Length; i++)
                {
                    if (hits[i].Entity == player || !coverSurfaces.HasComponent(hits[i].Entity) || hits[i].Fraction >= fraction) continue;
                    nearest = i; fraction = hits[i].Fraction;
                }
                if (nearest < 0) return false;
                float3 hitNormal = hits[nearest].SurfaceNormal;
                if (math.abs(hitNormal.y) > 0.25f || math.dot(hitNormal, direction) > -0.65f || fraction * distance < 0.20f) return false;
                normal = math.normalizesafe(new float3(hitNormal.x, 0f, hitNormal.z));
                return math.lengthsq(normal) > 0.5f;
            }
        }

        private static bool HasCoverAtNormal(CollisionWorld world, ComponentLookup<RECONCoverSurface> coverSurfaces, Entity player, float3 position, float3 normal)
        {
            float3 direction = -math.normalizesafe(new float3(normal.x, 0f, normal.z));
            if (math.lengthsq(direction) < 0.5f) return false;
            const float distance = 0.95f;
            float3 chest = position + new float3(0f, 0.95f, 0f);
            var ray = new RaycastInput { Start = chest, End = chest + direction * distance,
                Filter = new CollisionFilter { BelongsTo = uint.MaxValue, CollidesWith = uint.MaxValue, GroupIndex = 0 } };
            using (var hits = new NativeList<RaycastHit>(4, Allocator.Temp))
            {
                if (!world.CastRay(ray, ref hits)) return false;
                int nearest = -1; float fraction = float.MaxValue;
                for (int i = 0; i < hits.Length; i++)
                {
                    if (hits[i].Entity == player || !coverSurfaces.HasComponent(hits[i].Entity) || hits[i].Fraction >= fraction) continue;
                    nearest = i; fraction = hits[i].Fraction;
                }
                if (nearest < 0) return false;
                float3 hitNormal = hits[nearest].SurfaceNormal;
                float3 flatNormal = math.normalizesafe(new float3(hitNormal.x, 0f, hitNormal.z));
                return math.abs(hitNormal.y) <= 0.25f && math.dot(flatNormal, math.normalizesafe(normal)) >= 0.65f;
            }
        }

        private static bool TryTransitionCoverCorner(
            CollisionWorld world, ComponentLookup<RECONCoverSurface> coverSurfaces, Entity player, float3 position, float3 desiredMove,
            float3 currentNormal, out float3 transitionedNormal)
        {
            transitionedNormal = currentNormal;
            float3 planarMove = math.normalizesafe(new float3(desiredMove.x, 0f, desiredMove.z));
            if (math.lengthsq(planarMove) < 0.25f)
                return false;

            // Probe slightly ahead of the player so the next wall can be found at an edge.
            float3 probePosition = position + planarMove * 0.35f;
            float3 flatNormal = math.normalizesafe(new float3(currentNormal.x, 0f, currentNormal.z));
            float3 leftCandidate = math.normalizesafe(math.mul(quaternion.RotateY(math.radians(90f)), flatNormal));
            float3 rightCandidate = math.normalizesafe(math.mul(quaternion.RotateY(math.radians(-90f)), flatNormal));

            // Only accept a near-perpendicular adjoining surface; this avoids treating
            // shallow wall irregularities as a corner transition.
            if (TryFindCoverNormal(world, coverSurfaces, player, probePosition, -leftCandidate, out float3 leftNormal) &&
                math.dot(leftNormal, leftCandidate) >= 0.65f)
            {
                transitionedNormal = leftNormal;
                return true;
            }

            if (TryFindCoverNormal(world, coverSurfaces, player, probePosition, -rightCandidate, out float3 rightNormal) &&
                math.dot(rightNormal, rightCandidate) >= 0.65f)
            {
                transitionedNormal = rightNormal;
                return true;
            }

            return false;
        }

        private static float3 ProjectAlongCover(float3 desiredMove, float3 normal)
        {
            float3 planar = new float3(desiredMove.x, 0f, desiredMove.z);
            float3 tangent = math.normalizesafe(math.cross(new float3(0f, 1f, 0f), normal));
            return math.lengthsq(tangent) < 0.5f ? float3.zero : tangent * math.dot(planar, tangent);
        }
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RECONPlayerInput>();
        }

        public void OnUpdate(ref SystemState state)
        {
            bool hasAircraftConfig = SystemAPI.TryGetSingleton<RECONAircraftDeploymentConfig>(out var aircraftConfig);
            bool hasPhysicsWorld = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physicsWorld);
            ComponentLookup<RECONCoverSurface> coverSurfaces = SystemAPI.GetComponentLookup<RECONCoverSurface>(true);
            float parachuteOpenHeight = hasAircraftConfig ? aircraftConfig.ParachuteOpenHeight : 120f;
            foreach (var (input, control, transform, deployment, settings, characterBody, movement, playerEntity) in
                     SystemAPI.Query<RefRO<RECONPlayerInput>, RefRW<RECONCharacterControllerControl>, RefRW<LocalTransform>,
                         RefRW<RECONAircraftPlayerState>, RefRW<RECONCharacterControllerSettings>, RefRW<KinematicCharacterBody>, RefRW<RECONPlayerMovementState>>()
                         .WithAll<Simulate, RECONCharacterControllerTag>()
                         .WithEntityAccess())
            {
                var command = input.ValueRO;
                var aircraft = deployment.ValueRW;
                var movementSettings = settings.ValueRW;
                var body = characterBody.ValueRW;
                var movementState = movement.ValueRW;
                if (aircraft.State != 0)
                {
                    movementState.IsInCover = false;
                    movementState.CoverNormal = float3.zero;
                    movementState.IsCrouching = false;
                }

                if (aircraft.State != 0 && !aircraft.HasOriginalMovementSettings)
                {
                    aircraft.OriginalGravity = movementSettings.Gravity;
                    aircraft.OriginalAirMaxSpeed = movementSettings.AirMaxSpeed;
                    aircraft.OriginalAirAcceleration = movementSettings.AirAcceleration;
                    aircraft.OriginalAirDrag = movementSettings.AirDrag;
                    aircraft.HasOriginalMovementSettings = true;
                }

                if (aircraft.State == 1)
                {
                    control.ValueRW.MoveVector = float3.zero;
                    control.ValueRW.Jump = false;
                    control.ValueRW.Sprint = false;
                    control.ValueRW.Crouch = false;
                    movementState.IsCrouching = false;
                    movementState.LeanDirection = 0;
                    movementSettings.Gravity = float3.zero;
                    movementSettings.AirMaxSpeed = 0f;
                    movementSettings.AirAcceleration = 0f;
                    movementSettings.AirDrag = 0f;
                    body.RelativeVelocity = float3.zero;
                    settings.ValueRW = movementSettings;
                    characterBody.ValueRW = body;
                    deployment.ValueRW = aircraft;
                    movement.ValueRW = movementState;
                    continue;
                }

                if (aircraft.State == 2 && transform.ValueRO.Position.y <= parachuteOpenHeight)
                {
                    aircraft.State = 3;
                    body.RelativeVelocity.y = -8.5f;
                }

                if (aircraft.State == 2 || aircraft.State == 3)
                {
                    movementSettings.Gravity = aircraft.State == 2
                        ? new float3(0f, -24f, 0f)
                        : float3.zero;
                    if (aircraft.State == 3)
                        body.RelativeVelocity.y = -8.5f;
                    movementSettings.AirMaxSpeed = aircraft.State == 2 ? 7f : 16f;
                    movementSettings.AirAcceleration = aircraft.State == 2 ? 12f : 22f;
                    movementSettings.AirDrag = aircraft.State == 2 ? 0f : 1.5f;
                    control.ValueRW.Jump = false;
                    control.ValueRW.Sprint = false;
                    control.ValueRW.Crouch = false;
                    var glideRotation = transform.ValueRO.Rotation;
                    if (math.abs(command.LookYaw) > 0.0001f)
                    {
                        glideRotation = math.normalize(math.mul(
                            glideRotation, quaternion.RotateY(math.radians(command.LookYaw))));
                        transform.ValueRW.Rotation = glideRotation;
                    }
                    float3 glideForward = math.mul(glideRotation, new float3(0f, 0f, 1f));
                    float3 glideRight = math.mul(glideRotation, new float3(1f, 0f, 0f));
                    control.ValueRW.MoveVector = math.normalizesafe(
                        glideRight * command.Move.x + glideForward * command.Move.y);
                    if (aircraft.State == 3 && body.IsGrounded)
                    {
                        float3 landingOffset = hasAircraftConfig
                            ? new float3(aircraftConfig.LandingCenter.x - transform.ValueRO.Position.x, 0f,
                                aircraftConfig.LandingCenter.z - transform.ValueRO.Position.z)
                            : float3.zero;
                        bool insideLandingBoundary = hasAircraftConfig &&
                            math.lengthsq(landingOffset) <= aircraftConfig.LandingRadius * aircraftConfig.LandingRadius;
                        if (insideLandingBoundary)
                        {
                            aircraft.State = 4;
                            aircraft.LandedRemaining = 1.25f;
                        }
                        else
                        {
                            // Outside the playable landing circle, keep the parachute active
                            // and guide the player inward instead of accepting an invalid touchdown.
                            control.ValueRW.MoveVector = math.normalizesafe(landingOffset);
                            body.RelativeVelocity.y = -2f;
                        }
                    }
                }

                if (aircraft.State == 4)
                {
                    aircraft.LandedRemaining = math.max(0f, aircraft.LandedRemaining - SystemAPI.Time.DeltaTime);
                    movementSettings.Gravity = float3.zero;
                    movementSettings.AirMaxSpeed = 0f;
                    movementSettings.AirAcceleration = 0f;
                    movementSettings.AirDrag = 0f;
                    body.RelativeVelocity = float3.zero;
                    control.ValueRW.MoveVector = float3.zero;
                    control.ValueRW.Jump = false;
                    if (aircraft.LandedRemaining <= 0f)
                        aircraft.State = 0;
                }

                if (aircraft.State == 0 && aircraft.HasOriginalMovementSettings)
                {
                    movementSettings.Gravity = aircraft.OriginalGravity;
                    movementSettings.AirMaxSpeed = aircraft.OriginalAirMaxSpeed;
                    movementSettings.AirAcceleration = aircraft.OriginalAirAcceleration;
                    movementSettings.AirDrag = aircraft.OriginalAirDrag;
                    aircraft.HasOriginalMovementSettings = false;
                }

                if (aircraft.State == 0)
                {
                    var rotation = transform.ValueRO.Rotation;
                    if (math.abs(command.LookYaw) > 0.0001f)
                    {
                        rotation = math.normalize(math.mul(
                            rotation, quaternion.RotateY(math.radians(command.LookYaw))));
                        transform.ValueRW.Rotation = rotation;
                    }

                    float3 forward = math.mul(rotation, new float3(0f, 0f, 1f));
                    float3 right = math.mul(rotation, new float3(1f, 0f, 0f));
                    float3 move = forward * command.Move.y + right * command.Move.x;
                    float3 desiredMove = math.normalizesafe(math.clamp(move, -1f, 1f));
                    if (command.StanceToggle.IsSet())
                    {
                        if (movementState.IsInCover)
                        {
                            // Leaving cover keeps the lower crouched stance.
                            movementState.IsInCover = false;
                            movementState.CoverNormal = float3.zero;
                            movementState.IsCrouching = true;
                        }
                        else if (!movementState.IsCrouching)
                        {
                            movementState.IsCrouching = true;
                        }
                        else if (hasPhysicsWorld && TryFindCoverNormal(physicsWorld.CollisionWorld, coverSurfaces,
                            playerEntity, transform.ValueRO.Position, forward, out float3 foundNormal))
                        {
                            movementState.IsInCover = true;
                            movementState.CoverNormal = foundNormal;
                        }
                        else
                        {
                            movementState.IsCrouching = false;
                        }
                    }
                    if (movementState.IsInCover)
                    {
                        bool hasCurrentCover = hasPhysicsWorld && HasCoverAtNormal(
                            physicsWorld.CollisionWorld, coverSurfaces, playerEntity, transform.ValueRO.Position,
                            movementState.CoverNormal);
                        if (!hasCurrentCover)
                        {
                            bool transitioned = hasPhysicsWorld && TryTransitionCoverCorner(
                                physicsWorld.CollisionWorld, coverSurfaces, playerEntity, transform.ValueRO.Position,
                                desiredMove, movementState.CoverNormal, out float3 nextCoverNormal);
                            if (transitioned)
                            {
                                movementState.CoverNormal = nextCoverNormal;
                                movementState.CoverTransitionSequence++;
                                desiredMove = ProjectAlongCover(desiredMove, nextCoverNormal);
                            }
                            else
                            {
                                movementState.IsInCover = false;
                                movementState.CoverNormal = float3.zero;
                                movementState.IsCrouching = true;
                            }
                        }
                        else desiredMove = ProjectAlongCover(desiredMove, movementState.CoverNormal);
                    }
                    else if (hasPhysicsWorld)
                    {
                        desiredMove = ProjectMovementAlongCover(physicsWorld.CollisionWorld,
                            playerEntity, transform.ValueRO.Position, desiredMove);
                    }
                    if (movementState.IsInCover && math.lengthsq(movementState.CoverNormal) > 0.5f)
                    {
                        // Face the wall while in cover. Because CoverNormal is Ghost-replicated,
                        // predicted clients and the server converge on the same corner-facing target.
                        float3 coverForward = -math.normalizesafe(
                            new float3(movementState.CoverNormal.x, 0f, movementState.CoverNormal.z));
                        quaternion targetCoverRotation = quaternion.LookRotationSafe(
                            coverForward, new float3(0f, 1f, 0f));
                        quaternion currentRotation = transform.ValueRO.Rotation;
                        float dot = math.clamp(math.abs(math.dot(currentRotation.value, targetCoverRotation.value)), 0f, 1f);
                        float angleDegrees = math.degrees(2f * math.acos(dot));
                        float turnDegrees = 540f * SystemAPI.Time.DeltaTime;
                        float turnFraction = angleDegrees <= 0.01f ? 1f : math.saturate(turnDegrees / angleDegrees);
                        transform.ValueRW.Rotation = math.normalize(math.slerp(
                            currentRotation, targetCoverRotation, turnFraction));
                    }

                    control.ValueRW.MoveVector = desiredMove;
                    control.ValueRW.Jump = command.Jump.IsSet;
                    control.ValueRW.Sprint = command.Sprint;
                    control.ValueRW.Crouch = movementState.IsCrouching;
                    movementState.LeanDirection = command.AimHeld ? (sbyte)math.clamp((int)command.LeanDirection, -1, 1) : (sbyte)0;
                }

                settings.ValueRW = movementSettings;
                characterBody.ValueRW = body;
                deployment.ValueRW = aircraft;
                movement.ValueRW = movementState;
            }
        }
    }
}
