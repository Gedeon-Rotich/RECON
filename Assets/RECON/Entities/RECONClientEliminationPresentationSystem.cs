using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Netcode;

namespace RECON
{
    /// <summary>
    /// Managed presentation event raised on clients after an authoritative
    /// elimination sequence arrives through Ghost replication.
    /// </summary>
    public static class RECONCombatPresentationEvents
    {
        public static event Action<bool, bool, int, int, int> Eliminated;

        internal static void RaiseEliminated(bool victimIsLocal, bool killerIsLocal,
            int killerNetworkId, int damageReceived, int sequence)
        {
            Eliminated?.Invoke(victimIsLocal, killerIsLocal,
                killerNetworkId, damageReceived, sequence);
        }
    }
}

namespace RECON.Entities
{
    /// <summary>
    /// Converts replicated Ghost elimination state into a one-shot local UI event.
    /// It never decides whether an elimination occurred; the server sets the sequence.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class RECONClientEliminationPresentationSystem : SystemBase
    {
        private readonly Dictionary<Entity, int> seenSequences = new Dictionary<Entity, int>();
        private EntityQuery playerQuery;
        private int localNetworkId;

        protected override void OnCreate()
        {
            playerQuery = GetEntityQuery(
                ComponentType.ReadOnly<RECONPlayerTag>(),
                ComponentType.ReadOnly<RECONPlayerVitals>(),
                ComponentType.ReadOnly<GhostOwner>());
        }

        protected override void OnUpdate()
        {
            localNetworkId = 0;
            using (var allEntities = EntityManager.GetAllEntities(Allocator.Temp))
            {
                for (int i = 0; i < allEntities.Length; i++)
                {
                    Entity entity = allEntities[i];
                    if (EntityManager.HasComponent<GhostOwnerIsLocal>(entity) &&
                        EntityManager.HasComponent<GhostOwner>(entity))
                    {
                        localNetworkId = EntityManager.GetComponentData<GhostOwner>(entity).NetworkId;
                        break;
                    }
                }
            }

            using (var entities = playerQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    Entity victim = entities[i];
                    var vitals = EntityManager.GetComponentData<RECONPlayerVitals>(victim);
                    if (!vitals.IsEliminated || vitals.EliminationSequence <= 0)
                        continue;

                    int previous;
                    if (seenSequences.TryGetValue(victim, out previous) &&
                        previous >= vitals.EliminationSequence)
                        continue;

                    seenSequences[victim] = vitals.EliminationSequence;

                    var victimOwner = EntityManager.GetComponentData<GhostOwner>(victim);
                    bool victimIsLocal = EntityManager.HasComponent<GhostOwnerIsLocal>(victim);
                    bool killerIsLocal = localNetworkId > 0 &&
                        vitals.LastKillerNetworkId == localNetworkId;

                    RECONCombatPresentationEvents.RaiseEliminated(
                        victimIsLocal,
                        killerIsLocal,
                        vitals.LastKillerNetworkId,
                        (int)Math.Round(vitals.DamageReceived),
                        vitals.EliminationSequence);
                }
            }

            // Remove stale entities from the cache after despawns.
            if (seenSequences.Count > entitiesCountEstimate())
            {
                var alive = new HashSet<Entity>();
                using (var entities = playerQuery.ToEntityArray(Allocator.Temp))
                {
                    for (int i = 0; i < entities.Length; i++)
                        alive.Add(entities[i]);
                }

                var stale = new List<Entity>();
                foreach (var pair in seenSequences)
                    if (!alive.Contains(pair.Key))
                        stale.Add(pair.Key);
                for (int i = 0; i < stale.Count; i++)
                    seenSequences.Remove(stale[i]);
            }
        }

        private int entitiesCountEstimate()
        {
            return playerQuery.CalculateEntityCount() + 8;
        }
    }
}
