using Unity.Collections;
using Unity.Entities;
using Unity.Netcode;

namespace RECON.Entities
{
    /// <summary>
    /// Server-authoritative Battle Royale lifecycle.
    /// Match state is mirrored onto player Ghosts so each client receives the same
    /// lifecycle snapshot through ordinary Ghost replication.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerWeaponSystem))]
    public partial struct RECONServerBattleRoyaleMatchSystem : ISystem
    {
        private const int Waiting = 0;
        private const int Warmup = 1;
        private const int InProgress = 2;
        private const int Completed = 3;
        private const float RosterConnectTimeout = 90f;
        private float rosterWaitElapsed;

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
                .WithAll<RECONPlayerTag, RECONPlayerVitals, RECONCombatStats,
                    RECONMatchRuntime, RECONMatchConfig, GhostOwner>()
                .Build();

            using var entities = query.ToEntityArray(Allocator.Temp);
            if (entities.Length == 0)
                return;

            var vitalsLookup = SystemAPI.GetComponentLookup<RECONPlayerVitals>(true);
            var ownerLookup = SystemAPI.GetComponentLookup<GhostOwner>(true);
            var runtimeLookup = SystemAPI.GetComponentLookup<RECONMatchRuntime>(false);
            var configLookup = SystemAPI.GetComponentLookup<RECONMatchConfig>(true);
            var combatLookup = SystemAPI.GetComponentLookup<RECONCombatStats>(true);
            var squadLookup = SystemAPI.GetComponentLookup<RECONSquadMembership>(true);

            Entity canonicalEntity = entities[0];
            RECONMatchRuntime runtime = runtimeLookup[canonicalEntity];

            // A newly spawned Ghost begins with default baked state. Prefer the
            // most advanced existing match snapshot so a late entity cannot reset it.
            for (int i = 1; i < entities.Length; i++)
            {
                var candidate = runtimeLookup[entities[i]];
                if (candidate.MatchSequence > runtime.MatchSequence ||
                    (candidate.MatchSequence == runtime.MatchSequence &&
                     candidate.State > runtime.State))
                {
                    canonicalEntity = entities[i];
                    runtime = candidate;
                }
            }

            RECONMatchConfig config = configLookup[canonicalEntity];

            int registered = 0;
            int alive = 0;
            int lastAliveNetworkId = 0;
            int disconnectedAlive = 0;

            for (int i = 0; i < entities.Length; i++)
            {
                Entity player = entities[i];
                registered++;

                var vitals = vitalsLookup[player];
                if (!vitals.IsEliminated && vitals.Health > 0)
                {
                    alive++;
                    lastAliveNetworkId = ownerLookup[player].NetworkId;
                }
            }

            int expectedPlayers = registered;
            if (SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out var admissionRoster))
            {
                expectedPlayers = 0;
                for (int i = 0; i < admissionRoster.Length; i++)
                {
                    var entry = admissionRoster[i];
                    if (entry.IsAdmitted) expectedPlayers++;
                    if (entry.NetworkId == 0 && entry.HasEverSpawned &&
                        entry.IsAdmitted && !entry.RecoveryWasEliminated)
                    {
                        alive++;
                        disconnectedAlive++;
                    }
                }
            }
            runtime.ConnectedPlayers = registered;
            runtime.ExpectedPlayers = expectedPlayers;
            runtime.RosterReady = expectedPlayers > 0 && registered == expectedPlayers;

            // Defence in depth: never let an unexpected Ghost or admission-roster entry
            // push a running server beyond the baked player cap.
            if (registered > config.MaximumPlayers || expectedPlayers > config.MaximumPlayers)
            {
                runtime.State = Completed;
                runtime.WinnerNetworkId = 0;
                runtime.ParticipantsAtStart = 0;
                runtime.RosterReady = false;
                if (SystemAPI.TryGetSingletonEntity<RECONMatchAdmissionConfig>(out var invalidRosterEntity) &&
                    state.EntityManager.HasComponent<RECONAdmissionRosterStatus>(invalidRosterEntity))
                {
                    var invalidRosterStatus = state.EntityManager.GetComponentData<RECONAdmissionRosterStatus>(invalidRosterEntity);
                    invalidRosterStatus.State = 3;
                    state.EntityManager.SetComponentData(invalidRosterEntity, invalidRosterStatus);
                }

                for (int i = 0; i < entities.Length; i++)
                    runtimeLookup[entities[i]] = runtime;
                return;
            }

            float deltaTime = SystemAPI.Time.DeltaTime;
            runtime.AlivePlayers = alive;

            if (runtime.State == Waiting && registered > 0)
            {
                runtime.State = Warmup;
                runtime.WarmupRemaining = config.WarmupDuration;
                runtime.RemainingTime = config.MatchDuration;
            }

