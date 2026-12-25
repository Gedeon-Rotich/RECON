using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>Continuously copies authoritative Ghost state into the server-only admission roster.</summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(PredictedSimulationSystemGroup))]
    public partial struct RECONServerPlayerRecoverySnapshotSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RECONAdmissionRosterStatus>();
            state.RequireForUpdate<RECONMatchAdmissionEntry>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<RECONAdmissionRosterStatus>(out var status) || status.State != 2 ||
                !SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out var roster)) return;
            foreach (var (owner, vitals, inventory, stats, weapon, movement, transform) in
                     SystemAPI.Query<RefRO<GhostOwner>, RefRO<RECONPlayerVitals>, RefRO<RECONWeaponInventory>,
                         RefRO<RECONCombatStats>, RefRO<RECONWeaponState>, RefRO<RECONPlayerMovementState>,
                         RefRO<LocalTransform>>().WithAll<RECONPlayerTag>())
            {
                int networkId = owner.ValueRO.NetworkId;
                if (networkId <= 0) continue;
                for (int i = 0; i < roster.Length; i++)
                {
                    var entry = roster[i];
                    if (entry.NetworkId != networkId || !entry.IsAdmitted) continue;
                    entry.RecoverySnapshot = new RECONPlayerRecoverySnapshot
                    {
                        Vitals = vitals.ValueRO, Inventory = inventory.ValueRO, CombatStats = stats.ValueRO,
                        WeaponState = weapon.ValueRO, Movement = movement.ValueRO, Transform = transform.ValueRO
                    };
                    entry.HasRecoverySnapshot = true;
                    entry.RecoveryWasEliminated = vitals.ValueRO.IsEliminated;
                    roster[i] = entry;
                    break;
                }
            }
        }
    }
}