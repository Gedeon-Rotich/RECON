using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

namespace RECON.Entities
{
    /// <summary>
    /// Server-owned aircraft route and pass scheduler. It publishes the plane's
    /// position and schedule to player Ghosts; it does not yet board, jump, or move players.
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
            runtimeLookup.Update(ref state);

            var runtime = runtimeLookup[entities[0]];
            for (int i = 1; i < entities.Length; i++)
            {
                var candidate = runtimeLookup[entities[i]];
                if (candidate.MatchSequence > runtime.MatchSequence ||
                    (candidate.MatchSequence == runtime.MatchSequence && candidate.State > runtime.State))
                    runtime = candidate;
            }

            float deltaTime = SystemAPI.Time.DeltaTime;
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
                runtimeLookup[entities[i]] = runtime;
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