using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Server-authoritative Recommission 1v1 queue, arena placement and duel resolution.
    /// Only two Solo players from different server-assigned squad IDs may occupy the arena.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerEliminationFlowSystem))]
    public partial struct RECONServerRecommissionDuelSystem : ISystem
    {
        private EntityQuery players;
        private const byte RecommissionQueued = 3;
        private const byte RecommissionActive = 4;
        private const byte ReturnSkyfall = 5;
        private const byte ReturnToLobby = 6;

        public void OnCreate(ref SystemState state)
        {
            players = state.GetEntityQuery(
                ComponentType.ReadWrite<RECONPlayerRedeploymentState>(),
                ComponentType.ReadWrite<RECONPlayerVitals>(),
                ComponentType.ReadOnly<RECONPlayerTag>(),
                ComponentType.ReadOnly<RECONSquadMembership>(),
                ComponentType.ReadOnly<GhostOwner>(),
                ComponentType.ReadWrite<LocalTransform>());
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (players.IsEmptyIgnoreFilter ||
                !SystemAPI.TryGetSingleton<RECONRecommissionArenaConfig>(out var arena))
                return;

            using var entities = players.ToEntityArray(Allocator.Temp);
            var flowLookup = state.GetComponentLookup<RECONPlayerRedeploymentState>(false);
            var vitalsLookup = state.GetComponentLookup<RECONPlayerVitals>(false);
            var squadLookup = state.GetComponentLookup<RECONSquadMembership>(true);
            var ownerLookup = state.GetComponentLookup<GhostOwner>(true);
            var transformLookup = state.GetComponentLookup<LocalTransform>(false);
            flowLookup.Update(ref state);
            vitalsLookup.Update(ref state);
            squadLookup.Update(ref state);
            ownerLookup.Update(ref state);
            transformLookup.Update(ref state);

            // Resolve active duels first. A knockout or ring-out returns the loser to
            // the lobby and grants the surviving opponent their one Recommission win.
            bool arenaOccupied = false;
            for (int i = 0; i < entities.Length; i++)
            {
                Entity player = entities[i];
                var flow = flowLookup[player];
                if (flow.FlowState != RecommissionActive)
                    continue;

                arenaOccupied = true;
                Entity opponent = FindOpponent(
                    entities, player, flow.RecommissionOpponentNetworkId, ownerLookup);
                if (opponent == Entity.Null)
                {
                    flow.FlowState = ReturnToLobby;
                    flow.RecommissionOpponentNetworkId = 0;
                    flowLookup[player] = flow;
                    continue;
                }

                if (ownerLookup[player].NetworkId > flow.RecommissionOpponentNetworkId)
                    continue; // Resolve each 1v1 pair exactly once per simulation tick.

                var opponentFlow = flowLookup[opponent];
                var vitals = vitalsLookup[player];
                var opponentVitals = vitalsLookup[opponent];
                bool playerOut = vitals.IsEliminated || vitals.Health <= 0 ||
                    math.distance(transformLookup[player].Position, arena.Center) > arena.ArenaRadius;
                bool opponentOut = opponentVitals.IsEliminated || opponentVitals.Health <= 0 ||
                    math.distance(transformLookup[opponent].Position, arena.Center) > arena.ArenaRadius;

                flow.RecommissionDuelTimeRemaining = math.max(
                    0f, flow.RecommissionDuelTimeRemaining - SystemAPI.Time.DeltaTime);
                flowLookup[player] = flow;
                opponentFlow.RecommissionDuelTimeRemaining = flow.RecommissionDuelTimeRemaining;
                flowLookup[opponent] = opponentFlow;

                if (flow.RecommissionDuelTimeRemaining <= 0f || (playerOut && opponentOut))
                {
                    flow.FlowState = ReturnToLobby;
                    opponentFlow.FlowState = ReturnToLobby;
                }
                else if (playerOut)
                {
                    flow.FlowState = ReturnToLobby;
                    opponentFlow.FlowState = ReturnSkyfall;
                }
                else if (opponentOut)
                {
                    flow.FlowState = ReturnSkyfall;
                    opponentFlow.FlowState = ReturnToLobby;
                }
                else
                {
                    continue;
                }

                flow.RecommissionOpponentNetworkId = 0;
                opponentFlow.RecommissionOpponentNetworkId = 0;
                flow.RecommissionDuelTimeRemaining = 0f;
                opponentFlow.RecommissionDuelTimeRemaining = 0f;
                flowLookup[player] = flow;
                flowLookup[opponent] = opponentFlow;
            }

            // Recompute after all pairs have been resolved; a previous pair must not
            // accidentally make the arena appear free while another duel is active.
            arenaOccupied = false;
            for (int i = 0; i < entities.Length; i++)
                if (flowLookup[entities[i]].FlowState == RecommissionActive)
                {
                    arenaOccupied = true;
                    break;
                }

            // The first implementation deliberately runs one duel at a time in this
            // arena. Waiting players remain queued; pair only different squad identities.
            if (arenaOccupied)
                return;

            for (int i = 0; i < entities.Length; i++)
            {
                Entity first = entities[i];
                var firstFlow = flowLookup[first];
                if (firstFlow.FlowState != RecommissionQueued ||
                    firstFlow.RecommissionOpponentNetworkId != 0)
                    continue;

                Entity second = Entity.Null;
                for (int j = i + 1; j < entities.Length; j++)
                {
                    Entity candidate = entities[j];
                    var candidateFlow = flowLookup[candidate];
                    if (candidateFlow.FlowState != RecommissionQueued ||
                        candidateFlow.RecommissionOpponentNetworkId != 0 ||
                        squadLookup[candidate].SquadId == squadLookup[first].SquadId)
                        continue;
                    second = candidate;
                    break;
                }

                if (second == Entity.Null)
                    continue;

                var secondFlow = flowLookup[second];
                int firstNetworkId = ownerLookup[first].NetworkId;
                int secondNetworkId = ownerLookup[second].NetworkId;

                firstFlow.FlowState = RecommissionActive;
                firstFlow.RecommissionOpponentNetworkId = secondNetworkId;
                firstFlow.RecommissionDuelTimeRemaining = arena.DuelTimeLimitSeconds;
                firstFlow.RecommissionResult = 0;
                firstFlow.HasObservedElimination = false;
                secondFlow.FlowState = RecommissionActive;
                secondFlow.RecommissionOpponentNetworkId = firstNetworkId;
                secondFlow.RecommissionDuelTimeRemaining = arena.DuelTimeLimitSeconds;
                secondFlow.RecommissionResult = 0;
                secondFlow.HasObservedElimination = false;

                flowLookup[first] = firstFlow;
                flowLookup[second] = secondFlow;

                var firstVitals = vitalsLookup[first];
                firstVitals.IsEliminated = false;
                firstVitals.Health = math.max(1, firstVitals.MaxHealth);
                firstVitals.Armor = 0;
                vitalsLookup[first] = firstVitals;

                var secondVitals = vitalsLookup[second];
                secondVitals.IsEliminated = false;
                secondVitals.Health = math.max(1, secondVitals.MaxHealth);
                secondVitals.Armor = 0;
                vitalsLookup[second] = secondVitals;

                var firstTransform = transformLookup[first];
                firstTransform.Position = arena.PlayerOneSpawn;
                transformLookup[first] = firstTransform;

                var secondTransform = transformLookup[second];
                secondTransform.Position = arena.PlayerTwoSpawn;
                transformLookup[second] = secondTransform;

                // Single arena instance: never start another duel until this one resolves.
                return;
            }
        }

        private static Entity FindOpponent(
            NativeArray<Entity> entities,
            Entity player,
            int opponentNetworkId,
            ComponentLookup<GhostOwner> ownerLookup)
        {
            if (opponentNetworkId <= 0)
                return Entity.Null;
            for (int i = 0; i < entities.Length; i++)
            {
                Entity candidate = entities[i];
                if (candidate == player || !ownerLookup.HasComponent(candidate))
                    continue;
                if (ownerLookup[candidate].NetworkId == opponentNetworkId)
                    return candidate;
            }
            return Entity.Null;
        }
    }
}
