using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Physics;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Server-authoritative fragmentation and smoke throwable launch, cooking, ballistic movement, and effects.
    /// The client sends only a one-shot throw request; it never supplies a projectile or damage result.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerWeaponSystem))]
    public partial struct RECONServerGrenadeSystem : ISystem
    {
        private EntityQuery playerQuery;
        private EntityQuery grenadeQuery;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
            state.RequireForUpdate<RECONGrenadeConfig>();
            grenadeQuery = state.GetEntityQuery(
                ComponentType.ReadWrite<RECONGrenade>(),
                ComponentType.ReadWrite<LocalTransform>());
            playerQuery = state.GetEntityQuery(
                ComponentType.ReadWrite<RECONPlayerVitals>(),
                ComponentType.ReadOnly<RECONPlayerTag>(),
                ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<GhostOwner>());
        }

        public void OnUpdate(ref SystemState state)
        {
            var config = SystemAPI.GetSingleton<RECONGrenadeConfig>();
            if (config.Prefab == Entity.Null || !state.EntityManager.Exists(config.Prefab))
                return;

            float now = (float)SystemAPI.Time.ElapsedTime;
            float dt = math.max(0f, SystemAPI.Time.DeltaTime);
            var collisionWorld = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld;

            // Hold begins fuse cooking on the server; release launches with the remaining fuse.
            foreach (var (input, vitals, playerTransform, owner, throwState, entity) in
                     SystemAPI.Query<RefRO<RECONPlayerInput>, RefRW<RECONPlayerVitals>,
                         RefRO<LocalTransform>, RefRO<GhostOwner>, RefRW<RECONGrenadeThrowState>>()
                         .WithAll<Simulate, RECONPlayerTag>().WithEntityAccess())
            {
                var health = vitals.ValueRW;
                var cooldown = throwState.ValueRW;
                var match = state.EntityManager.GetComponentData<RECONMatchRuntime>(entity);
                int requestedType = input.ValueRO.GrenadeHeld ? 1 :
                    input.ValueRO.SmokeGrenadeHeld ? 2 : input.ValueRO.FlashbangHeld ? 3 : input.ValueRO.ProximityMineHeld ? 4 : 0;
                bool canCook = match.State == 2 && !health.IsEliminated && health.Health > 0 &&
                    GetThrowableCount(health, cooldown.CookingType != 0 ? cooldown.CookingType : requestedType) > 0 &&
                    now >= cooldown.NextAllowedThrowTime;

                if (!cooldown.IsCooking && requestedType != 0 && canCook)
                {
                    cooldown.IsCooking = true;
                    cooldown.CookStartTime = now;
                    cooldown.CookingType = requestedType;
                }

                if (!cooldown.IsCooking)
                {
                    throwState.ValueRW = cooldown;
                    continue;
                }

                float cookedFor = math.max(0f, now - cooldown.CookStartTime);
                bool autoRelease = cookedFor >= math.max(0.25f, config.FuseSeconds - 0.15f);
                if (requestedType == cooldown.CookingType && !autoRelease && canCook)
                {
                    throwState.ValueRW = cooldown;
                    continue;
                }

                int thrownType = cooldown.CookingType;
                cooldown.IsCooking = false;
                cooldown.CookingType = 0;
                throwState.ValueRW = cooldown;
                if (!canCook)
                    continue;

                float pitch = math.radians(math.clamp(input.ValueRO.AimPitchDegrees, -45f, 55f));
                quaternion pitchRotation = quaternion.RotateX(pitch);
                float3 direction = math.normalizesafe(math.mul(
                    playerTransform.ValueRO.Rotation,
                    math.mul(pitchRotation, new float3(0f, 0f, 1f))));
                float3 spawnPosition = playerTransform.ValueRO.Position +
                    new float3(0f, 1.35f, 0f) + direction * 0.55f;

                Entity grenadeEntity = state.EntityManager.Instantiate(config.Prefab);
                state.EntityManager.SetComponentData(grenadeEntity,
                    LocalTransform.FromPositionRotationScale(spawnPosition, playerTransform.ValueRO.Rotation, 1f));
                state.EntityManager.SetComponentData(grenadeEntity, new RECONGrenade
                {
                    OwnerNetworkId = owner.ValueRO.NetworkId,
                    FuseRemaining = math.max(0f, config.FuseSeconds - cookedFor),
                    Exploded = false,
                    ExplosionSequence = 0,
                    GrenadeType = thrownType,
                    SmokeDuration = thrownType == 2 ? config.SmokeCloudDuration : 0f,
                    FlashRadius = config.FlashRadius,
                    FlashDuration = config.FlashDuration,
                    TriggerRadius = config.MineTriggerRadius,
                    FragmentCount = config.FragmentCount,
                    FragmentRange = config.FragmentRange,
                    FragmentDamage = config.FragmentDamage,
                    Velocity = direction * config.LaunchSpeed + new float3(0f, 1.5f, 0f),
                    Gravity = config.Gravity,
                    BlastRadius = thrownType == 2 ? config.SmokeCloudRadius : thrownType == 3 ? config.FlashRadius : thrownType == 4 ? config.MineTriggerRadius : config.BlastRadius,
                    MaximumDamage = thrownType == 2 || thrownType == 3 ? 0f : thrownType == 4 ? config.MineDamage : config.MaximumDamage,
                    LifetimeRemaining = 0f
                });

                ConsumeThrowable(ref health, thrownType);
                vitals.ValueRW = health;
                cooldown.NextAllowedThrowTime = now + config.ThrowCooldown;
                throwState.ValueRW = cooldown;
            }

            foreach (var v in SystemAPI.Query<RefRW<RECONPlayerVitals>>().WithAll<RECONPlayerTag>()) v.ValueRW.FlashRemaining = math.max(0f, v.ValueRO.FlashRemaining - dt);

            // Disarm at most one nearby armed mine per input event. The server chooses the target.
            using (var disarmPlayers = playerQuery.ToEntityArray(Allocator.Temp))
            using (var allGrenades = grenadeQuery.ToEntityArray(Allocator.Temp))
            {
                for (int p = 0; p < disarmPlayers.Length; p++)
                {
                    Entity player = disarmPlayers[p];
                    if (!state.EntityManager.Exists(player) || !state.EntityManager.HasComponent<RECONPlayerInput>(player))
                        continue;
                    var request = state.EntityManager.GetComponentData<RECONPlayerInput>(player);
                    var vitals = state.EntityManager.GetComponentData<RECONPlayerVitals>(player);
                    if (!request.DisarmMine.IsSet || vitals.IsEliminated || vitals.Health <= 0)
                        continue;

                    float3 playerPosition = state.EntityManager.GetComponentData<LocalTransform>(player).Position;
                    Entity nearestMine = Entity.Null;
                    float nearestDistanceSq = 2.25f * 2.25f;
                    for (int g = 0; g < allGrenades.Length; g++)
                    {
                        Entity candidate = allGrenades[g];
                        if (candidate == Entity.Null || !state.EntityManager.Exists(candidate))
                            continue;
                        var mine = state.EntityManager.GetComponentData<RECONGrenade>(candidate);
                        if (mine.GrenadeType != 4 || !mine.MineArmed || mine.Exploded)
                            continue;
                        float3 minePosition = state.EntityManager.GetComponentData<LocalTransform>(candidate).Position;
                        float distanceSq = math.distancesq(playerPosition, minePosition);
                        if (distanceSq < nearestDistanceSq)
                        {
                            nearestDistanceSq = distanceSq;
                            nearestMine = candidate;
                        }
                    }
                    if (nearestMine != Entity.Null && state.EntityManager.Exists(nearestMine))
                        state.EntityManager.DestroyEntity(nearestMine);
                }
            }

            // Simulate all server-owned projectiles and resolve explosions against server player Ghosts.
            using var grenades = grenadeQuery.ToEntityArray(Allocator.Temp);

            for (int i = 0; i < grenades.Length; i++)
            {
                Entity grenadeEntity = grenades[i];
                if (!state.EntityManager.Exists(grenadeEntity)) continue;
                var grenade = state.EntityManager.GetComponentData<RECONGrenade>(grenadeEntity);
                var transform = state.EntityManager.GetComponentData<LocalTransform>(grenadeEntity);

                if (grenade.Exploded)
                {
                    grenade.LifetimeRemaining -= dt;
                    if (grenade.LifetimeRemaining <= 0f)
                        state.EntityManager.DestroyEntity(grenadeEntity);
                    else
                        state.EntityManager.SetComponentData(grenadeEntity, grenade);
                    continue;
                }

                if (grenade.MineArmed)
                {
                    bool triggered = false;
                    using var nearby = playerQuery.ToEntityArray(Allocator.Temp);
                    for (int p = 0; p < nearby.Length; p++)
                    {
                        Entity candidate = nearby[p];
                        if (!state.EntityManager.Exists(candidate) || state.EntityManager.GetComponentData<GhostOwner>(candidate).NetworkId == grenade.OwnerNetworkId) continue;
                        var cv = state.EntityManager.GetComponentData<RECONPlayerVitals>(candidate);
                        if (cv.IsEliminated || cv.Health <= 0) continue;
                        float3 cp = state.EntityManager.GetComponentData<LocalTransform>(candidate).Position;
                        if (math.distancesq(cp, transform.Position) <= grenade.TriggerRadius * grenade.TriggerRadius) { triggered = true; break; }
                    }
                    if (!triggered) { state.EntityManager.SetComponentData(grenadeEntity, grenade); continue; }
                    grenade.MineArmed = false;
                    grenade.MineTriggered = true;
                    grenade.FuseRemaining = 0f;
                    grenade.Velocity = float3.zero;
                }
                else
                {
                    grenade.FuseRemaining -= dt;
                }

                float3 nextPosition = transform.Position + grenade.Velocity * dt +
                    new float3(0f, -0.5f * grenade.Gravity * dt * dt, 0f);
                grenade.Velocity.y -= grenade.Gravity * dt;

                var ray = new RaycastInput
                {
                    Start = transform.Position,
                    End = nextPosition,
                    Filter = new CollisionFilter
                    {
                        BelongsTo = uint.MaxValue,
                        CollidesWith = uint.MaxValue,
                        GroupIndex = 0
                    }
                };

                if (collisionWorld.CastRay(ray, out Unity.Physics.RaycastHit hit))
                {
                    float3 normal = math.normalizesafe(hit.SurfaceNormal);
                    nextPosition = hit.Position + normal * 0.06f;
                    float normalSpeed = math.dot(grenade.Velocity, normal);
                    if (normalSpeed < 0f)
                        grenade.Velocity = (grenade.Velocity - 1.55f * normalSpeed * normal) *
                            (1f - config.BounceDamping * 0.35f);
                    else
                        grenade.Velocity *= config.BounceDamping;
                }

                transform.Position = nextPosition;
                state.EntityManager.SetComponentData(grenadeEntity, transform);

                if (grenade.FuseRemaining > 0f)
                {
                    state.EntityManager.SetComponentData(grenadeEntity, grenade);
                    continue;
                }

                if (grenade.GrenadeType == 4 && !grenade.MineArmed && !grenade.MineTriggered)
                {
                    // First fuse expiry arms the mine; a later proximity trigger detonates it.
                    if (grenade.TriggerRadius <= 0f) grenade.TriggerRadius = config.MineTriggerRadius;
                    grenade.MineArmed = true;
                    grenade.FuseRemaining = float.MaxValue;
                    grenade.Velocity = float3.zero;
                    state.EntityManager.SetComponentData(grenadeEntity, grenade);
                    continue;
                }

                grenade.Exploded = true;
                grenade.ExplosionSequence++;
                grenade.LifetimeRemaining = config.PostExplosionLifetime;
                state.EntityManager.SetComponentData(grenadeEntity, grenade);

                if (grenade.GrenadeType == 2)
                    continue;
                if (grenade.GrenadeType == 3)
                {
                    using var flashPlayers = playerQuery.ToEntityArray(Allocator.Temp);
                    ApplyFlashEffect(state.EntityManager, collisionWorld, transform.Position, grenadeEntity, grenade, flashPlayers);
                    continue;
                }

                float radius = math.max(0.5f, grenade.BlastRadius);
                float radiusSq = radius * radius;
                using var players = playerQuery.ToEntityArray(Allocator.Temp);
                for (int p = 0; p < players.Length; p++)
                {
                    Entity victim = players[p];
                    if (!state.EntityManager.Exists(victim)) continue;
                    var victimVitals = state.EntityManager.GetComponentData<RECONPlayerVitals>(victim);
                    if (victimVitals.IsEliminated || victimVitals.Health <= 0) continue;
                    var victimTransform = state.EntityManager.GetComponentData<LocalTransform>(victim);
                    float3 offset = victimTransform.Position - transform.Position;
                    float distanceSq = math.lengthsq(offset);
                    if (distanceSq > radiusSq) continue;

                    float distance = math.sqrt(distanceSq);
                    int rawDamage = (int)math.ceil(grenade.MaximumDamage *
                        math.saturate(1f - distance / radius));
                    if (rawDamage <= 0) continue;

                    int armorBefore = victimVitals.Armor;
                    int armorDamage = math.min(victimVitals.Armor, rawDamage);
                    victimVitals.Armor -= armorDamage;
                    int healthDamage = math.min(victimVitals.Health, rawDamage - armorDamage);
                    victimVitals.Health -= healthDamage;
                    int appliedDamage = armorDamage + healthDamage;
                    if (appliedDamage <= 0) continue;

                    victimVitals.DamageReceived += appliedDamage;
                    victimVitals.LastArmorDamage = armorDamage;
                    victimVitals.LastHealthDamage = healthDamage;
                    victimVitals.LastDamageSource = grenade.GrenadeType == 4 ? 5 : 3;
                    victimVitals.DamageFeedbackSequence++;
                    if (armorBefore > 0 && victimVitals.Armor == 0)
                        victimVitals.ArmorBreakSequence++;

                    float3 towardBlast = math.normalizesafe(transform.Position - victimTransform.Position);
                    float3 localDirection = math.mul(math.inverse(victimTransform.Rotation), towardBlast);
                    victimVitals.DamageDirectionSequence++;
                    victimVitals.DamageDirectionX = localDirection.x;
                    victimVitals.DamageDirectionZ = localDirection.z;

                    if (victimVitals.Health <= 0)
                    {
                        victimVitals.IsEliminated = true;
                        victimVitals.LastKillerNetworkId = grenade.OwnerNetworkId;
                        victimVitals.EliminationSequence++;
                    }
                    state.EntityManager.SetComponentData(victim, victimVitals);

                    // Attribute damage and eliminations to the thrower when their player Ghost still exists.
                    for (int a = 0; a < players.Length; a++)
                    {
                        Entity attacker = players[a];
                        if (!state.EntityManager.Exists(attacker)) continue;
                        if (state.EntityManager.GetComponentData<GhostOwner>(attacker).NetworkId != grenade.OwnerNetworkId)
                            continue;
                        if (attacker != victim && state.EntityManager.HasComponent<RECONCombatStats>(attacker))
                        {
                            var stats = state.EntityManager.GetComponentData<RECONCombatStats>(attacker);
                            stats.DamageDealt += appliedDamage;
                            stats.HitConfirmSequence++;
                            stats.LastHitDamage = appliedDamage;
                            stats.LastHitWasHeadshot = false;
                            if (victimVitals.IsEliminated)
                            {
                                stats.Kills++;
                                stats.EliminationConfirmSequence++;
                            }
                            state.EntityManager.SetComponentData(attacker, stats);
                        }
                        break;
                    }
                }

                // Fragmentation throws a deterministic server-side shrapnel burst after the pressure blast.
                if (grenade.GrenadeType == 1)
                    ApplyFragmentBurst(state.EntityManager, collisionWorld, transform.Position, grenade, players);
            }
        }


        private static int GetThrowableCount(RECONPlayerVitals v, int type)
        {
            switch (type) { case 1: return v.Grenades; case 2: return v.SmokeGrenades; case 3: return v.Flashbangs; case 4: return v.ProximityMines; default: return 0; }
        }

        private static void ConsumeThrowable(ref RECONPlayerVitals v, int type)
        {
            switch (type) { case 1: v.Grenades--; break; case 2: v.SmokeGrenades--; break; case 3: v.Flashbangs--; break; case 4: v.ProximityMines--; break; }
        }

        private static void ApplyFlashEffect(EntityManager em, CollisionWorld world, float3 origin, Entity grenadeEntity, RECONGrenade grenade, NativeArray<Entity> players)
        {
            float radius = math.max(1f, grenade.FlashRadius);
            for (int i = 0; i < players.Length; i++)
            {
                Entity player = players[i];
                if (!em.Exists(player)) continue;
                var vitals = em.GetComponentData<RECONPlayerVitals>(player);
                if (vitals.IsEliminated || vitals.Health <= 0) continue;
                var tr = em.GetComponentData<LocalTransform>(player);
                float3 eye = tr.Position + new float3(0f, 1.4f, 0f);
                float3 delta = origin - eye;
                float distance = math.length(delta);
                if (distance > radius) continue;
                float3 dir = math.normalizesafe(delta);
                float facing = math.saturate((math.dot(math.mul(tr.Rotation, new float3(0f, 0f, 1f)), dir) + 0.2f) / 1.2f);
                var ray = new RaycastInput { Start = eye, End = origin, Filter = new CollisionFilter { BelongsTo = uint.MaxValue, CollidesWith = uint.MaxValue, GroupIndex = 0 } };
                if (world.CastRay(ray, out Unity.Physics.RaycastHit hit) && hit.Entity != Entity.Null && hit.Entity != player && hit.Entity != grenadeEntity && !(em.HasComponent<RECONPlayerHitbox>(hit.Entity) && em.GetComponentData<RECONPlayerHitbox>(hit.Entity).PlayerEntity == player)) continue;
                float duration = grenade.FlashDuration * math.max(0.15f, 1f - distance / radius) * math.max(0.2f, facing);
                vitals.FlashRemaining = math.max(vitals.FlashRemaining, duration);
                em.SetComponentData(player, vitals);
            }
        }

        private static void ApplyFragmentBurst(
            EntityManager entityManager, CollisionWorld collisionWorld, float3 origin,
            RECONGrenade grenade, NativeArray<Entity> players)
        {
            int count = math.clamp(grenade.FragmentCount, 4, 48);
            float range = math.max(1f, grenade.FragmentRange);
            int damage = math.clamp(grenade.FragmentDamage, 1, 25);
            // Projectile carries the server-baked tuning values for deterministic simulation.
            const float goldenAngle = 2.39996323f;

            for (int i = 0; i < count; i++)
            {
                float y = 1f - 2f * ((i + 0.5f) / count);
                float radial = math.sqrt(math.max(0f, 1f - y * y));
                float angle = i * goldenAngle;
                float3 direction = new float3(math.cos(angle) * radial, y, math.sin(angle) * radial);
                var ray = new RaycastInput
                {
                    Start = origin + direction * 0.08f,
                    End = origin + direction * range,
                    Filter = new CollisionFilter
                    {
                        BelongsTo = uint.MaxValue,
                        CollidesWith = uint.MaxValue,
                        GroupIndex = 0
                    }
                };
                if (!collisionWorld.CastRay(ray, out Unity.Physics.RaycastHit hit) ||
                    hit.Entity == Entity.Null || !entityManager.Exists(hit.Entity))
                    continue;

                Entity victim = hit.Entity;
                if (entityManager.HasComponent<RECONPlayerHitbox>(victim))
                    victim = entityManager.GetComponentData<RECONPlayerHitbox>(victim).PlayerEntity;
                if (victim == Entity.Null || !entityManager.Exists(victim) ||
                    !entityManager.HasComponent<RECONPlayerVitals>(victim) ||
                    !entityManager.HasComponent<RECONPlayerTag>(victim))
                    continue;

                var vitals = entityManager.GetComponentData<RECONPlayerVitals>(victim);
                if (vitals.IsEliminated || vitals.Health <= 0) continue;
                int armorBefore = vitals.Armor;
                int armorDamage = math.min(vitals.Armor, damage);
                vitals.Armor -= armorDamage;
                int healthDamage = math.min(vitals.Health, damage - armorDamage);
                vitals.Health -= healthDamage;
                int applied = armorDamage + healthDamage;
                if (applied <= 0) continue;

                vitals.DamageReceived += applied;
                vitals.LastArmorDamage = armorDamage;
                vitals.LastHealthDamage = healthDamage;
                vitals.LastDamageSource = 4;
                vitals.DamageFeedbackSequence++;
                if (armorBefore > 0 && vitals.Armor == 0) vitals.ArmorBreakSequence++;

                float3 towardBlast = math.normalizesafe(origin - hit.Position);
                var victimTransform = entityManager.GetComponentData<LocalTransform>(victim);
                float3 localDirection = math.mul(math.inverse(victimTransform.Rotation), towardBlast);
                vitals.DamageDirectionSequence++;
                vitals.DamageDirectionX = localDirection.x;
                vitals.DamageDirectionZ = localDirection.z;

                bool newlyEliminated = vitals.Health <= 0;
                if (newlyEliminated)
                {
                    vitals.IsEliminated = true;
                    vitals.LastKillerNetworkId = grenade.OwnerNetworkId;
                    vitals.EliminationSequence++;
                }
                entityManager.SetComponentData(victim, vitals);

                for (int a = 0; a < players.Length; a++)
                {
                    Entity attacker = players[a];
                    if (!entityManager.Exists(attacker) ||
                        entityManager.GetComponentData<GhostOwner>(attacker).NetworkId != grenade.OwnerNetworkId)
                        continue;
                    if (attacker != victim && entityManager.HasComponent<RECONCombatStats>(attacker))
                    {
                        var stats = entityManager.GetComponentData<RECONCombatStats>(attacker);
                        stats.DamageDealt += applied;
                        stats.HitConfirmSequence++;
                        stats.LastHitDamage = applied;
                        stats.LastHitWasHeadshot = false;
                        if (newlyEliminated)
                        {
                            stats.Kills++;
                            stats.EliminationConfirmSequence++;
                        }
                        entityManager.SetComponentData(attacker, stats);
                    }
                    break;
                }
            }
        }
    }
}