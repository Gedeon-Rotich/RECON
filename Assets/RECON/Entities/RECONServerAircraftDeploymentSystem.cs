using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Server-owned aircraft route and pass scheduler. It publishes the plane's
    /// position and schedule to player Ghosts; it boards the initial roster, boards eligible Solo redeployments on later passes,
    /// and launches Recommission winners immediately. Descent is simulated by the movement system.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerBattleRoyaleMatchSystem))]
    public partial struct RECONServerAircraftDeploymentSystem : ISystem
    {
        private EntityQuery players;

        private const int WaitingForInitialPass = 0;
        private const int InitialPass = 1;
        private const int Scheduled = 2;
        private const int RedeploymentPass = 3;
        private const int Closed = 4;

        public void OnCreate(ref SystemState state)
        {
            players = state.GetEntityQuery(
                ComponentType.ReadWrite<RECONMatchRuntime>(),
                ComponentType.ReadWrite<RECONAircraftPlayerState>(),
                ComponentType.ReadWrite<RECONPlayerMovementState>(),
                ComponentType.ReadWrite<RECONPlayerRedeploymentState>(),
                ComponentType.ReadWrite<RECONPlayerVitals>(),
                ComponentType.ReadWrite<LocalTransform>(),
                ComponentType.ReadOnly<RECONPlayerInput>(),
                ComponentType.ReadOnly<GhostOwner>(),
                ComponentType.ReadOnly<RECONPlayerTag>());
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (players.IsEmptyIgnoreFilter ||
                !SystemAPI.TryGetSingleton<RECONAircraftDeploymentConfig>(out var config))
                return;

            using var entities = players.ToEntityArray(Allocator.Temp);
            var runtimeLookup = state.GetComponentLookup<RECONMatchRuntime>(false);
            var deploymentLookup = state.GetComponentLookup<RECONAircraftPlayerState>(false);
            var transformLookup = state.GetComponentLookup<LocalTransform>(false);
            var movementLookup = state.GetComponentLookup<RECONPlayerMovementState>(false);
            var flowLookup = state.GetComponentLookup<RECONPlayerRedeploymentState>(false);
            var vitalsLookup = state.GetComponentLookup<RECONPlayerVitals>(false);
            var inputLookup = state.GetComponentLookup<RECONPlayerInput>(true);
            var ownerLookup = state.GetComponentLookup<GhostOwner>(true);
            runtimeLookup.Update(ref state);
            deploymentLookup.Update(ref state);
            transformLookup.Update(ref state);
            movementLookup.Update(ref state);
            flowLookup.Update(ref state);
            vitalsLookup.Update(ref state);
            inputLookup.Update(ref state);
            ownerLookup.Update(ref state);

            var runtime = runtimeLookup[entities[0]];
            for (int i = 1; i < entities.Length; i++)
            {
                var candidate = runtimeLookup[entities[i]];
                if (candidate.MatchSequence > runtime.MatchSequence ||
                    (candidate.MatchSequence == runtime.MatchSequence && candidate.State > runtime.State))
                    runtime = candidate;
            }

            float deltaTime = SystemAPI.Time.DeltaTime;
            bool hasRecommissionArena = SystemAPI.TryGetSingleton<RECONRecommissionArenaConfig>(out var recommissionArena);
            float routeDistance = math.distance(config.RouteStart, config.RouteEnd);
            float passDuration = routeDistance / math.max(1f, config.SpeedMetersPerSecond);
            if (passDuration <= 0f)
                return;

            if (runtime.State == 3)
            {
                runtime.AircraftPhase = Closed;
                runtime.AircraftPassRemaining = 0f;
                runtime.AircraftJumpWindowRemaining = 0f;
            }
            else if (runtime.AircraftPhase == WaitingForInitialPass &&
                     runtime.State == 1 && runtime.RosterReady)
            {
                BeginPass(ref runtime, config, passDuration, false);
                runtime.AircraftPhase = InitialPass;
            }
            else if (runtime.AircraftPhase == InitialPass || runtime.AircraftPhase == RedeploymentPass)
            {
                runtime.AircraftPassRemaining = math.max(0f, runtime.AircraftPassRemaining - deltaTime);
                runtime.AircraftJumpWindowRemaining = runtime.AircraftPassRemaining;
                float progress = 1f - runtime.AircraftPassRemaining / math.max(0.01f, runtime.AircraftPassDuration);
                float3 routePoint = runtime.AircraftDirection == 0
                    ? math.lerp(config.RouteStart, config.RouteEnd, progress)
                    : math.lerp(config.RouteEnd, config.RouteStart, progress);
                runtime.AircraftPosition = new float3(routePoint.x, config.Altitude, routePoint.z);
                if (runtime.AircraftPassRemaining <= 0f)
                {
                    runtime.AircraftPhase = Scheduled;
                    runtime.AircraftJumpWindowRemaining = 0f;
                    runtime.NextAircraftRemaining = config.RedeploymentIntervalSeconds;
                }
            }
            else if (runtime.AircraftPhase == Scheduled && runtime.State == 2)
            {
                if (runtime.RemainingTime <= config.FinalRedeploymentCutoffSeconds)
                {
                    runtime.AircraftPhase = Closed;
                    runtime.NextAircraftRemaining = 0f;
                }
                else
                {
                    runtime.NextAircraftRemaining = math.max(0f, runtime.NextAircraftRemaining - deltaTime);
                    if (runtime.NextAircraftRemaining <= 0f)
                    {
                        BeginPass(ref runtime, config, passDuration, true);
                        runtime.AircraftPhase = RedeploymentPass;
                    }
                }
            }

            for (int i = 0; i < entities.Length; i++)
            {
                Entity player = entities[i];
                var deployment = deploymentLookup[player];
                var playerTransform = transformLookup[player];
                var movement = movementLookup[player];
                var flow = flowLookup[player];
                var vitals = vitalsLookup[player];

                // Recommission winners return immediately, above both the aircraft altitude
                // and their recorded elimination position. This is not an aircraft wait.
                if (runtime.State == 2 && flow.FlowState == 5 && deployment.State == 0 && hasRecommissionArena)
                {
                    float returnAltitude = math.max(
                        config.Altitude + recommissionArena.ReturnAboveAircraftMeters,
                        flow.LastEliminationPosition.y + recommissionArena.ReturnAboveEliminationMeters);
                    playerTransform.Position = new float3(
                        flow.LastEliminationPosition.x, returnAltitude, flow.LastEliminationPosition.z);
                    deployment.State = 2;
                    deployment.DeploymentSequence = runtime.AircraftPassSequence;
                    movement.VerticalVelocity = -12f;
                    flow.FlowState = 0;
                    flow.HasObservedElimination = false;
                    vitals.IsEliminated = false;
                    vitals.Health = math.max(1, vitals.MaxHealth);
                    vitals.Armor = 0;
                }

                // Initial insertion boards living admitted players. Later passes board only
                // Solo players with their one free aircraft redeployment still available.
                bool initialInsertionEligible = runtime.AircraftPassSequence == 1 &&
                    runtime.AircraftPhase == InitialPass && flow.FlowState == 0 &&
                    !vitals.IsEliminated && deployment.State == 0;
                bool soloRedeploymentEligible = runtime.AircraftPhase == RedeploymentPass &&
                    flow.FlowState == 2 && vitals.IsEliminated && deployment.State == 0;
                if (initialInsertionEligible || soloRedeploymentEligible)
                {
                    deployment.State = 1;
                    deployment.DeploymentSequence = runtime.AircraftPassSequence;
                    movement.VerticalVelocity = 0f;
                }

                if (deployment.State == 1)
                {
                    var owner = ownerLookup[player];
                    int networkId = math.max(0, owner.NetworkId);
                    float lateral = ((networkId % 8) - 3.5f) * 2f;
                    float longitudinal = ((networkId / 8) % 8) * 2f;
                    playerTransform.Position = runtime.AircraftPosition + new float3(lateral, -2f, longitudinal);

                    bool jumpWindowOpen = runtime.AircraftJumpWindowRemaining > 0f &&
                        (runtime.AircraftPhase == InitialPass || runtime.AircraftPhase == RedeploymentPass);
                    bool jumpAccepted = jumpWindowOpen && inputLookup[player].AircraftJump.IsSet;
                    bool passEnded = !jumpWindowOpen;
                    if (jumpAccepted || passEnded)
                    {
                        deployment.State = 2;
                        movement.VerticalVelocity = -12f;
                        if (soloRedeploymentEligible || flow.FlowState == 2)
                        {
                            flow.FlowState = 0;
                            flow.HasObservedElimination = false;
                            vitals.IsEliminated = false;
                            vitals.Health = math.max(1, vitals.MaxHealth);
                            vitals.Armor = 0;
                        }
                    }
                }

                deploymentLookup[player] = deployment;
                transformLookup[player] = playerTransform;
                movementLookup[player] = movement;
                flowLookup[player] = flow;
                vitalsLookup[player] = vitals;
                runtimeLookup[player] = runtime;
            }
        }

        private static void BeginPass(ref RECONMatchRuntime runtime,
            RECONAircraftDeploymentConfig config, float duration, bool reverse)
        {
            runtime.AircraftPassSequence++;
            runtime.AircraftDirection = reverse ? 1 - runtime.AircraftDirection : 0;
            runtime.AircraftPassDuration = duration;
            runtime.AircraftPassRemaining = duration;
            runtime.AircraftJumpWindowRemaining = duration;
            float3 start = runtime.AircraftDirection == 0 ? config.RouteStart : config.RouteEnd;
            runtime.AircraftPosition = new float3(start.x, config.Altitude, start.z);
            runtime.AircraftAltitude = config.Altitude;
        }
    }
}