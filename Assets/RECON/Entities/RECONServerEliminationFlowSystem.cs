using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Replicated elimination/redeployment lifecycle. All state transitions are written
    /// by the dedicated server; clients may only display the resulting state.
    /// </summary>
    [GhostComponent(PrefabType = GhostPrefabType.All)]
    public struct RECONPlayerRedeploymentState : IComponentData
    {
        [GhostField] public byte FlowState;
        // 0 Active, 1 EliminatedAwaitingSponsor, 2 AwaitingSoloAircraft,
        // 3 RecommissionQueued, 4 RecommissionActive, 5 ReturnSkyfall, 6 ReturnToLobby.
        [GhostField] public int EliminationCount;
        [GhostField] public int RecommissionOpponentNetworkId;
        [GhostField] public float RecommissionDuelTimeRemaining;
        [GhostField] public byte RecommissionResult; // 0 none, 1 won, 2 lost
        [GhostField] public float3 LastEliminationPosition;
        [GhostField] public bool HasObservedElimination;
    }

    /// <summary>
    /// First-stage server state machine for squad wipes and Solo elimination progression.
    /// It deliberately does not teleport players or grant redeployment: aircraft, duel,
    /// payment and lobby-return adapters consume these replicated states in later stages.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerWeaponSystem))]
    public partial struct RECONServerEliminationFlowSystem : ISystem
    {
        private EntityQuery players;

        private const byte Active = 0;
        private const byte EliminatedAwaitingSponsor = 1;
        private const byte AwaitingSoloAircraft = 2;
        private const byte RecommissionQueued = 3;
        private const byte RecommissionActive = 4;
        private const byte ReturnSkyfall = 5;
        private const byte ReturnToLobby = 6;

        public void OnCreate(ref SystemState state)
        {
            players = state.GetEntityQuery(
                ComponentType.ReadWrite<RECONPlayerRedeploymentState>(),
                ComponentType.ReadOnly<RECONPlayerTag>(),
                ComponentType.ReadOnly<RECONPlayerVitals>(),
                ComponentType.ReadOnly<RECONSquadMembership>(),
                ComponentType.ReadOnly<GhostOwner>(),
                ComponentType.ReadOnly<LocalTransform>());
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (players.IsEmptyIgnoreFilter)
                return;

            using var entities = players.ToEntityArray(Allocator.Temp);
            var flowLookup = state.GetComponentLookup<RECONPlayerRedeploymentState>(false);
            var vitalsLookup = state.GetComponentLookup<RECONPlayerVitals>(true);
            var squadLookup = state.GetComponentLookup<RECONSquadMembership>(true);
            var transformLookup = state.GetComponentLookup<LocalTransform>(true);
            flowLookup.Update(ref state);
            vitalsLookup.Update(ref state);
            squadLookup.Update(ref state);
            transformLookup.Update(ref state);

            // Resolve a completed Recommission duel before processing new eliminations.
            for (int i = 0; i < entities.Length; i++)
            {
                Entity player = entities[i];
                var flow = flowLookup[player];
                if (flow.FlowState == RecommissionActive && flow.RecommissionResult == 1)
                {
                    flow.FlowState = ReturnSkyfall;
                    flow.RecommissionResult = 0;
                    flowLookup[player] = flow;
                }
                else if (flow.FlowState == RecommissionActive && flow.RecommissionResult == 2)
                {
                    flow.FlowState = ReturnToLobby;
                    flow.RecommissionResult = 0;
                    flowLookup[player] = flow;
                }
            }

            // Record each new elimination once. Squad size is derived from the server's
            // spawned player Ghosts and trusted server-assigned SquadId, never client input.
            for (int i = 0; i < entities.Length; i++)
            {
                Entity player = entities[i];
                var flow = flowLookup[player];
                var vitals = vitalsLookup[player];
                if (!vitals.IsEliminated && vitals.Health > 0)
                {
                    if (flow.FlowState == EliminatedAwaitingSponsor ||
                        flow.FlowState == AwaitingSoloAircraft ||
                        flow.FlowState == ReturnSkyfall)
                        flow.FlowState = Active;
                    flow.HasObservedElimination = false;
                    flowLookup[player] = flow;
                    continue;
                }

                if (!vitals.IsEliminated || flow.HasObservedElimination)
                    continue;

                flow.HasObservedElimination = true;
                flow.EliminationCount++;
                flow.LastEliminationPosition = transformLookup[player].Position;

                int squadId = squadLookup[player].SquadId;
                int squadSize = 0;
                for (int memberIndex = 0; memberIndex < entities.Length; memberIndex++)
                    if (squadLookup[entities[memberIndex]].SquadId == squadId)
                        squadSize++;

                if (squadSize <= 1)
                {
                    if (flow.EliminationCount == 1)
                        flow.FlowState = AwaitingSoloAircraft;
                    else if (flow.EliminationCount == 2)
                        flow.FlowState = RecommissionQueued;
                    else
                        flow.FlowState = ReturnToLobby;
                }
                else
                {
                    flow.FlowState = EliminatedAwaitingSponsor;
                }

                flowLookup[player] = flow;
            }

            // A squad is wiped only when no member with its trusted SquadId remains alive.
            // Mark every member for lobby return together; no sponsorship can revive a wipe.
            for (int i = 0; i < entities.Length; i++)
            {
                Entity player = entities[i];
                int squadId = squadLookup[player].SquadId;
                int squadSize = 0;
                for (int memberIndex = 0; memberIndex < entities.Length; memberIndex++)
                    if (squadLookup[entities[memberIndex]].SquadId == squadId)
                        squadSize++;
                if (squadSize <= 1)
                    continue;

                bool anyAlive = false;
                for (int memberIndex = 0; memberIndex < entities.Length; memberIndex++)
                {
                    Entity member = entities[memberIndex];
                    if (squadLookup[member].SquadId != squadId)
                        continue;
                    var vitals = vitalsLookup[member];
                    if (!vitals.IsEliminated && vitals.Health > 0)
                    {
                        anyAlive = true;
                        break;
                    }
                }

                if (anyAlive)
                    continue;

                for (int memberIndex = 0; memberIndex < entities.Length; memberIndex++)
                {
                    Entity member = entities[memberIndex];
                    if (squadLookup[member].SquadId != squadId)
                        continue;
                    var flow = flowLookup[member];
                    flow.FlowState = ReturnToLobby;
                    flowLookup[member] = flow;
                }
            }
        }
    }
}
