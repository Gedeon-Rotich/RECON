using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Atomically charges 4,000 match Cash and grants one teammate redeployment.
    /// Runs only on the dedicated server; the target network ID is merely a request
    /// selector and is fully revalidated against server-owned squad and elimination state.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerEliminationFlowSystem))]
    [UpdateBefore(typeof(RECONServerAircraftDeploymentSystem))]
    public partial struct RECONServerTeammateRedeploymentSystem : ISystem
    {
        private const int RedeploymentCost = 4000;
        private EntityQuery players;

        public void OnCreate(ref SystemState state)
        {
            players = state.GetEntityQuery(
                ComponentType.ReadOnly<RECONPlayerTag>(),
                ComponentType.ReadOnly<RECONPlayerInput>(),
                ComponentType.ReadWrite<RECONPlayerVitals>(),
                ComponentType.ReadWrite<RECONPlayerRedeploymentState>(),
                ComponentType.ReadWrite<RECONAircraftPlayerState>(),
                ComponentType.ReadWrite<RECONPlayerMovementState>(),
                ComponentType.ReadWrite<LocalTransform>(),
                ComponentType.ReadOnly<RECONSquadMembership>(),
                ComponentType.ReadOnly<GhostOwner>(),
                ComponentType.ReadOnly<RECONMatchRuntime>());
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (players.IsEmptyIgnoreFilter)
                return;

            using var entities = players.ToEntityArray(Allocator.Temp);
            var inputLookup = state.GetComponentLookup<RECONPlayerInput>(true);
            var vitalsLookup = state.GetComponentLookup<RECONPlayerVitals>(false);
            var flowLookup = state.GetComponentLookup<RECONPlayerRedeploymentState>(false);
            var aircraftLookup = state.GetComponentLookup<RECONAircraftPlayerState>(false);
            var movementLookup = state.GetComponentLookup<RECONPlayerMovementState>(false);
            var transformLookup = state.GetComponentLookup<LocalTransform>(false);
            var squadLookup = state.GetComponentLookup<RECONSquadMembership>(true);
            var ownerLookup = state.GetComponentLookup<GhostOwner>(true);
            var matchLookup = state.GetComponentLookup<RECONMatchRuntime>(true);
            inputLookup.Update(ref state);
            vitalsLookup.Update(ref state);
            flowLookup.Update(ref state);
            aircraftLookup.Update(ref state);
            movementLookup.Update(ref state);
            transformLookup.Update(ref state);
            squadLookup.Update(ref state);
            ownerLookup.Update(ref state);
            matchLookup.Update(ref state);

            for (int i = 0; i < entities.Length; i++)
            {
                Entity sponsor = entities[i];
                var request = inputLookup[sponsor];
                if (!request.SponsorRedeploy.IsSet)
                    continue;

                var sponsorVitals = vitalsLookup[sponsor];
                var sponsorFlow = flowLookup[sponsor];
                var sponsorMatch = matchLookup[sponsor];
                int sponsorNetworkId = ownerLookup[sponsor].NetworkId;
                int squadId = squadLookup[sponsor].SquadId;

                // Only a living, active teammate in a live match may sponsor.
                if (sponsorMatch.State != 2 || squadId <= 0 || sponsorNetworkId <= 0 ||
                    sponsorVitals.IsEliminated || sponsorVitals.Health <= 0 ||
                    sponsorFlow.FlowState != 0 || sponsorVitals.MatchCash < RedeploymentCost)
                    continue;

                Entity target = Entity.Null;
                for (int j = 0; j < entities.Length; j++)
                {
                    Entity candidate = entities[j];
                    if (candidate == sponsor || ownerLookup[candidate].NetworkId != request.SponsorRedeployTargetNetworkId)
                        continue;
                    if (squadLookup[candidate].SquadId != squadId)
                        continue;
                    var targetVitals = vitalsLookup[candidate];
                    var targetFlow = flowLookup[candidate];
                    var targetAircraft = aircraftLookup[candidate];
                    if (!targetVitals.IsEliminated || targetVitals.Health > 0 ||
                        targetFlow.FlowState != 1 || targetFlow.HasUsedSponsorRedeployment ||
                        targetAircraft.State != 0)
                        continue;
                    target = candidate;
                    break;
                }

                if (target == Entity.Null)
                    continue;

                // Single-threaded server simulation makes this debit + entitlement one
                // indivisible state transition. Replayed requests fail after FlowState changes.
                sponsorVitals.MatchCash -= RedeploymentCost;
                vitalsLookup[sponsor] = sponsorVitals;

                var restoredVitals = vitalsLookup[target];
                var restoredFlow = flowLookup[target];
                var restoredAircraft = aircraftLookup[target];
                var restoredMovement = movementLookup[target];
                var sponsorPosition = transformLookup[sponsor].Position;

                float planeAltitude = sponsorMatch.AircraftAltitude;
                float spawnAltitude = math.max(sponsorPosition.y + 25f,
                    planeAltitude > 0f ? planeAltitude - 15f : sponsorPosition.y + 35f);

                restoredVitals.IsEliminated = false;
                restoredVitals.Health = math.max(1, restoredVitals.MaxHealth);
                restoredVitals.Armor = 0;
                restoredFlow.FlowState = 0;
                restoredFlow.HasObservedElimination = false;
                restoredFlow.HasUsedSponsorRedeployment = true;
                restoredAircraft.State = 2;
                restoredAircraft.DeploymentSequence = sponsorMatch.AircraftPassSequence;
                restoredMovement.VerticalVelocity = -12f;

                var targetTransform = transformLookup[target];
                targetTransform.Position = new float3(sponsorPosition.x, spawnAltitude, sponsorPosition.z);

                vitalsLookup[target] = restoredVitals;
                flowLookup[target] = restoredFlow;
                aircraftLookup[target] = restoredAircraft;
                movementLookup[target] = restoredMovement;
                transformLookup[target] = targetTransform;
            }
        }
    }
}
