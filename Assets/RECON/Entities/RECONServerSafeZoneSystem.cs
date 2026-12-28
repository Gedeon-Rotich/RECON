using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Dedicated-server authority for Battle Royale safe-zone timing and out-of-zone damage.
    /// The same compact snapshot is copied to every player Ghost for client HUD replication.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerBattleRoyaleMatchSystem))]
    public partial struct RECONServerSafeZoneSystem : ISystem
    {
        private const int InProgress = 2;
        private const int Completed = 3;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.TryGetSingleton<RECONMatchCheckpointControl>(out var checkpointControl) &&
                checkpointControl.RestoreBarrierActive)
                return;

            var query = SystemAPI.QueryBuilder()
                .WithAll<RECONPlayerTag, RECONPlayerVitals, RECONMatchRuntime,
                    RECONSafeZoneConfig, GhostOwner, LocalTransform>()
                .Build();

            using var entities = query.ToEntityArray(Allocator.Temp);
            if (entities.Length == 0)
                return;

            var runtimeLookup = SystemAPI.GetComponentLookup<RECONMatchRuntime>(false);
            var configLookup = SystemAPI.GetComponentLookup<RECONSafeZoneConfig>(true);
            var vitalsLookup = SystemAPI.GetComponentLookup<RECONPlayerVitals>(false);
            var transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true);

            Entity canonical = entities[0];
            RECONMatchRuntime runtime = runtimeLookup[canonical];
            for (int i = 1; i < entities.Length; i++)
            {
                var candidate = runtimeLookup[entities[i]];
                if (candidate.MatchSequence > runtime.MatchSequence ||
                    (candidate.MatchSequence == runtime.MatchSequence && candidate.State > runtime.State) ||
                    (candidate.MatchSequence == runtime.MatchSequence && candidate.State == runtime.State &&
                     candidate.SafeZoneActive && !runtime.SafeZoneActive) ||
                    (candidate.MatchSequence == runtime.MatchSequence && candidate.State == runtime.State &&
                     candidate.SafeZoneActive == runtime.SafeZoneActive && candidate.SafeZonePhase > runtime.SafeZonePhase))
                {
                    canonical = entities[i];
                    runtime = candidate;
                }
            }

            RECONSafeZoneConfig config = configLookup[canonical];
            float dt = SystemAPI.Time.DeltaTime;

            if (runtime.State == InProgress)
            {
                if (!runtime.SafeZoneActive)
                {
                    runtime.SafeZoneActive = true;
                    runtime.SafeZoneShrinking = false;
                    runtime.SafeZonePhase = 0;
                    runtime.SafeZoneTotalPhases = math.max(1, config.TotalPhases);
                    runtime.SafeZoneRadius = config.InitialRadius;
                    runtime.SafeZoneTargetRadius = GetTargetRadius(config, 0);
                    runtime.SafeZoneWaitRemaining = config.InitialDelay;
                    runtime.SafeZoneShrinkRemaining = 0f;
                    runtime.SafeZoneDamageTimer = 0f;
                    runtime.SafeZoneCenter = config.Center;
                }

                UpdateSchedule(ref runtime, config, dt);
                ApplyZoneDamage(ref runtime, config, entities,
                    ref vitalsLookup, ref transformLookup, dt);
            }
            else if (runtime.State == Completed)
            {
                runtime.SafeZoneActive = false;
                runtime.SafeZoneShrinking = false;
                runtime.SafeZoneWaitRemaining = 0f;
                runtime.SafeZoneShrinkRemaining = 0f;
            }

            for (int i = 0; i < entities.Length; i++)
                runtimeLookup[entities[i]] = runtime;
        }

        private static void UpdateSchedule(ref RECONMatchRuntime runtime,
            RECONSafeZoneConfig config, float dt)
        {
            if (runtime.SafeZoneShrinking)
            {
                runtime.SafeZoneShrinkRemaining = math.max(0f, runtime.SafeZoneShrinkRemaining - dt);
                float elapsed = config.ShrinkDuration - runtime.SafeZoneShrinkRemaining;
                float progress = math.saturate(elapsed / math.max(1f, config.ShrinkDuration));
                float startRadius = runtime.SafeZonePhase == 0
                    ? config.InitialRadius
                    : GetTargetRadius(config, runtime.SafeZonePhase - 1);
                runtime.SafeZoneRadius = math.lerp(startRadius, runtime.SafeZoneTargetRadius, progress);

                if (runtime.SafeZoneShrinkRemaining <= 0f)
                {
                    runtime.SafeZoneRadius = runtime.SafeZoneTargetRadius;
                    runtime.SafeZoneShrinking = false;
                    runtime.SafeZonePhase++;
                    if (runtime.SafeZonePhase < config.TotalPhases)
                    {
                        runtime.SafeZoneWaitRemaining = config.InterPhaseWait;
                        runtime.SafeZoneTargetRadius = GetTargetRadius(config, runtime.SafeZonePhase);
                    }
                    else
                    {
                        runtime.SafeZoneWaitRemaining = 0f;
                        runtime.SafeZoneTargetRadius = config.FinalRadius;
                    }
                }
                return;
            }

            if (runtime.SafeZonePhase >= config.TotalPhases)
                return;

            runtime.SafeZoneWaitRemaining = math.max(0f, runtime.SafeZoneWaitRemaining - dt);
            if (runtime.SafeZoneWaitRemaining <= 0f)
            {
                runtime.SafeZoneTargetRadius = GetTargetRadius(config, runtime.SafeZonePhase);
                runtime.SafeZoneShrinkRemaining = config.ShrinkDuration;
                runtime.SafeZoneShrinking = true;
            }
        }

        private static float GetTargetRadius(RECONSafeZoneConfig config, int phaseIndex)
        {
            if (config.TotalPhases <= 1 || phaseIndex >= config.TotalPhases - 1)
                return config.FinalRadius;
            if (phaseIndex <= 0)
                return config.FirstTargetRadius;

            float t = (float)phaseIndex / (config.TotalPhases - 1);
            return math.lerp(config.FirstTargetRadius, config.FinalRadius, t);
        }

        private static void ApplyZoneDamage(ref RECONMatchRuntime runtime,
            RECONSafeZoneConfig config, NativeArray<Entity> entities,
            ref ComponentLookup<RECONPlayerVitals> vitalsLookup,
            ref ComponentLookup<LocalTransform> transformLookup, float dt)
        {
            if (config.DamagePerTick <= 0f)
                return;

            runtime.SafeZoneDamageTimer += dt;
            if (runtime.SafeZoneDamageTimer < config.DamageInterval)
                return;

            runtime.SafeZoneDamageTimer %= config.DamageInterval;
            float radiusSq = runtime.SafeZoneRadius * runtime.SafeZoneRadius;
            float2 center = runtime.SafeZoneCenter;

            for (int i = 0; i < entities.Length; i++)
            {
                Entity player = entities[i];
                var vitals = vitalsLookup[player];
                if (vitals.IsEliminated || vitals.Health <= 0)
                    continue;

                float3 position = transformLookup[player].Position;
                float2 offset = position.xz - center;
                if (math.lengthsq(offset) <= radiusSq)
                    continue;

                float damage = config.DamagePerTick;
                int armorBeforeHit = vitals.Armor;
                int requestedDamage = (int)math.ceil(damage);
                int armorDamage = math.min(vitals.Armor, requestedDamage);
                vitals.Armor -= armorDamage;
                int healthDamage = math.min(vitals.Health, requestedDamage - armorDamage);
                vitals.Health -= healthDamage;
                int actualDamage = armorDamage + healthDamage;
                vitals.LastArmorDamage = armorDamage;
                vitals.LastHealthDamage = healthDamage;
                vitals.LastDamageSource = 2;
                if (actualDamage > 0)
                {
                    vitals.DamageFeedbackSequence++;
                    if (armorBeforeHit > 0 && vitals.Armor == 0)
                        vitals.ArmorBreakSequence++;
                }
                vitals.DamageReceived += actualDamage;
                if (vitals.Health <= 0)
                {
                    vitals.IsEliminated = true;
                    vitals.LastKillerNetworkId = 0; // Zone/environment eliminations reveal no player identity.
                    vitals.EliminationSequence++;
                }

                vitalsLookup[player] = vitals;
            }
        }
    }
}
