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

        private bool isReturning;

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

        private async void HandleContinueRequested()
        {
            if (isReturning)
                return;

            if (resultsHud == null || connectionManager == null ||
                matchmakingClient == null || lobbyManager == null ||
                partyBridge == null || lobbyHud == null || !partyBridge.HasPartySession)
            {
                ReportFailure("Post-match return is not configured. Check the HUD, networking, lobby, matchmaking, and online party references.");
                return;
            }

            isReturning = true;
            try
            {
                // Stop automatic recovery before closing the local gameplay connection.
                matchmakingClient.PrepareForPartyReturn();
                connectionManager.DisconnectFromMatch();

                // This updates only the local lobby model. It does not leave the MPS party.
                if (!lobbyManager.ReturnToParty())
                    throw new InvalidOperationException(lobbyManager.LastError);

                // The service records each player's return. The host clears the old
                // server assignment only after all current party members have returned.
                if (!await partyBridge.MarkLocalPostMatchReturnedAsync())
                    throw new InvalidOperationException("The online party could not record your return.");

                resultsHud.HideResults();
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