using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Physics;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Server-authoritative hitscan weapon simulation.
    /// Clients send held-fire/reload input only; the server owns ammo, cadence,
    /// collision queries, damage, eliminations and combat totals.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(PredictedFixedStepSimulationSystemGroup))]
    public partial struct RECONServerWeaponSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }

        public void OnUpdate(ref SystemState state)
        {
            float now = (float)SystemAPI.Time.ElapsedTime;
            var collisionWorld = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;

            foreach (var (input, config, weapon, combat, shooterVitals, matchRuntime, transform, shooterOwner, shooterEntity) in
                     SystemAPI.Query<
                             RefRO<RECONPlayerInput>,
                             RefRO<RECONWeaponConfig>,
                             RefRW<RECONWeaponState>,
                             RefRW<RECONCombatStats>,
                             RefRO<RECONPlayerVitals>,
                             RefRO<RECONMatchRuntime>,
                             RefRO<LocalTransform>,
                             RefRO<GhostOwner>>()
                         .WithAll<Simulate, RECONPlayerTag>()
                         .WithEntityAccess())
            {
                var weaponState = weapon.ValueRW;
                var weaponConfig = config.ValueRO;
                var command = input.ValueRO;

                // Weapons are disabled until the server starts the match and after completion.
                if (matchRuntime.ValueRO.State != 2 ||
                    shooterVitals.ValueRO.IsEliminated || shooterVitals.ValueRO.Health <= 0)
                {
                    weapon.ValueRW = weaponState;
                    continue;
                }

                // Complete reloads on the server clock. Client timers are never trusted.
                if (weaponState.IsReloading && now >= weaponState.ReloadEndTime)
                {
                    int needed = math.max(0, weaponConfig.MagazineCapacity - weaponState.MagazineAmmo);
                    int loaded = math.min(needed, weaponState.ReserveAmmo);
                    weaponState.MagazineAmmo += loaded;
                    weaponState.ReserveAmmo -= loaded;
                    weaponState.IsReloading = false;
                    weaponState.ReloadEndTime = 0f;
                }

                // A reload request is a one-shot Netcode InputEvent.
                if (command.Reload.IsSet && !weaponState.IsReloading &&
                    weaponState.MagazineAmmo < weaponConfig.MagazineCapacity &&
                    weaponState.ReserveAmmo > 0)
                {
                    weaponState.IsReloading = true;
                    weaponState.ReloadEndTime = now + weaponConfig.ReloadDuration;
                }

                if (weaponState.IsReloading && now >= weaponState.ReloadEndTime)
                {
                    int needed = math.max(0, weaponConfig.MagazineCapacity - weaponState.MagazineAmmo);
                    int loaded = math.min(needed, weaponState.ReserveAmmo);
                    weaponState.MagazineAmmo += loaded;
                    weaponState.ReserveAmmo -= loaded;
                    weaponState.IsReloading = false;
                    weaponState.ReloadEndTime = 0f;
                }

                bool canFire = command.FireHeld &&
                    !weaponState.IsReloading &&
                    weaponState.MagazineAmmo > 0 &&
                    now >= weaponState.NextAllowedShotTime &&
                    weaponConfig.Damage > 0f;

                if (canFire)
                {
                    weaponState.MagazineAmmo--;
                    weaponState.NextAllowedShotTime = now + 1f / math.max(0.1f, weaponConfig.FireRate);

                    // Server derives yaw from its authoritative transform and clamps pitch.
                    float pitch = math.radians(math.clamp(command.AimPitchDegrees, -70f, 70f));
                    quaternion pitchRotation = quaternion.RotateX(pitch);
                    float3 localForward = math.mul(pitchRotation, new float3(0f, 0f, 1f));
                    float3 direction = math.normalizesafe(math.mul(transform.ValueRO.Rotation, localForward));
                    float3 origin = transform.ValueRO.Position + new float3(0f, 1.45f, 0f);

                    var ray = new RaycastInput
                    {
                        Start = origin,
                        End = origin + direction * math.max(0.1f, weaponConfig.Range),
                        Filter = new CollisionFilter
                        {
                            BelongsTo = uint.MaxValue,
                            CollidesWith = uint.MaxValue,
                            GroupIndex = 0
                        }
                    };

                    // Gather hits so the shooter's own capsule can be ignored while
                    // nearer walls still correctly block shots at players behind them.
                    using (var hits = new NativeList<RaycastHit>(4, Allocator.Temp))
                    {
                        if (collisionWorld.CastRay(ray, ref hits))
                        {
                            int closestIndex = -1;
                            float closestFraction = float.MaxValue;

                            for (int i = 0; i < hits.Length; i++)
                            {
                                var candidate = hits[i];
                                if (candidate.Entity == shooterEntity)
                                    continue;

                                if (candidate.Fraction < closestFraction)
                                {
                                    closestFraction = candidate.Fraction;
                                    closestIndex = i;
                                }
                            }

                            if (closestIndex >= 0)
                            {
                                Entity hitEntity = hits[closestIndex].Entity;

                                // Static level geometry blocks the ray but has no player vitals.
                                if (hitEntity != Entity.Null &&
                                    SystemAPI.HasComponent<RECONPlayerVitals>(hitEntity))
                                {
                                    var targetVitals = SystemAPI.GetComponentRW<RECONPlayerVitals>(hitEntity);
                                    var vitals = targetVitals.ValueRO;

                                    if (!vitals.IsEliminated && vitals.Health > 0)
                                    {
                                        int incomingDamage = math.max(1, (int)math.round(weaponConfig.Damage));
                                        int absorbed = math.min(vitals.Armor, incomingDamage);
                                        vitals.Armor -= absorbed;
                                        int healthDamage = incomingDamage - absorbed;
                                        int actualDamage = absorbed + math.min(vitals.Health, healthDamage);
                                        vitals.Health = math.max(0, vitals.Health - healthDamage);

                                        if (actualDamage > 0)
                                        {
                                            combat.ValueRW.DamageDealt += actualDamage;
                                            vitals.DamageReceived += actualDamage;
                                        }

                                        if (vitals.Health == 0 && !vitals.IsEliminated)
                                        {
                                            vitals.IsEliminated = true;
                                            vitals.LastKillerNetworkId = shooterOwner.ValueRO.NetworkId;
                                            vitals.EliminationSequence++;
                                            combat.ValueRW.Kills++;
                                        }

                                        targetVitals.ValueRW = vitals;
                                    }
                                }
                            }
                        }
                    }

                    // Empty magazines automatically begin a server-timed reload.
                    if (weaponState.MagazineAmmo == 0 && weaponState.ReserveAmmo > 0)
                    {
                        weaponState.IsReloading = true;
                        weaponState.ReloadEndTime = now + weaponConfig.ReloadDuration;
                    }
                }

                weapon.ValueRW = weaponState;
            }
        }
    }
}
