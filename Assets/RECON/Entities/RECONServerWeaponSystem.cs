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
        private static bool HasNearbyCoverOnLeanSide(
            CollisionWorld collisionWorld, Entity shooterEntity, float3 bodyPosition,
            float3 bodyRight, int leanDirection)
        {
            if (leanDirection == 0)
                return false;

            float3 torso = bodyPosition + new float3(0f, 1.10f, 0f);
            float3 sidePoint = torso + bodyRight * (leanDirection * 0.70f);
            var probe = new RaycastInput
            {
                Start = torso,
                End = sidePoint,
                Filter = new CollisionFilter
                {
                    BelongsTo = uint.MaxValue,
                    CollidesWith = uint.MaxValue,
                    GroupIndex = 0
                }
            };

            using (var hits = new NativeList<RaycastHit>(4, Allocator.Temp))
            {
                if (!collisionWorld.CastRay(probe, ref hits))
                    return false;

                for (int i = 0; i < hits.Length; i++)
                {
                    var hit = hits[i];
                    if (hit.Entity == shooterEntity)
                        continue;

                    float distance = math.distance(torso, sidePoint) * hit.Fraction;
                    // Very close geometry blocks leaning; a nearby side surface provides cover.
                    if (distance >= 0.28f && distance <= 0.70f)
                        return true;
                }
            }

            return false;
        }

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }

        public void OnUpdate(ref SystemState state)
        {
            float now = (float)SystemAPI.Time.ElapsedTime;
            var collisionWorld = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;

            var structuralEcb = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (input, config, weapon, inventory, combat, shooterVitals, movementState, matchRuntime, transform, shooterOwner, shooterEntity) in
                     SystemAPI.Query<
                             RefRO<RECONPlayerInput>,
                             RefRW<RECONWeaponConfig>,
                             RefRW<RECONWeaponState>,
                             RefRW<RECONWeaponInventory>,
                             RefRW<RECONCombatStats>,
                             RefRO<RECONPlayerVitals>,
                             RefRW<RECONPlayerMovementState>,
                             RefRO<RECONMatchRuntime>,
                             RefRO<LocalTransform>,
                             RefRO<GhostOwner>>()
                         .WithAll<Simulate, RECONPlayerTag>()
                         .WithEntityAccess())
            {
                var weaponState = weapon.ValueRW;
                var weaponConfig = config.ValueRO;
                var command = input.ValueRO;
                weaponState.IsAiming = command.AimHeld;
                // Recover accumulated server recoil continuously; clients never submit recoil values.
                float recoveryDelta = math.max(0f, SystemAPI.Time.DeltaTime);
                weaponState.RecoilPitch = math.max(0f,
                    weaponState.RecoilPitch - weaponConfig.RecoilRecoveryPerSecond * recoveryDelta);
                weaponState.RecoilYaw = math.lerp(weaponState.RecoilYaw, 0f,
                    math.saturate(weaponConfig.RecoilRecoveryPerSecond * recoveryDelta));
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
                        weaponState.RecoilPitch = 0f;
                        weaponState.RecoilYaw = 0f;
                        weaponState.IsAiming = false;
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
                    movementState.ValueRW.LeanDirection = 0;
                    weapon.ValueRW = weaponState;
                    continue;
                }

                // Validate lean continuously, not only when firing, so the replicated camera
                // state cannot remain leaned when no suitable cover exists.
                int requestedLean = command.AimHeld
                    ? math.clamp((int)command.LeanDirection, -1, 1) : 0;
                float3 bodyRight = math.normalizesafe(math.mul(
                    transform.ValueRO.Rotation, new float3(1f, 0f, 0f)));
                bool hasSideCover = requestedLean != 0 && HasNearbyCoverOnLeanSide(
                    collisionWorld, shooterEntity, transform.ValueRO.Position, bodyRight, requestedLean);
                int acceptedLean = hasSideCover ? requestedLean : 0;
                movementState.ValueRW.LeanDirection = (sbyte)acceptedLean;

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

                    // The server derives the base direction from the authoritative body yaw and
                    // clamped pitch. Recoil is accumulated here, never accepted from the client.
                    float pitchDegrees = math.clamp(command.AimPitchDegrees, -70f, 70f) - weaponState.RecoilPitch;
                    float pitch = math.radians(math.clamp(pitchDegrees, -80f, 80f));
                    quaternion pitchRotation = quaternion.RotateX(pitch);
                    quaternion yawRecoil = quaternion.RotateY(math.radians(weaponState.RecoilYaw));
                    float3 localForward = math.mul(yawRecoil,
                        math.mul(pitchRotation, new float3(0f, 0f, 1f)));
                    float3 direction = math.normalizesafe(math.mul(transform.ValueRO.Rotation, localForward));

                    // Deterministic per-shot cone spread: server seed combines owner and shot sequence.
                    float spreadScale = command.AimHeld ? weaponConfig.AimSpreadMultiplier : 1f;
                    float spreadRadians = math.radians(math.max(0f, weaponConfig.SpreadDegrees * spreadScale));
                    uint seed = (uint)shooterOwner.ValueRO.NetworkId * 747796405u +
                                (uint)(weaponState.ShotSequence + 1) * 2891336453u;
                    if (seed == 0u) seed = 1u;
                    var random = Unity.Mathematics.Random.CreateFromIndex(seed);
                    float angle = random.NextFloat(0f, math.PI * 2f);
                    float radius = math.sqrt(random.NextFloat()) * math.tan(spreadRadians);
                    float3 worldUp = math.abs(math.dot(direction, new float3(0f, 1f, 0f))) > 0.98f
                        ? new float3(1f, 0f, 0f)
                        : new float3(0f, 1f, 0f);
                    float3 right = math.normalizesafe(math.cross(worldUp, direction));
                    float3 up = math.normalizesafe(math.cross(direction, right));
                    direction = math.normalizesafe(direction +
                        right * (math.cos(angle) * radius) +
                        up * (math.sin(angle) * radius));

                    weaponState.ShotSequence++;
                    weaponState.ShotWeaponType = GetSlotType(inventoryState, inventoryState.SelectedSlot);
                    weaponState.LastShotTime = now;
                    float recoilMultiplier = command.AimHeld ? 0.75f : 1f;
                    weaponState.RecoilPitch = math.min(18f,
                        weaponState.RecoilPitch + weaponConfig.RecoilPerShot * recoilMultiplier);
                    weaponState.RecoilYaw = math.clamp(
                        weaponState.RecoilYaw + random.NextFloat(-0.22f, 0.22f) * recoilMultiplier,
                        -4f, 4f);

                    // Server derives muzzle origin from authoritative crouch and lean state.
                    float3 bodyRight = math.normalizesafe(math.mul(
                        transform.ValueRO.Rotation, new float3(1f, 0f, 0f)));
                    float3 origin = transform.ValueRO.Position +
                        new float3(0f, movementState.ValueRO.IsCrouching ? 1.05f : 1.45f, 0f) +
                        bodyRight * (acceptedLean * 0.22f);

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
                            float lastFraction = -1f;
                            float penetrationRemaining = GetWeaponPenetrationPower(weaponState.ShotWeaponType);
                            float damageMultiplier = 1f;
                            Entity finalHitEntity = Entity.Null;
                            float3 finalImpactPosition = origin + direction * weaponConfig.Range;
                            int hitRegion = 0;

                            // Walk collision results in increasing distance. Only destructible Ghost
                            // surfaces with resistance below the weapon's remaining penetration energy
                            // may be passed through. All decisions happen on the dedicated server.
                            for (int pass = 0; pass < hits.Length; pass++)
                            {
                                int nextIndex = -1;
                                float nextFraction = float.MaxValue;
                                for (int i = 0; i < hits.Length; i++)
                                {
                                    var candidate = hits[i];
                                    if (candidate.Fraction <= lastFraction + 0.00001f ||
                                        candidate.Fraction >= nextFraction)
                                        continue;
                                    if (candidate.Entity == shooterEntity)
                                        continue;
                                    if (SystemAPI.HasComponent<RECONPlayerHitbox>(candidate.Entity) &&
                                        SystemAPI.GetComponent<RECONPlayerHitbox>(candidate.Entity).PlayerEntity == shooterEntity)
                                        continue;
                                    nextIndex = i;
                                    nextFraction = candidate.Fraction;
                                }

                                if (nextIndex < 0)
                                    break;

                                var selectedHit = hits[nextIndex];
                                lastFraction = selectedHit.Fraction;
                                Entity hitEntity = selectedHit.Entity;
                                finalImpactPosition = selectedHit.Position;
                                bool canContinue = false;

                                if (hitEntity != Entity.Null &&
                                    SystemAPI.HasComponent<RECONDestructible>(hitEntity))
                                {
                                    var prop = SystemAPI.GetComponent<RECONDestructible>(hitEntity);
                                    float resistance = prop.IsDestroyed
                                        ? 0.05f
                                        : math.max(0.05f, prop.PenetrationResistance);
                                    if (!prop.IsDestroyed)
                                    {
                                        // Weak points are authored in the prop's local space. The
                                        // server compares the actual physics hit position, never a
                                        // client-supplied target or hit-region flag.
                                        float weakPointMultiplier = 1f;
                                        if (prop.WeakPointRadius > 0f &&
                                            prop.WeakPointDamageMultiplier > 1f &&
                                            SystemAPI.HasComponent<LocalTransform>(hitEntity))
                                        {
                                            var propTransform = SystemAPI.GetComponent<LocalTransform>(hitEntity);
                                            float3 localHit = math.rotate(math.inverse(propTransform.Rotation),
                                                selectedHit.Position - propTransform.Position) /
                                                math.max(0.0001f, propTransform.Scale);
                                            if (math.distancesq(localHit, prop.WeakPointLocalCenter) <=
                                                prop.WeakPointRadius * prop.WeakPointRadius)
                                                weakPointMultiplier = prop.WeakPointDamageMultiplier;
                                        }

                                        int propDamage = math.max(1,
                                            (int)math.round(weaponConfig.Damage * damageMultiplier * weakPointMultiplier));
                                        prop.Health = math.max(0, prop.Health - propDamage);
                                        prop.DamageSequence++;
                                        float remainingHealth = prop.MaxHealth > 0
                                            ? (float)prop.Health / prop.MaxHealth : 0f;
                                        prop.DamageStage = remainingHealth <= 0.15f ? (byte)3 :
                                            remainingHealth <= 0.40f ? (byte)2 :
                                            remainingHealth < 1f ? (byte)1 : (byte)0;
                                        if (prop.Health == 0)
                                        {
                                            prop.IsDestroyed = true;
                                            prop.DestructionSequence++;
                                            if (prop.Kind != 4)
                                            {
                                                prop.DespawnRemaining = 0.65f;
                                                if (SystemAPI.HasComponent<PhysicsCollider>(hitEntity))
                                                    structuralEcb.RemoveComponent<PhysicsCollider>(hitEntity);
                                            }
                                        }
                                        SystemAPI.SetComponent(hitEntity, prop);
                                    }

                                    if (penetrationRemaining > resistance)
                                    {
                                        penetrationRemaining -= resistance;
                                        damageMultiplier *= 0.68f;
                                        canContinue = true;
                                    }
                                }
                                else if (hitEntity != Entity.Null &&
                                         SystemAPI.HasComponent<RECONDeployable>(hitEntity))
                                {
                                    var barricade = SystemAPI.GetComponent<RECONDeployable>(hitEntity);
                                    if (barricade.Kind == 2)
                                    {
                                        barricade.Health = math.max(0, barricade.Health -
                                            math.max(1, (int)math.round(weaponConfig.Damage * damageMultiplier)));
                                        barricade.DamageSequence++;
                                        float remaining = barricade.MaxHealth > 0
                                            ? (float)barricade.Health / barricade.MaxHealth : 0f;
                                        barricade.DamageStage = remaining <= 0.15f ? (byte)3 :
                                            remaining <= 0.40f ? (byte)2 :
                                            remaining < 1f ? (byte)1 : (byte)0;
                                        if (barricade.Health == 0)
                                        {
                                            barricade.IsDestroyed = true;
                                            barricade.DespawnRemaining = 0.65f;
                                            if (SystemAPI.HasComponent<PhysicsCollider>(hitEntity))
                                                structuralEcb.RemoveComponent<PhysicsCollider>(hitEntity);
                                        }
                                        SystemAPI.SetComponent(hitEntity, barricade);
                                    }
                                }
                                else
                                {
                                    // Resolve player hitboxes to their owning Ghost. A head hitbox
                                    // only wins over the root collider at effectively equal depth.
                                    if (hitEntity != Entity.Null &&
                                        SystemAPI.HasComponent<RECONPlayerHitbox>(hitEntity))
                                    {
                                        var hitbox = SystemAPI.GetComponent<RECONPlayerHitbox>(hitEntity);
                                        hitEntity = hitbox.PlayerEntity;
                                        hitRegion = hitbox.Region;
                                        damageMultiplier *= math.max(1f, hitbox.DamageMultiplier);
                                    }
                                    else if (hitEntity != Entity.Null &&
                                             SystemAPI.HasComponent<RECONPlayerVitals>(hitEntity))
                                    {
                                        float tolerance = 0.03f / math.max(1f, weaponConfig.Range);
                                        for (int i = 0; i < hits.Length; i++)
                                        {
                                            var candidate = hits[i];
                                            if (candidate.Fraction > lastFraction + tolerance ||
                                                !SystemAPI.HasComponent<RECONPlayerHitbox>(candidate.Entity))
                                                continue;
                                            var candidateHitbox = SystemAPI.GetComponent<RECONPlayerHitbox>(candidate.Entity);
                                            if (candidateHitbox.PlayerEntity == hitEntity &&
                                                candidateHitbox.Region == 1)
                                            {
                                                hitRegion = candidateHitbox.Region;
                                                damageMultiplier *= math.max(1f, candidateHitbox.DamageMultiplier);
                                                break;
                                            }
                                        }
                                    }

                                    if (hitEntity != Entity.Null &&
                                        SystemAPI.HasComponent<RECONPlayerVitals>(hitEntity))
                                    {
                                        var targetVitals = SystemAPI.GetComponentRW<RECONPlayerVitals>(hitEntity);
                                        var vitals = targetVitals.ValueRO;
                                        if (!vitals.IsEliminated && vitals.Health > 0)
                                        {
                                            int incomingDamage = math.max(1,
                                                (int)math.round(weaponConfig.Damage * damageMultiplier));
                                            int armorBeforeHit = vitals.Armor;
                                            int absorbed = math.min(vitals.Armor, incomingDamage);
                                            vitals.Armor -= absorbed;
                                            int healthDamage = incomingDamage - absorbed;
                                            int appliedHealthDamage = math.min(vitals.Health, healthDamage);
                                            int actualDamage = absorbed + appliedHealthDamage;
                                            vitals.Health -= appliedHealthDamage;
                                            vitals.LastArmorDamage = absorbed;
                                            vitals.LastHealthDamage = appliedHealthDamage;
                                            vitals.LastDamageSource = 1;
                                            if (actualDamage > 0)
                                            {
                                                vitals.DamageFeedbackSequence++;
                                                if (armorBeforeHit > 0 && vitals.Armor == 0)
                                                    vitals.ArmorBreakSequence++;
                                                combat.ValueRW.DamageDealt += actualDamage;
                                                combat.ValueRW.HitConfirmSequence++;
                                                combat.ValueRW.LastHitDamage = actualDamage;
                                                combat.ValueRW.LastHitWasHeadshot = hitRegion == 1;
                                                if (hitRegion == 1)
                                                    combat.ValueRW.HeadshotConfirmSequence++;
                                                vitals.DamageReceived += actualDamage;
                                                if (SystemAPI.TryGetComponent<LocalTransform>(hitEntity, out var targetTransform))
                                                {
                                                    float3 towardAttacker = math.normalizesafe(
                                                        transform.ValueRO.Position - targetTransform.Position,
                                                        new float3(0f, 0f, 1f));
                                                    float3 localDirection = math.mul(
                                                        math.inverse(targetTransform.Rotation), towardAttacker);
                                                    float2 horizontalDirection = math.normalizesafe(
                                                        new float2(localDirection.x, localDirection.z),
                                                        new float2(0f, 1f));
                                                    vitals.DamageDirectionX = horizontalDirection.x;
                                                    vitals.DamageDirectionZ = horizontalDirection.y;
                                                    vitals.DamageDirectionSequence++;
                                                }
                                            }

                                            if (vitals.Health == 0 && !vitals.IsEliminated)
                                            {
                                                vitals.IsEliminated = true;
                                                vitals.LastKillerNetworkId = shooterOwner.ValueRO.NetworkId;
                                                vitals.EliminationSequence++;
                                                combat.ValueRW.Kills++;
                                                combat.ValueRW.EliminationConfirmSequence++;
                                            }
                                            targetVitals.ValueRW = vitals;
                                        }
                                    }
                                }

                                if (canContinue)
                                    continue;

                                finalHitEntity = hitEntity;
                                break;
                            }

                            if (finalHitEntity != Entity.Null)
                            {
                                weaponState.ImpactSequence++;
                                weaponState.ImpactX = finalImpactPosition.x;
                                weaponState.ImpactY = finalImpactPosition.y;
                                weaponState.ImpactZ = finalImpactPosition.z;
                                weaponState.ImpactKind = SystemAPI.HasComponent<RECONPlayerVitals>(finalHitEntity) ? 1 : 2;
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

            // Apply collider removals after the weapon query. The next physics-world build
            // will no longer include lethally damaged structural Ghosts.
            structuralEcb.Playback(state.EntityManager);
            structuralEcb.Dispose();
        }

        private static int GetSlotType(RECONWeaponInventory inv, int slot) => slot == 0 ? inv.Slot0Type : slot == 1 ? inv.Slot1Type : inv.Slot2Type;
        private static int GetSlotMagazine(RECONWeaponInventory inv, int slot) => slot == 0 ? inv.Slot0Magazine : slot == 1 ? inv.Slot1Magazine : inv.Slot2Magazine;
        private static int GetSlotReserve(RECONWeaponInventory inv, int slot) => slot == 0 ? inv.Slot0Reserve : slot == 1 ? inv.Slot1Reserve : inv.Slot2Reserve;

        private static float GetWeaponPenetrationPower(int weaponType)
        {
            // Abstract penetration energy units; material resistance is configured per destructible prefab.
            switch (weaponType)
            {
                case 1: return 1.35f; // assault rifle
                case 2: return 0.65f; // SMG
                case 3: return 0.30f; // shotgun
                case 4: return 2.80f; // sniper rifle
                case 5: return 0.45f; // pistol
                default: return 0.50f;
            }
        }

        private static RECONWeaponConfig GetWeaponProfile(int weaponType)
        {
            switch (weaponType)
            {
                case 2: return new RECONWeaponConfig { Damage = 18f, Range = 120f, FireRate = 12f, ReloadDuration = 1.7f, MagazineCapacity = 35, StartingReserveAmmo = 90, SpreadDegrees = 2.0f, AimSpreadMultiplier = 0.5f, RecoilPerShot = 0.42f, RecoilRecoveryPerSecond = 2.8f };
                case 3: return new RECONWeaponConfig { Damage = 12f, Range = 35f, FireRate = 1.1f, ReloadDuration = 2.8f, MagazineCapacity = 8, StartingReserveAmmo = 40, SpreadDegrees = 4.5f, AimSpreadMultiplier = 0.7f, RecoilPerShot = 2.2f, RecoilRecoveryPerSecond = 1.8f };
                case 4: return new RECONWeaponConfig { Damage = 90f, Range = 400f, FireRate = 0.8f, ReloadDuration = 2.6f, MagazineCapacity = 5, StartingReserveAmmo = 25, SpreadDegrees = 0.15f, AimSpreadMultiplier = 0.15f, RecoilPerShot = 3.0f, RecoilRecoveryPerSecond = 1.4f };
                case 5: return new RECONWeaponConfig { Damage = 22f, Range = 80f, FireRate = 4f, ReloadDuration = 1.4f, MagazineCapacity = 15, StartingReserveAmmo = 60, SpreadDegrees = 1.7f, AimSpreadMultiplier = 0.5f, RecoilPerShot = 0.8f, RecoilRecoveryPerSecond = 2.5f };
                default: return new RECONWeaponConfig { Damage = 25f, Range = 200f, FireRate = 8f, ReloadDuration = 2f, MagazineCapacity = 30, StartingReserveAmmo = 120, SpreadDegrees = 1.25f, AimSpreadMultiplier = 0.45f, RecoilPerShot = 0.65f, RecoilRecoveryPerSecond = 2.2f };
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
            if (grip == 1) { config.ReloadDuration *= 0.85f; config.RecoilPerShot *= 0.9f; }
            else if (grip == 2) { config.ReloadDuration *= 0.75f; config.RecoilPerShot *= 0.8f; }
        }
    }
}
