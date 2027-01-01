using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;

namespace RECON.Entities
{
    /// <summary>
    /// Checks that a vehicle root has the minimum Unity Physics components
    /// required before dynamic suspension integration can be enabled.
    /// This system does not add components or apply forces.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial struct RECONServerVehiclePhysicsReadinessSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            foreach (var (readiness, entity) in
                     SystemAPI.Query<RefRW<RECONVehiclePhysicsReadiness>>()
                         .WithAll<RECONVehicleTag>()
                         .WithEntityAccess())
            {
                byte missing = 0;
                if (!state.EntityManager.HasComponent<PhysicsMass>(entity))
                    missing |= 1;
                if (!state.EntityManager.HasComponent<PhysicsVelocity>(entity))
                    missing |= 2;
                if (!state.EntityManager.HasComponent<PhysicsCollider>(entity))
                {
                    missing |= 4;
                }
                else
                {
                    PhysicsCollider collider = state.EntityManager.GetComponentData<PhysicsCollider>(entity);
                    if (!collider.Value.IsCreated)
                        missing |= 16;
                }

                if (state.EntityManager.HasComponent<PhysicsMass>(entity))
                {
                    PhysicsMass mass = state.EntityManager.GetComponentData<PhysicsMass>(entity);
                    if (!math.isfinite(mass.InverseMass) || mass.InverseMass <= 0f ||
                        !math.all(math.isfinite(mass.InverseInertia)) ||
                        math.any(mass.InverseInertia < 0f))
                        missing |= 8;
                }

                if (state.EntityManager.HasComponent<PhysicsVelocity>(entity))
                {
                    PhysicsVelocity velocity = state.EntityManager.GetComponentData<PhysicsVelocity>(entity);
                    if (!math.all(math.isfinite(velocity.Linear)) ||
                        !math.all(math.isfinite(velocity.Angular)))
                        missing |= 32;
                }

                readiness.ValueRW.MissingRequirements = missing;
                readiness.ValueRW.IsReady = missing == 0;

                // A vehicle starts under the kinematic controller. Passing preflight
                // transfers it to a safe inactive state, never directly into dynamic motion.
                // If a previously accepted body becomes invalid, fail closed rather than
                // silently re-enabling transform writes against a possibly active physics body.
                if (state.EntityManager.HasComponent<RECONVehicleMotionAuthorityState>(entity))
                {
                    var authority = state.EntityManager.GetComponentData<RECONVehicleMotionAuthorityState>(entity);
                    authority.LastMissingRequirements = missing;
                    if (missing == 0 && authority.Mode == RECONVehicleMotionAuthority.Kinematic)
                        authority.Mode = RECONVehicleMotionAuthority.ReadyInactive;
                    else if (missing != 0 && authority.Mode != RECONVehicleMotionAuthority.Kinematic)
                        authority.Mode = RECONVehicleMotionAuthority.Faulted;
                    state.EntityManager.SetComponentData(entity, authority);
                }
            }
        }
    }
}
