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

            foreach (var (input, config, weapon, inventory, combat, shooterVitals, matchRuntime, transform, shooterOwner, shooterEntity) in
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
                        weaponConfig = GetWeaponProfile(requestedType);
                        RECONWeaponAttachmentUtility.Apply(ref weaponConfig, inventoryState, requestedSlot);
                        weaponState.MagazineAmmo = math.clamp(GetSlotMagazine(inventoryState, requestedSlot), 0, weaponConfig.MagazineCapacity);
                        weaponState.ReserveAmmo = math.clamp(GetSlotReserve(inventoryState, requestedSlot), 0, 300);
                        weaponState.NextAllowedShotTime = 0f;
                        weaponState.IsReloading = false;
                        weaponState.ReloadEndTime = 0f;
                        config.ValueRW = weaponConfig;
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

    /// <summary>Deterministic server-side attachment modifiers shared by weapon equip and pickup flows.</summary>
    internal static class RECONWeaponAttachmentUtility
    {
        public static int Get(RECONWeaponInventory inventory, int slot, int category)
        {
            if (slot < 0 || slot > 2) return 0;
            if (slot == 0)
                return category == 1 ? inventory.Slot0Optic : category == 2 ? inventory.Slot0Barrel : category == 3 ? inventory.Slot0AttachmentMagazine : inventory.Slot0Grip;
            if (slot == 1)
                return category == 1 ? inventory.Slot1Optic : category == 2 ? inventory.Slot1Barrel : category == 3 ? inventory.Slot1AttachmentMagazine : inventory.Slot1Grip;
            return category == 1 ? inventory.Slot2Optic : category == 2 ? inventory.Slot2Barrel : category == 3 ? inventory.Slot2AttachmentMagazine : inventory.Slot2Grip;
        }

        public static void Set(ref RECONWeaponInventory inventory, int slot, int category, int id)
        {
            if (slot == 0)
            {
                if (category == 1) inventory.Slot0Optic = id;
                else if (category == 2) inventory.Slot0Barrel = id;
                else if (category == 3) inventory.Slot0AttachmentMagazine = id;
                else if (category == 4) inventory.Slot0Grip = id;
            }
            else if (slot == 1)
            {
                if (category == 1) inventory.Slot1Optic = id;
                else if (category == 2) inventory.Slot1Barrel = id;
                else if (category == 3) inventory.Slot1AttachmentMagazine = id;
                else if (category == 4) inventory.Slot1Grip = id;
            }
            else
            {
                if (category == 1) inventory.Slot2Optic = id;
                else if (category == 2) inventory.Slot2Barrel = id;
                else if (category == 3) inventory.Slot2AttachmentMagazine = id;
                else if (category == 4) inventory.Slot2Grip = id;
            }
        }

        public static void Clear(ref RECONWeaponInventory inventory, int slot)
        {
            Set(ref inventory, slot, 1, 0);
            Set(ref inventory, slot, 2, 0);
            Set(ref inventory, slot, 3, 0);
            Set(ref inventory, slot, 4, 0);
        }

        public static void CopyToLoot(RECONWeaponInventory inventory, int slot, ref RECONLootItem loot)
        {
            loot.OpticAttachment = Get(inventory, slot, 1);
            loot.BarrelAttachment = Get(inventory, slot, 2);
            loot.MagazineAttachment = Get(inventory, slot, 3);
            loot.GripAttachment = Get(inventory, slot, 4);
        }

        public static void CopyFromLoot(ref RECONWeaponInventory inventory, int slot, RECONLootItem loot)
        {
            Set(ref inventory, slot, 1, loot.OpticAttachment);
            Set(ref inventory, slot, 2, loot.BarrelAttachment);
            Set(ref inventory, slot, 3, loot.MagazineAttachment);
            Set(ref inventory, slot, 4, loot.GripAttachment);
        }

        public static void Apply(ref RECONWeaponConfig config, RECONWeaponInventory inventory, int slot)
        {
            int optic = Get(inventory, slot, 1);
            int barrel = Get(inventory, slot, 2);
            int magazine = Get(inventory, slot, 3);
            int grip = Get(inventory, slot, 4);
            if (optic == 1) config.Range *= 1.10f;
            else if (optic == 2) config.Range *= 1.20f;
            if (barrel == 1) config.Range *= 1.10f;
            else if (barrel == 2) config.Range *= 1.15f;
            if (magazine == 1) config.MagazineCapacity = math.max(1, (int)math.ceil(config.MagazineCapacity * 1.5f));
            else if (magazine == 2) config.MagazineCapacity = math.max(1, (int)math.ceil(config.MagazineCapacity * 1.25f));
            if (grip == 1) config.ReloadDuration *= 0.85f;
            else if (grip == 2) config.ReloadDuration *= 0.75f;
        }
    }
}
