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
                             RefRW<RECONWeaponConfig>,
                             RefRW<RECONWeaponState>,
                             RefRW<RECONWeaponInventory>,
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
                var inventoryState = inventory.ValueRW;

                // Slot selection is a client request; only an owned, populated slot is accepted.
                int requestedSlot = command.WeaponSlotRequest;
                if (requestedSlot >= 0 && requestedSlot <= 2 && requestedSlot != inventoryState.SelectedSlot)
                {
                    int requestedType = GetSlotType(inventoryState, requestedSlot);
                    if (requestedType > 0 && !weaponState.IsReloading)
                    {
                        RECONServerLootPickupSystem.StoreActiveAmmo(ref inventoryState, weaponState);
                        inventoryState.SelectedSlot = requestedSlot;
                        SetSlotSelection(ref inventoryState, requestedSlot);
                        weaponState.MagazineAmmo = GetSlotMagazine(inventoryState, requestedSlot);
                        weaponState.ReserveAmmo = GetSlotReserve(inventoryState, requestedSlot);
                        weaponState.NextAllowedShotTime = 0f;
                        weaponState.IsReloading = false;
                        weaponState.ReloadEndTime = 0f;
                        weaponConfig.ValueRW = GetWeaponProfile(requestedType);
                        weaponConfig = weaponConfig.ValueRO;
                    }
                }
                inventory.ValueRW = inventoryState;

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
                RECONServerLootPickupSystem.StoreActiveAmmo(ref inventoryState, weaponState);
                inventory.ValueRW = inventoryState;
            }
        }

        private static int GetSlotType(RECONWeaponInventory inv, int slot) => slot == 0 ? inv.Slot0Type : slot == 1 ? inv.Slot1Type : inv.Slot2Type;
        private static int GetSlotMagazine(RECONWeaponInventory inv, int slot) => slot == 0 ? inv.Slot0Magazine : slot == 1 ? inv.Slot1Magazine : inv.Slot2Magazine;
        private static int GetSlotReserve(RECONWeaponInventory inv, int slot) => slot == 0 ? inv.Slot0Reserve : slot == 1 ? inv.Slot1Reserve : inv.Slot2Reserve;
        private static void SetSlotSelection(ref RECONWeaponInventory inv, int slot) { inv.SelectedSlot = slot; }

        private static RECONWeaponConfig GetWeaponProfile(int weaponType)
        {
            switch (weaponType)
            {
                case 2: return new RECONWeaponConfig { Damage = 18f, Range = 120f, FireRate = 12f, ReloadDuration = 1.7f, MagazineCapacity = 35, StartingReserveAmmo = 90 };
                case 3: return new RECONWeaponConfig { Damage = 12f, Range = 35f, FireRate = 1.1f, ReloadDuration = 2.8f, MagazineCapacity = 8, StartingReserveAmmo = 40 };
                case 4: return new RECONWeaponConfig { Damage = 90f, Range = 400f, FireRate = 0.8f, ReloadDuration = 2.6f, MagazineCapacity = 5, StartingReserveAmmo = 25 };
                case 5: return new RECONWeaponConfig { Damage = 22f, Range = 80f, FireRate = 4f, ReloadDuration = 1.4f, MagazineCapacity = 15, StartingReserveAmmo = 60 };
                default: return new RECONWeaponConfig { Damage = 25f, Range = 200f, FireRate = 8f, ReloadDuration = 2f, MagazineCapacity = 30, StartingReserveAmmo = 120 };
            }
        }
    }
}
