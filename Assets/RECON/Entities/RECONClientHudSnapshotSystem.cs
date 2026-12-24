using System;
using Unity.Entities;
using Unity.Netcode;

namespace RECON
{
    /// <summary>Read-only snapshot of the locally owned, server-replicated player Ghost.</summary>
    public struct RECONClientHudSnapshot
    {
        public int Health;
        public int MaxHealth;
        public int Armor;
        public int MaxArmor;
        public int MagazineAmmo;
        public int ReserveAmmo;
        public bool IsReloading;
        public bool IsEliminated;
        public int Kills;
        public float DamageDealt;
        public float DamageReceived;
    }

    /// <summary>
    /// Client-only bridge from replicated Ghost components to ordinary uGUI.
    /// It never writes gameplay components or decides combat outcomes.
    /// </summary>
    public static class RECONClientHudEvents
    {
        public static event Action<RECONClientHudSnapshot> SnapshotUpdated;

        internal static void Publish(RECONClientHudSnapshot snapshot)
        {
            SnapshotUpdated?.Invoke(snapshot);
        }
    }
}

namespace RECON.Entities
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct RECONClientHudSnapshotSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RECONPlayerTag>();
        }

        public void OnUpdate(ref SystemState state)
        {
            foreach (var (vitals, weapon, combat) in
                     SystemAPI.Query<
                         RefRO<RECONPlayerVitals>,
                         RefRO<RECONWeaponState>,
                         RefRO<RECONCombatStats>>()
                         .WithAll<RECONPlayerTag, GhostOwnerIsLocal>())
            {
                var health = vitals.ValueRO;
                var ammo = weapon.ValueRO;
                var stats = combat.ValueRO;

                RECONClientHudEvents.Publish(new RECONClientHudSnapshot
                {
                    Health = health.Health,
                    MaxHealth = health.MaxHealth,
                    Armor = health.Armor,
                    MaxArmor = health.MaxArmor,
                    MagazineAmmo = ammo.MagazineAmmo,
                    ReserveAmmo = ammo.ReserveAmmo,
                    IsReloading = ammo.IsReloading,
                    IsEliminated = health.IsEliminated,
                    Kills = stats.Kills,
                    DamageDealt = stats.DamageDealt,
                    DamageReceived = health.DamageReceived
                });

                // There should be exactly one locally owned player Ghost.
                break;
            }
        }
    }
}
