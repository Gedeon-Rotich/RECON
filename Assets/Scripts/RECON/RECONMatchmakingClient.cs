using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.Core;
using UnityEngine;

namespace RECON
{
    [Serializable]
    public sealed class RECONPartyTicketStartResponse
    {
        public bool accepted;
        public bool alreadySearching;
        public string ticketId;
        public string queueName;
        public int partySize;
    }

    [Serializable]
    public sealed class RECONPartyTicketStatusResponse
    {
        public bool searching;
        public string ticketId;
        public RECONMatchmakerTicketAssignment ticketStatus;
    }

    [Serializable]
    public sealed class RECONMatchmakerTicketAssignment
    {
        public string assignmentType;
        public string status;
        public string message;
        public string ip;
        public int port;
        public string matchId;
    }

    public enum RECONMatchmakingClientState
    {
        Idle,
        CreatingTicket,
        Searching,
        ServerAssigned,
        Connecting,
        Connected,
        Cancelling,
        Failed
    }

    /// <summary>
    /// Client adapter for the trusted RECONPartyMatchmaking Cloud Code script.
    /// The party host creates/polls/cancels the group ticket. Once assigned, the
    /// host publishes the public endpoint to the party session; every member then
    /// claims their own admission credential and connects independently.
    /// </summary>
    public sealed class RECONMatchmakingClient : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private RECONMultiplayerServicesBridge partyBridge;
        [SerializeField] private RECONMatchConnectionManager connectionManager;
        [SerializeField] private RECONLobbyManager lobbyManager;

        [Header("Cloud Code")]
        [SerializeField] private string cloudCodeScriptName = "RECONPartyMatchmaking";

        [Header("Search")]
        [SerializeField, Min(1f)] private float pollIntervalSeconds = 1.5f;
        [SerializeField, Min(30f)] private float searchTimeoutSeconds = 240f;
        [SerializeField, Min(1)] private int maximumConsecutivePollFailures = 5;
        [SerializeField, Min(0)] private int connectionRetries = 2;
        [SerializeField, Min(0.5f)] private float retryBackoffSeconds = 2f;

        private CancellationTokenSource searchCancellation;
        private bool isStartingOrPolling;
        private string activeTicketId = string.Empty;
        private string handledAssignmentKey = string.Empty;
        private bool assignmentConnectionInProgress;

        public RECONMatchmakingClientState State { get; private set; } = RECONMatchmakingClientState.Idle;
        public string StatusMessage { get; private set; } = string.Empty;
        public event Action<RECONMatchmakingClientState, string> OnStateChanged;

        private void Awake()
        {
            if (partyBridge == null)
                partyBridge = FindObjectOfType<RECONMultiplayerServicesBridge>();
            if (connectionManager == null)
                connectionManager = FindObjectOfType<RECONMatchConnectionManager>();
            if (lobbyManager == null)
                lobbyManager = FindObjectOfType<RECONLobbyManager>();
        }

        private void OnEnable()
        {
            if (partyBridge != null)
                partyBridge.OnMatchAssignmentReceived += HandlePartyAssignment;
            if (connectionManager != null)
                connectionManager.OnStateChanged += HandleConnectionState;
            if (lobbyManager != null)
            {
                lobbyManager.OnMatchmakingRequested += HandleMatchmakingRequested;
                lobbyManager.OnMatchmakingCancelled += HandleMatchmakingCancelled;
            }
        }

        private void OnDisable()
        {
            if (partyBridge != null)
                partyBridge.OnMatchAssignmentReceived -= HandlePartyAssignment;
            if (connectionManager != null)
                connectionManager.OnStateChanged -= HandleConnectionState;
            if (lobbyManager != null)
            {
                lobbyManager.OnMatchmakingRequested -= HandleMatchmakingRequested;
                lobbyManager.OnMatchmakingCancelled -= HandleMatchmakingCancelled;
            }

            searchCancellation?.Cancel();
            searchCancellation?.Dispose();
            searchCancellation = null;
        }

