using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Collects local keyboard and RECON mobile HUD input for the locally owned Ghost.
    /// Input is captured in Netcode's input group and sent through its command stream.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(GhostInputSystemGroup))]
    public partial struct RECONPlayerInputSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            foreach (var (input, config) in
                     SystemAPI.Query<RefRW<RECONPlayerInput>, RefRO<RECONPlayerMovementConfig>>()
                         .WithAll<GhostOwnerIsLocal>())
            {
                float2 move = new float2(
                    Input.GetAxisRaw("Horizontal"),
                    Input.GetAxisRaw("Vertical"));

                Vector2 mobileMove = RECON.MobileInput.Move;
                if (mobileMove.sqrMagnitude > 0.0001f)
                    move = new float2(mobileMove.x, mobileMove.y);

                move = math.normalizesafe(math.clamp(move, -1f, 1f));

                float mobileYaw = RECON.MobileInput.Look.x * config.ValueRO.LookSensitivity;
                float mouseYaw = Input.GetAxisRaw("Mouse X") * 2.5f;

                input.ValueRW.Move = move;
                input.ValueRW.LookYaw = mobileYaw + mouseYaw;
                input.ValueRW.Jump = default;
                if (RECON.MobileInput.JumpPressed || Input.GetKeyDown(KeyCode.Space))
                    input.ValueRW.Jump.Set();
                input.ValueRW.StanceToggle = default;
                if (RECON.MobileInput.StanceTogglePressed || Input.GetKeyDown(KeyCode.C))
                    input.ValueRW.StanceToggle.Set();
                input.ValueRW.VehicleInteract = default;
                if (RECON.MobileInput.VehicleInteractPressed || Input.GetKeyDown(KeyCode.V))
                    input.ValueRW.VehicleInteract.Set();
                input.ValueRW.AircraftJump = default;
                if (RECON.MobileInput.AircraftJumpPressed || Input.GetKeyDown(KeyCode.J))
                    input.ValueRW.AircraftJump.Set();
                input.ValueRW.SponsorRedeploy = default;
                input.ValueRW.SponsorRedeployTargetNetworkId = RECON.MobileInput.SponsorRedeployTargetNetworkId;
                if (RECON.MobileInput.SponsorRedeployPressed)
                    input.ValueRW.SponsorRedeploy.Set();
                input.ValueRW.Sprint =
                    RECON.MobileInput.SprintHeld || Input.GetKey(KeyCode.LeftShift);
                float leanInput = RECON.MobileInput.LeanDirection;
                if (leanInput == 0f)
                {
                    if (Input.GetKey(KeyCode.Q)) leanInput = -1f;
                    else if (Input.GetKey(KeyCode.E)) leanInput = 1f;
                }
                input.ValueRW.LeanDirection = (sbyte)math.clamp((int)math.round(leanInput), -1, 1);
                input.ValueRW.FireHeld =
                    RECON.MobileInput.FireHeld || Input.GetButton("Fire1");
                input.ValueRW.AimHeld =
                    RECON.MobileInput.AimHeld || Input.GetMouseButton(1);
                input.ValueRW.AimPitchDegrees =
                    math.clamp(RECON.RECONEntityThirdPersonCamera.LocalPitchDegrees, -70f, 70f);
                input.ValueRW.Reload = default;
                if (RECON.MobileInput.ReloadPressed || Input.GetKeyDown(KeyCode.R))
                    input.ValueRW.Reload.Set();
                input.ValueRW.Pickup = default;
                if (RECON.MobileInput.PickupPressed || Input.GetKeyDown(KeyCode.E))
                    input.ValueRW.Pickup.Set();
                input.ValueRW.DropWeapon = default;
                if (RECON.MobileInput.DropWeaponPressed || Input.GetKeyDown(KeyCode.G))
                    input.ValueRW.DropWeapon.Set();
                input.ValueRW.UseHeal = default;
                if (RECON.MobileInput.UseHealPressed || Input.GetKeyDown(KeyCode.H))
                    input.ValueRW.UseHeal.Set();
                input.ValueRW.ThrowGrenade = default;
                input.ValueRW.DisarmMine = default;
                if (RECON.MobileInput.DisarmMinePressed || Input.GetKeyDown(KeyCode.F))
                    input.ValueRW.DisarmMine.Set();
                input.ValueRW.DeployTripwire = default;
                if (RECON.MobileInput.DeployTripwirePressed || Input.GetKeyDown(KeyCode.O)) input.ValueRW.DeployTripwire.Set();
                input.ValueRW.DeployBarricade = default;
                if (RECON.MobileInput.DeployBarricadePressed || Input.GetKeyDown(KeyCode.P)) input.ValueRW.DeployBarricade.Set();
                input.ValueRW.InteractDoor = default;
                if (RECON.MobileInput.DoorInteractPressed || Input.GetKeyDown(KeyCode.K)) input.ValueRW.InteractDoor.Set();
                input.ValueRW.OpenSupplyDrop = default;
                if (RECON.MobileInput.OpenSupplyDropPressed || Input.GetKeyDown(KeyCode.B)) input.ValueRW.OpenSupplyDrop.Set();
                input.ValueRW.GrenadeHeld =
                    RECON.MobileInput.GrenadeHeld || Input.GetKey(KeyCode.T);
                input.ValueRW.SmokeGrenadeHeld =
                    RECON.MobileInput.SmokeGrenadeHeld || Input.GetKey(KeyCode.Y);
                input.ValueRW.FlashbangHeld =
                    RECON.MobileInput.FlashbangHeld || Input.GetKey(KeyCode.U);
                input.ValueRW.ProximityMineHeld =
                    RECON.MobileInput.ProximityMineHeld || Input.GetKey(KeyCode.I);
                input.ValueRW.WeaponSlotRequest = RECON.MobileInput.WeaponSlotPressed;
                if (Input.GetKeyDown(KeyCode.Alpha1)) input.ValueRW.WeaponSlotRequest = 0;
                if (Input.GetKeyDown(KeyCode.Alpha2)) input.ValueRW.WeaponSlotRequest = 1;
                if (Input.GetKeyDown(KeyCode.Alpha3)) input.ValueRW.WeaponSlotRequest = 2;
            }
        }
    }

    /// <summary>
    /// Predicted, deterministic basic locomotion. The same input is simulated by
    /// the owning client and server so Netcode can reconcile predicted transforms.
    /// Collision/ground probing will be added with the ECS physics integration.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    public partial struct RECONPlayerMovementSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float deltaTime = SystemAPI.Time.DeltaTime;
            if (deltaTime <= 0f)
                return;
            bool hasAircraftConfig = SystemAPI.TryGetSingleton<RECONAircraftDeploymentConfig>(out var aircraftConfig);

            foreach (var (input, movement, deployment, config, transform) in
                     SystemAPI.Query<
                         RefRO<RECONPlayerInput>,
                         RefRW<RECONPlayerMovementState>,
                         RefRW<RECONAircraftPlayerState>,
                         RefRO<RECONPlayerMovementConfig>,
                         RefRW<LocalTransform>>()
                         .WithAll<Simulate>()
                         .WithNone<RECONCharacterControllerTag>())
            {
                var settings = config.ValueRO;
                var command = input.ValueRO;
                var movementState = movement.ValueRW;
                var deploymentState = deployment.ValueRW;
                var localTransform = transform.ValueRW;

                // The authoritative server drives seated transforms; this replicated flag
                // prevents the owning client from applying normal locomotion while seated.
                if (movementState.IsInVehicle)
                {
                    movementState.VerticalVelocity = 0f;
                    movementState.IsGrounded = false;
                    movementState.IsCrouching = false;
                    movementState.IsInCover = false;
                    movement.ValueRW = movementState;
                    continue;
                }

                if (deploymentState.State == 1)
                {
                    movementState.IsGrounded = false;
                    movement.ValueRW = movementState;
                    continue;
                }

                if (deploymentState.State == 2 || deploymentState.State == 3)
                {
                    if (math.abs(command.LookYaw) > 0.0001f)
                        localTransform.Rotation = math.normalize(math.mul(localTransform.Rotation,
                            quaternion.RotateY(math.radians(command.LookYaw))));
                    float3 glideForward = math.mul(localTransform.Rotation, new float3(0f, 0f, 1f));
                    float3 glideRight = math.mul(localTransform.Rotation, new float3(1f, 0f, 0f));
                    float glideSpeed = deploymentState.State == 3 ? 16f : 7f;
                    float3 glideMove = math.normalizesafe(glideRight * command.Move.x + glideForward * command.Move.y) * glideSpeed;
                    localTransform.Position += glideMove * deltaTime;
                    if (deploymentState.State == 2)
                    {
                        movementState.VerticalVelocity = math.max(-55f,
                            movementState.VerticalVelocity - 24f * deltaTime);
                        if (localTransform.Position.y <= (hasAircraftConfig ? aircraftConfig.ParachuteOpenHeight : 120f))
                        {
                            deploymentState.State = 3;
                            movementState.VerticalVelocity = -8.5f;
                        }
                    }
                    else
                    {
                        movementState.VerticalVelocity = -8.5f;
                    }
                    localTransform.Position.y += movementState.VerticalVelocity * deltaTime;
                    if (localTransform.Position.y <= settings.GroundHeight)
                    {
                        localTransform.Position.y = settings.GroundHeight;
                        movementState.VerticalVelocity = 0f;
                        movementState.IsGrounded = true;
                        float3 landingOffset = hasAircraftConfig
                            ? new float3(aircraftConfig.LandingCenter.x - localTransform.Position.x, 0f,
                                aircraftConfig.LandingCenter.z - localTransform.Position.z)
                            : float3.zero;
                        bool insideLandingBoundary = hasAircraftConfig &&
                            math.lengthsq(landingOffset) <= aircraftConfig.LandingRadius * aircraftConfig.LandingRadius;
                        if (insideLandingBoundary)
                        {
                            deploymentState.State = 4;
                            deploymentState.LandedRemaining = 1.25f;
                        }
                        else
                        {
                            float3 correction = math.normalizesafe(landingOffset);
                            localTransform.Position += correction * 8f * deltaTime;
                            movementState.VerticalVelocity = -2f;
                            movementState.IsGrounded = false;
                        }
                    }
                    else
                    {
                        movementState.IsGrounded = false;
                    }
                    movementState.IsCrouching = false;
                    movement.ValueRW = movementState;
                    deployment.ValueRW = deploymentState;
                    transform.ValueRW = localTransform;
                    continue;
                }

                if (deploymentState.State == 4)
                {
                    deploymentState.LandedRemaining = math.max(0f, deploymentState.LandedRemaining - deltaTime);
                    if (deploymentState.LandedRemaining <= 0f)
                        deploymentState.State = 0;
                    deployment.ValueRW = deploymentState;
                    if (deploymentState.State == 4)
                        continue;
                }

                // Apply camera-look yaw before calculating camera-relative movement.
                if (math.abs(command.LookYaw) > 0.0001f)
                {
                    localTransform.Rotation = math.normalize(math.mul(
                        localTransform.Rotation,
                        quaternion.RotateY(math.radians(command.LookYaw))));
                }

                float3 forward = math.mul(localTransform.Rotation, new float3(0f, 0f, 1f));
                float3 right = math.mul(localTransform.Rotation, new float3(1f, 0f, 0f));
                float3 planarMove = right * command.Move.x + forward * command.Move.y;
                if (command.StanceToggle.IsSet())
                {
                    if (movementState.IsInCover)
                    {
                        movementState.IsInCover = false;
                        movementState.CoverNormal = float3.zero;
                        movementState.IsCrouching = true;
                    }
                    else
                    {
                        movementState.IsCrouching = !movementState.IsCrouching;
                    }
                }

                planarMove = math.normalizesafe(planarMove) *
                    (movementState.IsCrouching
                        ? settings.CrouchSpeed
                        : command.Sprint ? settings.SprintSpeed : settings.WalkSpeed);

                localTransform.Position += planarMove * deltaTime;
                movementState.LeanDirection = command.AimHeld ? (sbyte)math.clamp((int)command.LeanDirection, -1, 1) : (sbyte)0;

                bool grounded = localTransform.Position.y <= settings.GroundHeight + 0.001f;
                if (grounded)
                {
                    localTransform.Position.y = settings.GroundHeight;
                    movementState.VerticalVelocity = 0f;
                }

                if (grounded && command.Jump.IsSet && settings.Gravity > 0f)
                {
                    movementState.VerticalVelocity =
                        math.sqrt(settings.JumpHeight * 2f * settings.Gravity);
                    grounded = false;
                }

                if (!grounded)
                {
                    movementState.VerticalVelocity -= settings.Gravity * deltaTime;
                    localTransform.Position.y += movementState.VerticalVelocity * deltaTime;

                    if (localTransform.Position.y <= settings.GroundHeight)
                    {
                        localTransform.Position.y = settings.GroundHeight;
                        movementState.VerticalVelocity = 0f;
                        grounded = true;
                    }
                }

                movementState.IsGrounded = grounded;
                movement.ValueRW = movementState;
                transform.ValueRW = localTransform;
            }
        }
    }
}
