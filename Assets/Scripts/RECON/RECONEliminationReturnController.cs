using Unity.Entities;
using Unity.NetCode;
using RECON.Entities;
using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Converts the server-replicated ReturnToLobby state into the normal local
    /// party-return flow. Every eliminated squad member performs their own return.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONEliminationReturnController : MonoBehaviour
    {
        [SerializeField] private RECONPostMatchReturnCoordinator returnCoordinator;
        [SerializeField, Min(0.5f)] private float retryIntervalSeconds = 2f;

        private EntityQuery localPlayerQuery;
        private World clientWorld;
        private float nextAttemptTime;
        private bool returnStarted;

        private void Awake()
        {
            if (returnCoordinator == null)
                returnCoordinator = FindFirstObjectByType<RECONPostMatchReturnCoordinator>();
        }

        private void OnEnable()
        {
            TryCreateQuery();
        }

        private void OnDisable()
        {
            if (localPlayerQuery.IsCreated)
                localPlayerQuery.Dispose();
            clientWorld = null;
        }

        private void Update()
        {
            if (returnStarted || Time.unscaledTime < nextAttemptTime)
                return;

            if (returnCoordinator == null)
                returnCoordinator = FindFirstObjectByType<RECONPostMatchReturnCoordinator>();
            if (returnCoordinator == null || !returnCoordinator.CanReturnToParty)
                return;

            if (!TryCreateQuery() || localPlayerQuery.IsEmptyIgnoreFilter)
                return;

            using var entities = localPlayerQuery.ToEntityArray(Unity.Collections.Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                var flow = clientWorld.EntityManager.GetComponentData<RECONPlayerRedeploymentState>(entities[i]);
                if (flow.FlowState != 6) // ReturnToLobby; authored by the server.
                    continue;

                returnStarted = true;
                returnCoordinator.ReturnToPartyFromReconnect();
                return;
            }
        }

        private bool TryCreateQuery()
        {
            World current = World.DefaultGameObjectInjectionWorld;
            if (current == null || !current.IsCreated)
                return false;

            if (clientWorld == current && localPlayerQuery.IsCreated)
                return true;

            if (localPlayerQuery.IsCreated)
                localPlayerQuery.Dispose();

            clientWorld = current;
            localPlayerQuery = clientWorld.EntityManager.CreateEntityQuery(
                ComponentType.ReadOnly<RECONPlayerRedeploymentState>(),
                ComponentType.ReadOnly<GhostOwnerIsLocal>());
            return true;
        }
    }
}