        /// <summary>Called by the lobby Find Match button. Only the party host may start.</summary>
        public async Task<bool> StartSearchAsync()
        {
            if (isStartingOrPolling)
                return false;
            if (partyBridge == null || !partyBridge.HasPartySession)
                return Fail("Create or join a party before searching.");
            if (!partyBridge.IsCurrentPlayerSessionHost)
                return Fail("Only the party leader can start matchmaking.");
            if (connectionManager == null)
                return Fail("The match connection manager is missing.");

            isStartingOrPolling = true;
            searchCancellation?.Cancel();
            searchCancellation?.Dispose();
            searchCancellation = new CancellationTokenSource();
            CancellationToken token = searchCancellation.Token;

            try
            {
                await EnsureServicesReadyAsync();
                await partyBridge.ClearMatchAssignmentAsync();
                SetState(RECONMatchmakingClientState.CreatingTicket, "Finding a 100-player RECON match...");

                var args = new Dictionary<string, object>
                {
                    { "action", "start" },
                    { "partySessionId", partyBridge.CurrentSessionId }
                };
                RECONPartyTicketStartResponse start =
                    await CloudCodeService.Instance.CallEndpointAsync<RECONPartyTicketStartResponse>(
                        cloudCodeScriptName, args);

                if (start == null || !start.accepted || string.IsNullOrWhiteSpace(start.ticketId))
                    throw new InvalidOperationException("Cloud Code did not confirm a valid matchmaking ticket.");

                activeTicketId = start.ticketId;
                SetState(RECONMatchmakingClientState.Searching,
                    "Searching for a match with " + Math.Max(1, start.partySize) + " squad member(s)...");

                float deadline = Time.realtimeSinceStartup + Mathf.Max(30f, searchTimeoutSeconds);
                int consecutiveFailures = 0;

                while (!token.IsCancellationRequested && Time.realtimeSinceStartup < deadline)
                {
                    await Task.Delay(TimeSpan.FromSeconds(Mathf.Max(1f, pollIntervalSeconds)), token);
                    try
                    {
                        var statusArgs = new Dictionary<string, object>
                        {
                            { "action", "status" },
                            { "partySessionId", partyBridge.CurrentSessionId }
                        };
                        RECONPartyTicketStatusResponse status =
                            await CloudCodeService.Instance.CallEndpointAsync<RECONPartyTicketStatusResponse>(
                                cloudCodeScriptName, statusArgs);
                        consecutiveFailures = 0;

                        if (status == null || !status.searching || status.ticketStatus == null)
                            throw new InvalidOperationException("The matchmaking ticket is no longer active.");

                        RECONMatchmakerTicketAssignment assignment = status.ticketStatus;
                        string ticketState = assignment.status ?? string.Empty;

                        if (string.Equals(ticketState, "Found", StringComparison.OrdinalIgnoreCase))
                        {
                            if (string.IsNullOrWhiteSpace(assignment.matchId) ||
                                string.IsNullOrWhiteSpace(assignment.ip) ||
                                assignment.port < 1 || assignment.port > 65535)
                                throw new InvalidOperationException("Matchmaker reported Found without a valid public server endpoint.");

                            bool shared = await partyBridge.PublishMatchAssignmentAsync(
                                assignment.matchId, assignment.ip, assignment.port);
                            if (!shared)
                                throw new InvalidOperationException("The party host could not publish the allocated server endpoint.");

                            SetState(RECONMatchmakingClientState.ServerAssigned,
                                "Server ready. Connecting the squad...");
                            return true;
                        }

                        if (IsTerminalFailure(ticketState))
                            throw new InvalidOperationException("Matchmaking ended: " +
                                (string.IsNullOrWhiteSpace(assignment.message) ? ticketState : assignment.message));
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception pollError)
                    {
                        consecutiveFailures++;
                        if (consecutiveFailures >= Mathf.Max(1, maximumConsecutivePollFailures))
                            throw new InvalidOperationException("Could not retrieve matchmaking status: " + pollError.Message);
                    }
                }

                if (token.IsCancellationRequested)
                    return false;

                await CancelTicketOnCloudAsync();
                return Fail("Matchmaking timed out. Please try again.");
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception exception)
            {
                SetState(RECONMatchmakingClientState.Failed, exception.Message);
                Debug.LogWarning("[RECON Matchmaking] " + exception.Message, this);
                return false;
            }
            finally
            {
                isStartingOrPolling = false;
            }
        }

