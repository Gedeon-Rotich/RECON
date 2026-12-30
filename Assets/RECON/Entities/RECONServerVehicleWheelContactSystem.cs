using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Samples each baked wheel hub against the server physics world.
    /// It estimates spring/damper support load for diagnostics; it does not apply forces.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerVehicleDriveSystem))]
    public partial struct RECONServerVehicleWheelContactSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physicsWorld))
                return;

            float dt = SystemAPI.Time.DeltaTime;
            if (dt <= 0f)
                return;

            foreach (var (wheels, entity) in
                     SystemAPI.Query<DynamicBuffer<RECONVehicleWheelContact>>()
                         .WithAll<RECONVehicleTag>()
                         .WithEntityAccess())
            {
                if (!state.EntityManager.HasComponent<RECONVehicleWheelSetupStatus>(entity) ||
                    !state.EntityManager.GetComponentData<RECONVehicleWheelSetupStatus>(entity).IsValid ||
                    wheels.Length != 4)
                    continue;

                for (int i = 0; i < wheels.Length; i++)
                {
                    var wheel = wheels[i];
                    wheel.IsGrounded = false;
                    wheel.PreviousCompression = wheel.Compression;
                    wheel.Compression = 0f;
                    wheel.CompressionVelocity = 0f;
                    wheel.EstimatedSupportForce = 0f;
                    wheel.GroundNormal = new float3(0f, 1f, 0f);

                    if (wheel.AnchorEntity == Entity.Null ||
                        !state.EntityManager.Exists(wheel.AnchorEntity) ||
                        !state.EntityManager.HasComponent<LocalToWorld>(wheel.AnchorEntity))
                    {
                        wheels[i] = wheel;
                        continue;
                    }

                    float3 hubPosition =
                        state.EntityManager.GetComponentData<LocalToWorld>(wheel.AnchorEntity).Position;
                    float castLength = wheel.Radius + wheel.SuspensionRestLength +
                                       wheel.SuspensionTravel + 0.15f;
                    var ray = new RaycastInput
                    {
                        Start = hubPosition + new float3(0f, 0.1f, 0f),
                        End = hubPosition - new float3(0f, castLength, 0f),
                        Filter = CollisionFilter.Default
                    };

                    if (physicsWorld.CollisionWorld.CastRay(ray, out Unity.Physics.RaycastHit hit) &&
                        hit.SurfaceNormal.y > 0.15f && hit.Entity != Entity.Null)
                    {
                        float hubToGround = math.distance(hubPosition, hit.Position);
                        float compression = wheel.SuspensionRestLength -
                                            (hubToGround - wheel.Radius);
                        wheel.Compression = math.clamp(compression, 0f, wheel.SuspensionTravel);
                        wheel.CompressionVelocity = (wheel.Compression - wheel.PreviousCompression) / dt;
                        wheel.EstimatedSupportForce = math.max(0f,
                            wheel.SpringStiffness * wheel.Compression +
                            wheel.DamperStrength * wheel.CompressionVelocity);
                        wheel.IsGrounded = hubToGround <=
                            wheel.Radius + wheel.SuspensionRestLength + wheel.SuspensionTravel;
                        wheel.GroundNormal =
                            math.normalizesafe(hit.SurfaceNormal, new float3(0f, 1f, 0f));
                    }

                    wheels[i] = wheel;
                }
            }
        }
    }
}
