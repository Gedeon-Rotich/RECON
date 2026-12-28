using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;

namespace RECON
{
    /// <summary>Drives the locally owned avatar Animator from ECS tactical stance.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterAnimationController))]
    public sealed class RECONEntityAnimationBridge : MonoBehaviour
    {
        private CharacterAnimationController animationController;
        private World cachedWorld;
        private EntityManager entityManager;
        private EntityQuery localPlayerQuery;
        private bool queryCreated;
        private Entity localPlayer;

        private void Awake()
        {
            animationController = GetComponent<CharacterAnimationController>();
        }

        private void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
                return;
            if (cachedWorld != world)
            {
                DisposeQuery();
                cachedWorld = world;
                entityManager = world.EntityManager;
                localPlayerQuery = entityManager.CreateEntityQuery(
                    ComponentType.ReadOnly<RECON.Entities.RECONPlayerTag>(),
                    ComponentType.ReadOnly<GhostOwnerIsLocal>(),
                    ComponentType.ReadOnly<RECON.Entities.RECONPlayerMovementState>());
                queryCreated = true;
                localPlayer = Entity.Null;
            }
            if (localPlayer == Entity.Null || !entityManager.Exists(localPlayer) ||
                !entityManager.HasComponent<GhostOwnerIsLocal>(localPlayer))
            {
                localPlayer = Entity.Null;
                using NativeArray<Entity> players = localPlayerQuery.ToEntityArray(Allocator.Temp);
                if (players.Length == 0)
                    return;
                localPlayer = players[0];
            }
            var stance = entityManager.GetComponentData<RECON.Entities.RECONPlayerMovementState>(localPlayer);
            animationController.UpdateTacticalStance(
                stance.IsCrouching, stance.IsInCover, stance.CoverTransitionSequence);
        }

        private void DisposeQuery()
        {
            if (queryCreated && cachedWorld != null && cachedWorld.IsCreated)
                localPlayerQuery.Dispose();
            queryCreated = false;
        }

        private void OnDisable()
        {
            DisposeQuery();
            cachedWorld = null;
            localPlayer = Entity.Null;
        }
    }
}