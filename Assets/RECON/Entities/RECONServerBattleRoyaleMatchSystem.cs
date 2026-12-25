using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

namespace RECON.Entities
{
    /// <summary>
    /// Server-authoritative Battle Royale lifecycle. The warmup barrier opens only when
    /// every player in the trusted Matchmaker roster has completed Netcode admission and spawned.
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
        private bool rosterWaitStarted;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var query = SystemAPI.QueryBuilder()
                .WithAll<RECONPlayerTag, RECONPlayerVitals, RECONMatchRuntime,
                    RECONMatchConfig, GhostOwner>()
                .Build();

            using var entities = query.ToEntityArray(Allocator.Temp);
            if (entities.Length == 0)
                return;

            var vitalsLookup = SystemAPI.GetComponentLookup<RECONPlayerVitals>(true);
            var ownerLookup = SystemAPI.GetComponentLookup<GhostOwner>(true);
            var runtimeLookup = SystemAPI.GetComponentLookup<RECONMatchRuntime>(false);
            var configLookup = SystemAPI.GetComponentLookup<RECONMatchConfig>(true);

            Entity canonicalEntity = entities[0];
            RECONMatchRuntime runtime = runtimeLookup[canonicalEntity];
            for (int i = 1; i < entities.Length; i++)
            {
                var candidate = runtimeLookup[entities[i]];
                if (candidate.MatchSequence > runtime.MatchSequence ||
                    (candidate.MatchSequence == runtime.MatchSequence && candidate.State > runtime.State))
                {
                    canonicalEntity = entities[i];
                    runtime = candidate;
                }
            }

            RECONMatchConfig config = configLookup[canonicalEntity];
            int registered = entities.Length;
            int alive = 0;
            int lastAliveNetworkId = 0;

            for (int i = 0; i < entities.Length; i++)
            {
                var vitals = vitalsLookup[entities[i]];
                if (!vitals.IsEliminated && vitals.Health > 0)
                {
                    alive++;
                    lastAliveNetworkId = ownerLookup[entities[i]].NetworkId;
                }
            }

            float deltaTime = SystemAPI.Time.DeltaTime;
            runtime.AlivePlayers = alive;

            // The trusted Matchmaker roster is loaded before the server listens.
            // NetworkId is assigned to each roster entry only after its player Ghost spawns.
            int expectedPlayers = registered;
            int connectedRosterPlayers = registered;
            bool hasAdmissionRoster = SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out var roster);
            if (hasAdmissionRoster)
            {
                expectedPlayers = roster.Length;
                connectedRosterPlayers = 0;
                for (int i = 0; i < roster.Length; i++)
                    if (roster[i].IsAdmitted && roster[i].NetworkId > 0)
                        connectedRosterPlayers++;
            }

            runtime.ExpectedPlayers = expectedPlayers;
            runtime.ConnectedPlayers = connectedRosterPlayers;
            runtime.RosterReady = expectedPlayers > 0 && connectedRosterPlayers >= expectedPlayers;

            if (runtime.State == Waiting && registered > 0)
            {
                if (!rosterWaitStarted)
                {
                    rosterWaitStarted = true;
                    rosterWaitElapsed = 0f;
                }

                if (runtime.RosterReady)
                {
                    runtime.State = Warmup;
                    runtime.WarmupRemaining = config.WarmupDuration;
                    runtime.RemainingTime = config.MatchDuration;
                }
                else
                {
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
            }

            if (runtime.State == Warmup)
            {
                runtime.WarmupRemaining = Unity.Mathematics.math.max(0f, runtime.WarmupRemaining - deltaTime);
                if (runtime.WarmupRemaining <= 0f &&
                    runtime.RosterReady &&
                    alive >= config.MinimumPlayers &&
                    registered == expectedPlayers &&
                    registered <= config.MaximumPlayers)
                {
                    runtime.State = InProgress;
                    runtime.ParticipantsAtStart = alive;
                    runtime.RemainingTime = config.MatchDuration;
                    runtime.WinnerNetworkId = 0;
                    runtime.MatchSequence++;
                }
            }
            else if (runtime.State == InProgress)
            {
                runtime.RemainingTime = Unity.Mathematics.math.max(0f, runtime.RemainingTime - deltaTime);
                if (runtime.ParticipantsAtStart >= config.MinimumPlayers && alive <= 1)
                {
                    runtime.State = Completed;
                    runtime.WinnerNetworkId = alive == 1 ? lastAliveNetworkId : 0;
                }
                else if (runtime.RemainingTime <= 0f)
                {
                    runtime.State = Completed;
                    runtime.WinnerNetworkId = alive == 1 ? lastAliveNetworkId : 0;
                }
            }

            for (int i = 0; i < entities.Length; i++)
                runtimeLookup[entities[i]] = runtime;
        }
    }
}
