using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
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

                var seat = state.EntityManager.GetComponentData<RECONVehicleDriverSeat>(vehicle);
                if (seat.DriverNetworkId != owner.ValueRO.NetworkId)
                    continue;

                var config = state.EntityManager.GetComponentData<RECONVehicleDriveConfig>(vehicle);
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

                if (handbrake)
                    targetSpeed = 0f;

                float rate = handbrake ? config.BrakeDeceleration :
                    math.abs(throttle) > 0.05f ? config.Acceleration : config.CoastDeceleration;
                float speed = math.move_towards(snapshot.Speed, targetSpeed, rate * dt);
                float speedRatio = math.clamp(math.abs(speed) / math.max(1f, config.ForwardSpeed), 0f, 1f);

                // Steering authority fades at very low speed and reverses naturally when backing up.
                float yaw = steering * config.SteeringDegreesPerSecond * speedRatio *
                            math.sign(math.abs(speed) < 0.05f ? 0f : speed) * dt;
                transform.Rotation = math.normalize(math.mul(transform.Rotation,
                    quaternion.RotateY(math.radians(yaw))));
                float3 forward = math.mul(transform.Rotation, new float3(0f, 0f, 1f));
                transform.Position += forward * speed * dt;

                snapshot.Speed = speed;
                snapshot.SteeringInput = steering;
                state.EntityManager.SetComponentData(vehicle, transform);
                state.EntityManager.SetComponentData(vehicle, snapshot);
            }
        }
    }
}
