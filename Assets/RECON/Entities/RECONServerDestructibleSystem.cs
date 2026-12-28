using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Resolves destroyed explosive props on the server. Nearby explosive barrels are
    /// armed for the next simulation tick; weak props take radial blast damage.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerWeaponSystem))]
    public partial struct RECONServerDestructibleSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            var propsQuery = state.EntityManager.CreateEntityQuery(
                ComponentType.ReadWrite<RECONDestructible>(),
                ComponentType.ReadOnly<LocalTransform>());
            var propEntities = propsQuery.ToEntityArray(Allocator.Temp);

            // Keep destroyed barricade Ghosts briefly for client damage presentation.
            foreach (var (deployableRef, deployableEntity) in
                     SystemAPI.Query<RefRW<RECONDeployable>>().WithEntityAccess())
            {
                var deployable = deployableRef.ValueRO;
                if (deployable.Kind != 2 || !deployable.IsDestroyed)
                    continue;
                deployable.DespawnRemaining -= SystemAPI.Time.DeltaTime;
                if (deployable.DespawnRemaining <= 0f)
                    ecb.DestroyEntity(deployableEntity);
                else
                    deployableRef.ValueRW = deployable;
            }

            // A destroyed support node can invalidate explicitly linked dependent
            // sections. Process each source once; dependent failures can cascade next tick.
            for (int i = 0; i < propEntities.Length; i++)
            {
                Entity supportEntity = propEntities[i];
                if (!state.EntityManager.Exists(supportEntity))
                    continue;
                var support = state.EntityManager.GetComponentData<RECONDestructible>(supportEntity);
                if (!support.IsDestroyed || support.StructuralNodeId <= 0 ||
                    support.SupportFailureProcessed)
                    continue;

                support.SupportFailureProcessed = true;
                state.EntityManager.SetComponentData(supportEntity, support);

                for (int j = 0; j < propEntities.Length; j++)
                {
                    Entity dependentEntity = propEntities[j];
                    if (dependentEntity == supportEntity || !state.EntityManager.Exists(dependentEntity))
                        continue;
                    var dependent = state.EntityManager.GetComponentData<RECONDestructible>(dependentEntity);
                    if (dependent.IsDestroyed ||
                        dependent.RequiredSupportNodeId != support.StructuralNodeId)
                        continue;

                    dependent.Health = 0;
                    dependent.IsDestroyed = true;
                    dependent.DestructionSequence++;
                    dependent.DamageSequence++;
                    dependent.DamageStage = 3;
                    dependent.DespawnRemaining = 0.65f;
                    state.EntityManager.SetComponentData(dependentEntity, dependent);
                    if (state.EntityManager.HasComponent<PhysicsCollider>(dependentEntity))
                        ecb.RemoveComponent<PhysicsCollider>(dependentEntity);
                }
            }

            // Keep destroyed non-explosive Ghosts alive briefly so clients can render
            // the destruction event before the server despawns them.
            foreach (var (propRef, propEntity) in
                     SystemAPI.Query<RefRW<RECONDestructible>>().WithEntityAccess())
            {
                var destroyedProp = propRef.ValueRO;
                if (destroyedProp.Kind == 4 || !destroyedProp.IsDestroyed)
                    continue;
                destroyedProp.DespawnRemaining -= SystemAPI.Time.DeltaTime;
                if (destroyedProp.DespawnRemaining <= 0f)
                    ecb.DestroyEntity(propEntity);
                else
                    propRef.ValueRW = destroyedProp;
            }

            foreach (var (prop, transform, entity) in
                     SystemAPI.Query<RefRO<RECONDestructible>, RefRO<LocalTransform>>()
                         .WithEntityAccess())
            {
                var destructible = prop.ValueRO;
                if (destructible.Kind != 4 || !destructible.IsDestroyed)
                    continue;

                float3 blastCenter = transform.ValueRO.Position;
                float radius = math.max(0.1f, destructible.BlastRadius);
                float chainRadius = math.max(0f, destructible.ChainReactionRadius);
                int maximumDamage = math.max(1, destructible.BlastDamage);

                foreach (var (vitalsRef, playerTransform) in
                         SystemAPI.Query<RefRW<RECONPlayerVitals>, RefRO<LocalTransform>>()
                             .WithAll<RECONPlayerTag>())
                {
                    var vitals = vitalsRef.ValueRW;
                    if (vitals.IsEliminated || vitals.Health <= 0)
                        continue;

                    float distance = math.distance(blastCenter, playerTransform.ValueRO.Position);
                    if (distance >= radius)
                        continue;

                    float falloff = 1f - math.saturate(distance / radius);
                    int incoming = math.max(1, (int)math.round(maximumDamage * falloff));
                    int armorBefore = vitals.Armor;
                    int absorbed = math.min(vitals.Armor, incoming);
                    vitals.Armor -= absorbed;
                    int healthDamage = math.min(vitals.Health, incoming - absorbed);
                    vitals.Health -= healthDamage;
                    int actualDamage = absorbed + healthDamage;

                    if (actualDamage > 0)
                    {
                        vitals.LastArmorDamage = absorbed;
                        vitals.LastHealthDamage = healthDamage;
                        vitals.LastDamageSource = 7;
                        vitals.DamageFeedbackSequence++;
                        vitals.DamageReceived += actualDamage;
                        if (armorBefore > 0 && vitals.Armor == 0)
                            vitals.ArmorBreakSequence++;

                        float3 towardBlast = math.normalizesafe(
                            blastCenter - playerTransform.ValueRO.Position,
                            new float3(0f, 0f, 0f));
                        float3 localDirection = math.mul(
                            math.inverse(playerTransform.ValueRO.Rotation), towardBlast);
                        float2 horizontal = math.normalizesafe(
                            new float2(localDirection.x, localDirection.z),
                            new float2(0f, 1f));
                        vitals.DamageDirectionX = horizontal.x;
                        vitals.DamageDirectionZ = horizontal.y;
                        vitals.DamageDirectionSequence++;
                    }

                    if (vitals.Health <= 0 && !vitals.IsEliminated)
                    {
                        vitals.Health = 0;
                        vitals.IsEliminated = true;
                        vitals.LastKillerNetworkId = 0;
                        vitals.EliminationSequence++;
                    }

                    vitalsRef.ValueRW = vitals;
                }

                // Blast pressure damages weak structures and arms nearby barrels.
                for (int i = 0; i < propEntities.Length; i++)
                {
                    Entity otherEntity = propEntities[i];
                    if (otherEntity == entity || !state.EntityManager.Exists(otherEntity))
                        continue;

                    var other = state.EntityManager.GetComponentData<RECONDestructible>(otherEntity);
                    if (other.IsDestroyed)
                        continue;
                    var otherTransform = state.EntityManager.GetComponentData<LocalTransform>(otherEntity);
                    float distance = math.distance(blastCenter, otherTransform.Position);
                    if (distance >= radius)
                        continue;

                    if (other.Kind == 4 && distance <= chainRadius)
                    {
                        other.Health = 0;
                        other.IsDestroyed = true;
                        other.DestructionSequence++;
                        ecb.SetComponent(otherEntity, other);
                        continue;
                    }

                    float propFalloff = 1f - math.saturate(distance / radius);
                    int propDamage = math.max(1, (int)math.round(maximumDamage * propFalloff));
                    other.Health = math.max(0, other.Health - propDamage);
                    other.DamageSequence++;
                    float remainingHealth = other.MaxHealth > 0
                        ? (float)other.Health / other.MaxHealth : 0f;
                    other.DamageStage = remainingHealth <= 0.15f ? (byte)3 :
                        remainingHealth <= 0.40f ? (byte)2 :
                        remainingHealth < 1f ? (byte)1 : (byte)0;
                    if (other.Health == 0)
                    {
                        other.IsDestroyed = true;
                        other.DestructionSequence++;
                        if (other.Kind != 4)
                        {
                            other.DespawnRemaining = 0.65f;
                            if (state.EntityManager.HasComponent<PhysicsCollider>(otherEntity))
                                ecb.RemoveComponent<PhysicsCollider>(otherEntity);
                        }
                    }
                    state.EntityManager.SetComponentData(otherEntity, other);
                }

                ecb.DestroyEntity(entity);
            }

            ecb.Playback(state.EntityManager);
            ecb.Dispose();
            propEntities.Dispose();
            propsQuery.Dispose();
        }
    }
}