        /// <summary>Host-only cancellation; the backend verifies ownership before deleting the ticket.</summary>
        public async Task<bool> CancelSearchAsync()
        {
            if (partyBridge == null || !partyBridge.HasPartySession || !partyBridge.IsCurrentPlayerSessionHost)
                return Fail("Only the party leader can cancel this search.");

            searchCancellation?.Cancel();
            SetState(RECONMatchmakingClientState.Cancelling, "Cancelling matchmaking...");
            try
            {
                await EnsureServicesReadyAsync();
                bool cancelled = await CancelTicketOnCloudAsync();
                await partyBridge.ClearMatchAssignmentAsync();
                activeTicketId = string.Empty;
                SetState(RECONMatchmakingClientState.Idle,
                    cancelled ? "Matchmaking cancelled." : "No active matchmaking ticket.");
                return true;
            }
            catch (Exception exception)
            {
                return Fail("Could not cancel matchmaking: " + exception.Message);
            }
        }

        private async Task<bool> CancelTicketOnCloudAsync()
        {
            if (partyBridge == null || !partyBridge.HasPartySession)
                return false;

            var args = new Dictionary<string, object>
            {
                { "action", "cancel" },
                { "partySessionId", partyBridge.CurrentSessionId }
            };
            string response = await CloudCodeService.Instance.CallEndpointAsync(
                cloudCodeScriptName, args);
            activeTicketId = string.Empty;
            return !string.IsNullOrWhiteSpace(response);
        }

        private async Task EnsureServicesReadyAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        private async void HandleMatchmakingRequested()
        {
            bool started = await StartSearchAsync();
            if (!started && lobbyManager != null && lobbyManager.State == RECONLobbyState.Searching)
                lobbyManager.CancelMatchmaking();
        }

        private async void HandleMatchmakingCancelled()
        {
            await CancelSearchAsync();
        }

        private void HandlePartyAssignment(RECONMatchServerAssignment assignment)
        {
            if (assignment == null || connectionManager == null || assignmentConnectionInProgress)
                return;

            string assignmentKey = assignment.MatchId + "|" + assignment.ServerIp + "|" + assignment.ExternalUdpPort;
            if (string.Equals(assignmentKey, handledAssignmentKey, StringComparison.Ordinal))
                return;
            if (connectionManager.State == RECONServerConnectionState.Connected ||
                connectionManager.State == RECONServerConnectionState.Connecting)
                return;

            handledAssignmentKey = assignmentKey;
            assignmentConnectionInProgress = true;
            if (lobbyManager != null)
            {
                if (lobbyManager.State == RECONLobbyState.Searching)
                    lobbyManager.SetMatchFound();
                if (lobbyManager.State == RECONLobbyState.MatchFound)
                    lobbyManager.SetConnecting();
            }

            SetState(RECONMatchmakingClientState.Connecting, "Match found. Securing your squad connection...");
            _ = ConnectToAssignedServerAsync(assignment);
        }

        private async Task ConnectToAssignedServerAsync(RECONMatchServerAssignment assignment)
        {
            try
            {
                int attempts = Mathf.Max(0, connectionRetries) + 1;
                for (int attempt = 0; attempt < attempts; attempt++)
                {
                    bool connected = await connectionManager.ConnectToAssignmentAsync(assignment);
                    if (connected)
                        return;

                    if (attempt + 1 >= attempts)
                        break;

                    SetState(RECONMatchmakingClientState.Connecting,
                        "Connection attempt " + (attempt + 1) + " failed. Requesting fresh admission and retrying...");
                    await Task.Delay(TimeSpan.FromSeconds(Mathf.Max(0.5f, retryBackoffSeconds) * (attempt + 1)));
                }

                SetState(RECONMatchmakingClientState.Failed, connectionManager.LastError);
            }
            finally
            {
                assignmentConnectionInProgress = false;
            }
        }

        private void HandleConnectionState(RECONServerConnectionState state, string message)
        {
            if (state == RECONServerConnectionState.Connected)
            {
                SetState(RECONMatchmakingClientState.Connected, message);
                if (lobbyManager != null && lobbyManager.State == RECONLobbyState.Connecting)
                    lobbyManager.SetLoadingMatch();
            }
            else if (state == RECONServerConnectionState.Failed)
                SetState(RECONMatchmakingClientState.Failed, message);
        }

        private static bool IsTerminalFailure(string status)
        {
            return string.Equals(status, "Failed", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "Timeout", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "TimedOut", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "Canceled", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "Cancelled", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(status, "Abandoned", StringComparison.OrdinalIgnoreCase);
        }

        private bool Fail(string message)
        {
            SetState(RECONMatchmakingClientState.Failed, message);
            return false;
        }

        private void SetState(RECONMatchmakingClientState state, string message)
        {
            State = state;
            StatusMessage = message ?? string.Empty;
            OnStateChanged?.Invoke(state, StatusMessage);
        }
    }
}
