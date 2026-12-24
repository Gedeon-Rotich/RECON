using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Physics;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Server-authoritative grenade launch, ballistic movement, bounce, fuse and radial damage.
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
                    input.ValueRO.SmokeGrenadeHeld ? 2 : 0;
                bool canCook = match.State == 2 && !health.IsEliminated && health.Health > 0 &&
                    (cooldown.CookingType == 2 ? health.SmokeGrenades > 0 :
                     cooldown.CookingType == 1 ? health.Grenades > 0 :
                     requestedType == 2 ? health.SmokeGrenades > 0 : health.Grenades > 0) &&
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
                    Velocity = direction * config.LaunchSpeed + new float3(0f, 1.5f, 0f),
                    Gravity = config.Gravity,
                    BlastRadius = thrownType == 2 ? config.SmokeCloudRadius : config.BlastRadius,
                    MaximumDamage = thrownType == 2 ? 0f : config.MaximumDamage,
                    LifetimeRemaining = 0f
                });

                if (thrownType == 2) health.SmokeGrenades--;
                else health.Grenades--;
                vitals.ValueRW = health;
                cooldown.NextAllowedThrowTime = now + config.ThrowCooldown;
                throwState.ValueRW = cooldown;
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

                grenade.FuseRemaining -= dt;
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

                grenade.Exploded = true;
                grenade.ExplosionSequence++;
                grenade.LifetimeRemaining = grenade.GrenadeType == 2
                    ? config.SmokeCloudDuration : config.PostExplosionLifetime;
                state.EntityManager.SetComponentData(grenadeEntity, grenade);

                if (grenade.GrenadeType == 2)
                    continue; // Smoke is an area-denial/visibility effect, never a damage event.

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
                    victimVitals.LastDamageSource = 3;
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
            }
        }
    }
}