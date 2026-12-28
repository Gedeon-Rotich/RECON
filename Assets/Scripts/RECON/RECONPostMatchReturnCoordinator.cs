using System;
using System.Threading.Tasks;
using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Coordinates a player's post-match return without destroying the persistent
    /// Multiplayer Services party session. Each player disconnects locally and
    /// publishes a return marker; the party host clears the shared server assignment
    /// only after every current party member has returned.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONPostMatchReturnCoordinator : MonoBehaviour
    {
        [Header("Required scene references")]
        [SerializeField] private RECONECSMatchResultsHUD resultsHud;
        [SerializeField] private RECONMatchConnectionManager connectionManager;
        [SerializeField] private RECONMatchmakingClient matchmakingClient;
        [SerializeField] private RECONLobbyManager lobbyManager;
        [SerializeField] private RECONMultiplayerServicesBridge partyBridge;
        [SerializeField] private RECONLobbyHUD lobbyHud;
        [SerializeField] private RECONMatchReconnectHUD reconnectHud;

        private bool isReturning;

        public bool CanReturnToParty => !isReturning && connectionManager != null && matchmakingClient != null && lobbyManager != null && partyBridge != null && lobbyHud != null && partyBridge.HasPartySession;

        public event Action OnReturnToPartyPrepared;
        public event Action<string> OnReturnFailed;

        private void Awake()
        {
            if (resultsHud == null)
                resultsHud = FindFirstObjectByType<RECONECSMatchResultsHUD>();
            if (connectionManager == null)
                connectionManager = FindFirstObjectByType<RECONMatchConnectionManager>();
            if (matchmakingClient == null)
                matchmakingClient = FindFirstObjectByType<RECONMatchmakingClient>();
            if (lobbyManager == null)
                lobbyManager = FindFirstObjectByType<RECONLobbyManager>();
            if (partyBridge == null)
                partyBridge = FindFirstObjectByType<RECONMultiplayerServicesBridge>();
            if (lobbyHud == null)
                lobbyHud = FindFirstObjectByType<RECONLobbyHUD>();
            if (reconnectHud == null)
                reconnectHud = FindFirstObjectByType<RECONMatchReconnectHUD>();
        }

        private void OnEnable()
        {
            if (resultsHud != null)
                resultsHud.OnContinueRequested += HandleContinueRequested;
        }

        private void OnDisable()
        {
            if (resultsHud != null)
                resultsHud.OnContinueRequested -= HandleContinueRequested;
        }

        private void HandleContinueRequested()
        {
            RunReturnToPartyAsync(true);
        }

        /// <summary>
        /// Called by the reconnect overlay after the player chooses to abandon
        /// recovery. This intentionally disconnects locally and never stops the server.
        /// </summary>
        public void ReturnToPartyFromReconnect()
        {
            RunReturnToPartyAsync(false);
        }

        private async void RunReturnToPartyAsync(bool fromResults)
        {
            if (isReturning)
                return;

            if ((fromResults && resultsHud == null) || !CanReturnToParty)
            {
                ReportFailure("Post-match return is not configured. Check the HUD, networking, lobby, matchmaking, and online party references.");
                return;
            }

            isReturning = true;
            try
            {
                matchmakingClient.PrepareForPartyReturn();
                connectionManager.DisconnectFromMatch();

                if (!lobbyManager.ReturnToParty())
                    throw new InvalidOperationException(lobbyManager.LastError);

                if (!await partyBridge.MarkLocalPostMatchReturnedAsync())
                    throw new InvalidOperationException("The online party could not record your return.");

                if (resultsHud != null)
                    resultsHud.HideResults();
                if (reconnectHud != null)
                    reconnectHud.HideOverlay();
                lobbyHud.ShowAfterMatchReturn();
                OnReturnToPartyPrepared?.Invoke();
                Debug.Log("[RECON] Returned to the persistent party session. Waiting for any remaining squad members to return.", this);
            }
            catch (Exception exception)
            {
                ReportFailure(exception.Message);
            }
            finally
            {
                isReturning = false;
            }
        }

        private void ReportFailure(string message)
        {
            Debug.LogError("[RECON Post-Match Return] " + message, this);
            OnReturnFailed?.Invoke(message);
        }

        private void OnDestroy()
        {
            OnReturnToPartyPrepared = null;
            OnReturnFailed = null;
        }
    }
}