            if (runtime.State == Warmup)
            {
                if (registered != expectedPlayers || !runtime.RosterReady)
                {
                    runtime.WarmupRemaining = config.WarmupDuration;
                    rosterWaitElapsed += deltaTime;
                    if (rosterWaitElapsed >= RosterConnectTimeout)
                    {
                        runtime.State = Completed;
                        runtime.WinnerNetworkId = 0;
                        if (SystemAPI.TryGetSingletonEntity<RECONMatchAdmissionConfig>(out var admissionEntity) &&
                            state.EntityManager.HasComponent<RECONAdmissionRosterStatus>(admissionEntity))
                        {
                            var status = state.EntityManager.GetComponentData<RECONAdmissionRosterStatus>(admissionEntity);
                            status.State = 3;
                            state.EntityManager.SetComponentData(admissionEntity, status);
                        }
                    }
                }
                else
                {
                    rosterWaitElapsed = 0f;
                    runtime.WarmupRemaining = runtime.AircraftPhase == 2
                        ? Unity.Mathematics.math.max(0f, runtime.WarmupRemaining - deltaTime)
                        : config.WarmupDuration;
                    if (runtime.AircraftPhase == 2 && runtime.WarmupRemaining <= 0f &&
                        alive >= config.MinimumPlayers &&
                        registered <= config.MaximumPlayers)
                    {
                        runtime.State = InProgress;
                        runtime.ParticipantsAtStart = alive;
                        runtime.RemainingTime = config.MatchDuration;
                        runtime.WinnerNetworkId = 0;
                        runtime.MatchSequence++;
                    }
                }
            }
            else if (runtime.State == InProgress)
            {
                runtime.RemainingTime = Unity.Mathematics.math.max(
                    0f, runtime.RemainingTime - deltaTime);

                bool soleSurvivorIsDisconnected = alive == 1 &&
                    disconnectedAlive == 1 && lastAliveNetworkId == 0;
                if (runtime.ParticipantsAtStart >= config.MinimumPlayers &&
                    alive <= 1 && !soleSurvivorIsDisconnected)
                {
                    runtime.State = Completed;
                    runtime.WinnerNetworkId = alive == 1 ? lastAliveNetworkId : 0;
                }
                else if (runtime.RemainingTime <= 0f && !soleSurvivorIsDisconnected)
                {
                    runtime.State = Completed;
                    runtime.WinnerNetworkId = alive == 1 ? lastAliveNetworkId : 0;
                }
            }

            if (runtime.State == Completed &&
                SystemAPI.TryGetSingletonEntity<RECONMatchResultSummary>(out var resultEntity) &&
                SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out var resultRoster))
                CapturePersistentParticipantResults(ref state, resultEntity, resultRoster, runtime,
                    entities, ownerLookup, vitalsLookup, combatLookup, squadLookup);

            // Every connected player Ghost carries the same replicated match snapshot.
            for (int i = 0; i < entities.Length; i++)
                runtimeLookup[entities[i]] = runtime;
        }

        private static void CapturePersistentParticipantResults(
            ref SystemState state,
            Entity resultEntity,
            DynamicBuffer<RECONMatchAdmissionEntry> roster,
            RECONMatchRuntime runtime,
            NativeArray<Entity> playerEntities,
            ComponentLookup<GhostOwner> ownerLookup,
            ComponentLookup<RECONPlayerVitals> vitalsLookup,
            ComponentLookup<RECONCombatStats> combatLookup,
            ComponentLookup<RECONSquadMembership> squadLookup)
        {
            var summary = state.EntityManager.GetComponentData<RECONMatchResultSummary>(resultEntity);
            if (summary.Captured || !state.EntityManager.HasBuffer<RECONMatchParticipantResult>(resultEntity))
                return;

            var records = state.EntityManager.GetBuffer<RECONMatchParticipantResult>(resultEntity);
            records.Clear();
            FixedString64Bytes winnerPlayerId = default;
            int captured = 0;

            for (int i = 0; i < roster.Length; i++)
            {
                var entry = roster[i];
                // Keep even players who never connected: the trusted Matchmaker roster
                // defines the participant set, not the transient Ghost population.
                Entity livePlayer = Entity.Null;
                if (entry.NetworkId > 0)
                {
                    for (int p = 0; p < playerEntities.Length; p++)
                    {
                        Entity candidate = playerEntities[p];
                        if (ownerLookup[candidate].NetworkId != entry.NetworkId) continue;
                        livePlayer = candidate;
                        break;
                    }
                }

                RECONPlayerVitals vitals = entry.HasRecoverySnapshot
                    ? entry.RecoverySnapshot.Vitals : default;
                RECONCombatStats combat = entry.HasRecoverySnapshot
                    ? entry.RecoverySnapshot.CombatStats : default;
                int squadId = entry.SquadId;

                if (livePlayer != Entity.Null)
                {
                    vitals = vitalsLookup[livePlayer];
                    combat = combatLookup[livePlayer];
                    if (squadLookup.HasComponent(livePlayer))
                        squadId = squadLookup[livePlayer].SquadId;
                }

                bool eliminated = entry.RecoveryWasEliminated || vitals.IsEliminated ||
                    (entry.HasEverSpawned && !entry.IsAdmitted);
                bool winner = runtime.WinnerNetworkId > 0 &&
                    entry.NetworkId == runtime.WinnerNetworkId;
                if (winner) winnerPlayerId = entry.UnityPlayerId;

                records.Add(new RECONMatchParticipantResult
                {
                    UnityPlayerId = entry.UnityPlayerId,
                    SquadId = squadId,
                    NetworkIdAtCapture = entry.NetworkId,
                    Kills = Unity.Mathematics.math.max(0, combat.Kills),
                    DamageDealt = Unity.Mathematics.math.max(0f, combat.DamageDealt),
                    DamageReceived = Unity.Mathematics.math.max(0f, vitals.DamageReceived),
                    EliminationSequence = Unity.Mathematics.math.max(0, vitals.EliminationSequence),
                    WasEliminated = eliminated,
                    WasConnectedAtCapture = livePlayer != Entity.Null,
                    IsWinner = winner,
                    Placement = 0
                });
                captured++;
            }

            summary.Captured = true;
            summary.MatchSequence = runtime.MatchSequence;
            summary.WinnerNetworkId = runtime.WinnerNetworkId;
            summary.WinnerUnityPlayerId = winnerPlayerId;
            summary.AlivePlayers = runtime.AlivePlayers;
            summary.ParticipantsAtStart = runtime.ParticipantsAtStart;
            summary.ParticipantCount = captured;
            summary.CapturedAtUnixSeconds = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            state.EntityManager.SetComponentData(resultEntity, summary);
        }
    }
}
