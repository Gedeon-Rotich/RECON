using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;

namespace RECON.Entities
{
    /// <summary>
    /// Validates horn requests against the server-owned driver-seat assignment.
    /// A client request contains no vehicle entity, driver ID, sequence or duration.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    public partial struct RECONServerVehicleHornSystem : ISystem
    {
        private const float HornCooldownSeconds = 0.85f;
        private const float HornDurationSeconds = 0.65f;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            float now = (float)SystemAPI.Time.ElapsedTime;

            foreach (var (input, vitals, match, owner, driverLink) in
                     SystemAPI.Query<RefRO<RECONPlayerInput>, RefRO<RECONPlayerVitals>,
                         RefRO<RECONMatchRuntime>, RefRO<GhostOwner>, RefRO<RECONVehicleDriverLink>>()
                         .WithAll<Simulate, RECONPlayerTag>())
            {
                if (!input.ValueRO.VehicleHorn.IsSet ||
                    match.ValueRO.State != 2 ||
                    vitals.ValueRO.IsEliminated ||
                    vitals.ValueRO.Health <= 0)
                    continue;

                Entity vehicle = driverLink.ValueRO.VehicleEntity;
                if (vehicle == Entity.Null || !state.EntityManager.Exists(vehicle) ||
                    !state.EntityManager.HasComponent<RECONVehicleDriverSeat>(vehicle) ||
                    !state.EntityManager.HasComponent<RECONVehicleReplicatedState>(vehicle))
                    continue;

                var seat = state.EntityManager.GetComponentData<RECONVehicleDriverSeat>(vehicle);
                var replicated = state.EntityManager.GetComponentData<RECONVehicleReplicatedState>(vehicle);

                // A stale player link or a seat reassignment must never authorize the old driver.
                if (seat.DriverNetworkId == 0 || seat.DriverNetworkId != owner.ValueRO.NetworkId ||
                    replicated.IsDestroyed || now < seat.NextHornAllowedTime)
                    continue;

                seat.NextHornAllowedTime = now + HornCooldownSeconds;
                replicated.HornSequence = replicated.HornSequence == uint.MaxValue
                    ? 1u : replicated.HornSequence + 1u;
                replicated.HornDurationSeconds = HornDurationSeconds;

                state.EntityManager.SetComponentData(vehicle, seat);
                state.EntityManager.SetComponentData(vehicle, replicated);
            }
        }
    }
}
