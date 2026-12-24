using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Server-authoritative crate interaction. Opening takes six uninterrupted seconds.
    /// Movement, damage, firing, elimination or a rival interaction interrupts it.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerSupplyDropSystem))]
    public partial struct RECONServerSupplyDropInteractionSystem : ISystem
    {
        private const float InteractionDistance = 3.5f;
        private const float OpeningDuration = 6f;
        private const float MaximumMovementDuringOpen = 0.5f;
        private const float ContestLockDuration = 2f;
        private EntityQuery crateQuery;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
            crateQuery = state.GetEntityQuery(
                ComponentType.ReadWrite<RECONSupplyDrop>(),
                ComponentType.ReadOnly<LocalTransform>());
        }

        public void OnUpdate(ref SystemState state)
        {
            double now = SystemAPI.Time.ElapsedTime;
            using var crates = crateQuery.ToEntityArray(Allocator.Temp);

            // A second player can contest an active interaction. The server cancels
            // the current attempt and briefly locks the crate before another attempt.
            foreach (var (input, playerTransform, vitals, match, playerEntity) in
                     SystemAPI.Query<RefRO<RECONPlayerInput>, RefRO<LocalTransform>,
                         RefRO<RECONPlayerVitals>, RefRO<RECONMatchRuntime>>()
                         .WithAll<RECONPlayerTag>().WithEntityAccess())
            {
                if (!input.ValueRO.OpenSupplyDrop.IsSet || match.ValueRO.State != 2 ||
                    vitals.ValueRO.IsEliminated || vitals.ValueRO.Health <= 0)
                    continue;

                Entity nearestCrate = Entity.Null;
                float nearestDistance = InteractionDistance;
                float3 playerPosition = playerTransform.ValueRO.Position;

                for (int i = 0; i < crates.Length; i++)
                {
                    Entity candidate = crates[i];
                    if (!state.EntityManager.Exists(candidate))
                        continue;
                    var drop = state.EntityManager.GetComponentData<RECONSupplyDrop>(candidate);
                    if (!drop.IsLanded || drop.IsOpened)
                        continue;
                    float distance = math.distance(playerPosition,
                        state.EntityManager.GetComponentData<LocalTransform>(candidate).Position);
                    if (distance < nearestDistance)
                    {
                        nearestDistance = distance;
                        nearestCrate = candidate;
                    }
                }

                if (nearestCrate == Entity.Null)
                    continue;

                var selected = state.EntityManager.GetComponentData<RECONSupplyDrop>(nearestCrate);
                if (selected.IsOpening && selected.OpeningPlayer != playerEntity)
                {
                    int challengerSquad = state.EntityManager.HasComponent<RECONSquadMembership>(playerEntity)
                        ? state.EntityManager.GetComponentData<RECONSquadMembership>(playerEntity).SquadId : 0;
                    // Teammates can approach/help defend without cancelling their own opener.
                    // A zero/unknown squad never grants friendly status.
                    if (challengerSquad != 0 && challengerSquad == selected.OpeningSquadId)
                        continue;

                    selected.IsOpening = false;
                    selected.IsContested = true;
                    selected.OpenProgress = 0f;
                    selected.OpeningPlayer = Entity.Null;
                    selected.OpeningPlayerNetworkId = 0;
                    selected.OpeningSquadId = 0;
                    selected.ContestUntil = (float)now + ContestLockDuration;
                    state.EntityManager.SetComponentData(nearestCrate, selected);
                    continue;
                }

                if (!selected.IsOpening && now >= selected.ContestUntil)
                {
                    selected.IsOpening = true;
                    selected.IsContested = false;
                    selected.OpenProgress = 0f;
                    selected.OpeningPlayer = playerEntity;
                    selected.OpeningPlayerNetworkId = state.EntityManager.HasComponent<GhostOwner>(playerEntity)
                        ? state.EntityManager.GetComponentData<GhostOwner>(playerEntity).NetworkId : 0;
                    selected.OpeningSquadId = state.EntityManager.HasComponent<RECONSquadMembership>(playerEntity)
                        ? state.EntityManager.GetComponentData<RECONSquadMembership>(playerEntity).SquadId : 0;
                    selected.OpeningStartedAt = (float)now;
                    selected.OpeningStartPosition = playerPosition;
                    selected.OpeningDamageSequence = vitals.ValueRO.DamageFeedbackSequence;
                    state.EntityManager.SetComponentData(nearestCrate, selected);
                }
            }

            for (int i = 0; i < crates.Length; i++)
            {
                Entity crate = crates[i];
                if (!state.EntityManager.Exists(crate))
                    continue;
                var drop = state.EntityManager.GetComponentData<RECONSupplyDrop>(crate);
                if (drop.IsContested && now >= drop.ContestUntil)
                {
                    drop.IsContested = false;
                    state.EntityManager.SetComponentData(crate, drop);
                }
                if (!drop.IsOpening || drop.OpeningPlayer == Entity.Null)
                    continue;

                Entity opener = drop.OpeningPlayer;
                bool valid = state.EntityManager.Exists(opener) &&
                    state.EntityManager.HasComponent<RECONPlayerVitals>(opener) &&
                    state.EntityManager.HasComponent<RECONPlayerInput>(opener) &&
                    state.EntityManager.HasComponent<RECONMatchRuntime>(opener) &&
                    state.EntityManager.HasComponent<LocalTransform>(opener);

                if (valid)
                {
                    var vitals = state.EntityManager.GetComponentData<RECONPlayerVitals>(opener);
                    var input = state.EntityManager.GetComponentData<RECONPlayerInput>(opener);
                    var match = state.EntityManager.GetComponentData<RECONMatchRuntime>(opener);
                    float3 position = state.EntityManager.GetComponentData<LocalTransform>(opener).Position;
                    float moved = math.distance(position, drop.OpeningStartPosition);
                    float crateDistance = math.distance(position,
                        state.EntityManager.GetComponentData<LocalTransform>(crate).Position);
                    valid = !vitals.IsEliminated && vitals.Health > 0 && match.State == 2 &&
                        vitals.DamageFeedbackSequence == drop.OpeningDamageSequence &&
                        !input.FireHeld && math.lengthsq(input.Move) <= 0.04f &&
                        moved <= MaximumMovementDuringOpen && crateDistance <= InteractionDistance;
                }

                if (!valid)
                {
                    drop.IsOpening = false;
                    drop.OpenProgress = 0f;
                    drop.OpeningPlayer = Entity.Null;
                    drop.OpeningPlayerNetworkId = 0;
                    drop.OpeningSquadId = 0;
                    state.EntityManager.SetComponentData(crate, drop);
                    continue;
                }

                drop.OpenProgress = math.saturate((float)(now - drop.OpeningStartedAt) / OpeningDuration);
                if (drop.OpenProgress >= 1f)
                {
                    drop.IsOpening = false;
                    drop.IsOpened = true;
                    drop.OpenProgress = 1f;
                    drop.RewardSquadId = drop.OpeningSquadId;
                    drop.RewardUnlockAt = (float)now + 30f;
                    drop.OpeningPlayer = Entity.Null;
                    drop.OpeningPlayerNetworkId = 0;
                    drop.OpeningSquadId = 0;
                }
                state.EntityManager.SetComponentData(crate, drop);
            }
        }
    }
}
