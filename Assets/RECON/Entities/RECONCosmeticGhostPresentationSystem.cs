using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Mirrors every client-visible player Ghost into a render-only GameObject proxy.
    /// The authoritative Ghost remains responsible for movement, collision and combat.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class RECONCosmeticGhostPresentationSystem : SystemBase
    {
        private EntityQuery playerQuery;
        private RECONCosmeticGhostPresentationRegistry registry;

        protected override void OnCreate()
        {
            playerQuery = GetEntityQuery(
                ComponentType.ReadOnly<GhostOwner>(),
                ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<RECONPlayerCosmeticState>());
        }

        protected override void OnUpdate()
        {
            if (registry == null)
                registry = Object.FindFirstObjectByType<RECONCosmeticGhostPresentationRegistry>();
            if (registry == null) return;

            using var entities = playerQuery.ToEntityArray(Allocator.Temp);
            var livePlayers = new HashSet<Entity>();
            foreach (var entity in entities)
            {
                var transform = EntityManager.GetComponentData<LocalTransform>(entity);
                var cosmetics = EntityManager.GetComponentData<RECONPlayerCosmeticState>(entity);
                livePlayers.Add(entity);
                registry.Synchronize(entity, cosmetics.OperatorSkinId,
                    transform.Position, transform.Rotation, transform.Scale);
            }
            registry.RemoveMissing(livePlayers);
        }

        protected override void OnDestroy()
        {
            if (registry != null) registry.ClearAll();
        }
    }
}
