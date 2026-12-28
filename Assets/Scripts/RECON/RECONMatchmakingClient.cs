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

    [Serializable]
    public sealed class RECONPartyAssignmentVerificationResponse
    {
        public bool verified;
        public string status;
        public string message;
        public string ticketId;
        public RECONMatchmakerTicketAssignment ticketStatus;
        public int serverGeneration;
        public string serverIp;
        public int serverPort;
    }

    [Serializable]
    public sealed class RECONMatchRecoveryAssignmentResponse
    {
        public string matchId;
        public string environmentId;
        public string status;
        public int generation;
        public string ip;
        public int port;
        public long updatedAtUnixSeconds;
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

        [Header("Crash Recovery")]
        [SerializeField] private string recoveryModuleName = "RECONAdmissionCredentialModule";
        [SerializeField] private string recoveryEndpointName = "GetMatchRecoveryAssignment";
        [SerializeField, Min(1f)] private float recoveryPollIntervalSeconds = 3f;
        [SerializeField, Min(30f)] private float recoveryTimeoutSeconds = 60f;
        [SerializeField, Min(5f)] private float recoveryConnectTimeoutSeconds = 20f;

        private const string ActiveMatchHintKeyPrefix = "RECON.ActiveMatch.v1.";

        private string activeMatchHintPlayerId = string.Empty;
        private CancellationTokenSource searchCancellation;
        private CancellationTokenSource recoveryCancellation;
        private bool isStartingOrPolling;
        private string activeTicketId = string.Empty;
        private string handledAssignmentKey = string.Empty;
        private bool assignmentConnectionInProgress;
        private bool recoveryInProgress;
        private bool recoveringSavedActiveMatch;
        private RECONMatchServerAssignment currentAssignment;
        private int currentServerGeneration;

        public RECONMatchmakingClientState State { get; private set; } = RECONMatchmakingClientState.Idle;
        public string StatusMessage { get; private set; } = string.Empty;
        public bool IsRecoveringSavedActiveMatch => recoveringSavedActiveMatch;
        public bool HasSavedActiveMatchHint
        {
            get
            {
                if (!AuthenticationService.Instance.IsSignedIn || string.IsNullOrWhiteSpace(AuthenticationService.Instance.PlayerId)) return false;
                return !string.IsNullOrWhiteSpace(PlayerPrefs.GetString(GetActiveMatchHintKey(AuthenticationService.Instance.PlayerId), string.Empty));
            }
        }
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

        private void Start()
        {
            // PlayerPrefs stores only a non-secret match ID hint. Cloud Code re-verifies
            // the signed-in player against the original Matchmaker roster before lookup.
            _ = TryRecoverSavedActiveMatchAsync();
        }

        private void OnEnable()
        {
            if (partyBridge != null)
            {
                partyBridge.OnMatchAssignmentReceived += HandlePartyAssignment;
                partyBridge.OnPartyMatchPhaseChanged += HandlePartyMatchPhaseChanged;
            }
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
            {
                partyBridge.OnMatchAssignmentReceived -= HandlePartyAssignment;
                partyBridge.OnPartyMatchPhaseChanged -= HandlePartyMatchPhaseChanged;
            }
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
            recoveryCancellation?.Cancel();
            recoveryCancellation?.Dispose();
            recoveryCancellation = null;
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
            if (connectionManager.State == RECONServerConnectionState.Connected ||
                connectionManager.State == RECONServerConnectionState.Connecting ||
                connectionManager.State == RECONServerConnectionState.RequestingCredential)
                return Fail("Disconnect from the current match before starting another search.");

            isStartingOrPolling = true;
            searchCancellation?.Cancel();
            searchCancellation?.Dispose();
            searchCancellation = new CancellationTokenSource();
            CancellationToken token = searchCancellation.Token;

            try
            {
                await EnsureServicesReadyAsync();
                if (!await partyBridge.ClearMatchAssignmentAsync())
                    throw new InvalidOperationException("The previous party server assignment could not be cleared. Matchmaking was not started.");
                if (!await partyBridge.PublishMatchPhaseAsync("searching"))
                    throw new InvalidOperationException("The party matchmaking state could not be synchronized.");
                handledAssignmentKey = string.Empty;
                currentAssignment = null;
                currentServerGeneration = 0;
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
                            if (!IsSafeMatchId(assignment.matchId) ||
                                !RECONPlacementHintProvider.TryParsePublicIPv4(assignment.ip, out _) ||
                                assignment.port < 1 || assignment.port > 65535)
                                throw new InvalidOperationException("Matchmaker reported Found without a valid public IPv4 server endpoint.");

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
                await partyBridge.ClearMatchAssignmentAsync();
                return Fail("Matchmaking timed out. Please try again.");
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception exception)
            {
                if (partyBridge != null && partyBridge.IsCurrentPlayerSessionHost)
                    await partyBridge.PublishMatchPhaseAsync("reconciling");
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

        /// <summary>
        /// Attempts to recover a match after the app process was restarted. The local
        /// hint contains only the match ID; Cloud Code derives player identity from the
        /// authenticated context and verifies membership in Matchmaker's original roster.
        /// </summary>
        public async Task<bool> TryRecoverSavedActiveMatchAsync()
        {
            if (recoveryInProgress || connectionManager == null ||
                connectionManager.State == RECONServerConnectionState.Connected)
                return false;

            try
            {
                await EnsureServicesReadyAsync();
                string playerId = AuthenticationService.Instance.PlayerId;
                if (string.IsNullOrWhiteSpace(playerId))
                    return false;

                activeMatchHintPlayerId = playerId;
                string matchId = PlayerPrefs.GetString(GetActiveMatchHintKey(playerId), string.Empty);
                if (string.IsNullOrWhiteSpace(matchId))
                    return false;
                if (!IsSafeMatchId(matchId))
                {
                    // Malformed local data is not sent to Cloud Code.
                    PlayerPrefs.DeleteKey(GetActiveMatchHintKey(playerId));
                    PlayerPrefs.Save();
                    return false;
                }

                recoveringSavedActiveMatch = true;
                currentAssignment = new RECONMatchServerAssignment { MatchId = matchId };
                currentServerGeneration = 0;
                SetState(RECONMatchmakingClientState.Connecting,
                    "Checking whether your previous match can still be recovered...");
                await RecoverMatchServerAsync();
                return connectionManager.State == RECONServerConnectionState.Connected;
            }
            catch (Exception exception)
            {
                // Keep the hint after transient authentication/network failures so the
                // player can retry. It is not itself accepted as proof of membership.
                SetState(RECONMatchmakingClientState.Failed,
                    "Saved match recovery could not start: " + exception.Message);
                Debug.LogWarning("[RECON Recovery] Saved match lookup failed: " + exception.Message, this);
                return false;
            }
        }

        private void SaveActiveMatchHint(string matchId)
        {
            if (!IsSafeMatchId(matchId) || !AuthenticationService.Instance.IsSignedIn)
                return;

            activeMatchHintPlayerId = AuthenticationService.Instance.PlayerId;
            if (string.IsNullOrWhiteSpace(activeMatchHintPlayerId))
                return;

            PlayerPrefs.SetString(GetActiveMatchHintKey(activeMatchHintPlayerId), matchId);
            PlayerPrefs.Save();
        }

        private void ClearSavedActiveMatchHint()
        {
            string playerId = activeMatchHintPlayerId;
            if (string.IsNullOrWhiteSpace(playerId) && AuthenticationService.Instance != null &&
                AuthenticationService.Instance.IsSignedIn)
                playerId = AuthenticationService.Instance.PlayerId;
            if (string.IsNullOrWhiteSpace(playerId))
                return;

            PlayerPrefs.DeleteKey(GetActiveMatchHintKey(playerId));
            PlayerPrefs.Save();
            activeMatchHintPlayerId = string.Empty;
        }

        private static string GetActiveMatchHintKey(string playerId)
        {
            return ActiveMatchHintKeyPrefix + playerId;
        }

        private async Task EnsureServicesReadyAsync()
        {
            // The party bridge also initializes UGS on startup. Give its Start()
            // method a chance to begin, then reuse its completed sign-in instead of
            // racing a second anonymous sign-in from this component.
            if (partyBridge != null && !partyBridge.IsServicesReady)
            {
                await Task.Yield();
                float waitDeadline = Time.realtimeSinceStartup + 15f;
                while (partyBridge.IsBusy && !partyBridge.IsServicesReady &&
                       Time.realtimeSinceStartup < waitDeadline)
                    await Task.Delay(100);

                if (partyBridge.IsServicesReady)
                    return;
            }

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

        private void HandlePartyMatchPhaseChanged(string phase)
        {
            if (lobbyManager != null)
                lobbyManager.ApplySynchronizedMatchPhase(phase);

            if (string.Equals(phase, "searching", StringComparison.OrdinalIgnoreCase))
                SetState(RECONMatchmakingClientState.Searching, "Your party is searching for a match...");
            else if (string.Equals(phase, "assigned", StringComparison.OrdinalIgnoreCase))
                SetState(RECONMatchmakingClientState.ServerAssigned, "Your party has a server assignment. Verifying it...");
            else if (string.Equals(phase, "reconciling", StringComparison.OrdinalIgnoreCase))
                SetState(RECONMatchmakingClientState.Searching, "Matchmaking status is being reconciled. Do not start another search.");
            else if (string.Equals(phase, "idle", StringComparison.OrdinalIgnoreCase) &&
                     (State == RECONMatchmakingClientState.Searching || State == RECONMatchmakingClientState.ServerAssigned))
                SetState(RECONMatchmakingClientState.Idle, "Your party is available for matchmaking.");
        }

        private void HandlePartyAssignment(RECONMatchServerAssignment assignment)
        {
            if (assignment == null || connectionManager == null || assignmentConnectionInProgress || recoveryInProgress)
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
                if (lobbyManager.State == RECONLobbyState.Searching ||
                    lobbyManager.State == RECONLobbyState.InParty)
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
                var verifyArgs = new Dictionary<string, object>
                {
                    { "action", "verifyAssignment" },
                    { "partySessionId", partyBridge.CurrentSessionId },
                    { "matchId", assignment.MatchId }
                };
                RECONPartyAssignmentVerificationResponse verification = null;
                string verificationError = string.Empty;
                float verificationDeadline = Time.realtimeSinceStartup + 60f;

                // Matchmaker may report Found before the dedicated server has
                // completed startup and posted its first healthy heartbeat.
                // Retry pending/recovering states instead of publishing a dead endpoint.
                while (Time.realtimeSinceStartup < verificationDeadline)
                {
                    try
                    {
                        verification = await CloudCodeService.Instance.CallEndpointAsync<RECONPartyAssignmentVerificationResponse>(
                            cloudCodeScriptName, verifyArgs);

                        if (verification != null && verification.verified)
                            break;

                        if (verification != null &&
                            string.Equals(verification.status, "closed", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("The assigned match has already closed.");

                        verificationError = verification == null
                            ? "Cloud Code returned no assignment verification."
                            : verification.message;
                    }
                    catch (Exception verificationException)
                    {
                        verificationError = verificationException.Message;
                        if (verificationError.IndexOf("closed", StringComparison.OrdinalIgnoreCase) >= 0)
                            throw;
                    }

                    SetState(RECONMatchmakingClientState.Connecting,
                        "Match found. Waiting for the dedicated server to become healthy...");
                    await Task.Delay(TimeSpan.FromSeconds(3));
                }

                var verifiedStatus = verification == null ? null : verification.ticketStatus;
                if (verification == null || !verification.verified || verifiedStatus == null ||
                    !string.Equals(verifiedStatus.status, "Found", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(verifiedStatus.matchId, assignment.MatchId, StringComparison.Ordinal) ||
                    verification.serverGeneration < 1 ||
                    !RECONPlacementHintProvider.TryParsePublicIPv4(verification.serverIp, out string verifiedIp) ||
                    verification.serverPort < 1 || verification.serverPort > 65535)
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(verificationError)
                        ? "The party assignment did not match a live dedicated server."
                        : verificationError);

                var trustedAssignment = new RECONMatchServerAssignment
                {
                    MatchId = verifiedStatus.matchId,
                    ServerIp = verifiedIp,
                    ExternalUdpPort = verification.serverPort,
                    Generation = verification.serverGeneration
                };
                SaveActiveMatchHint(trustedAssignment.MatchId);
                currentAssignment = trustedAssignment;
                currentServerGeneration = Math.Max(0, trustedAssignment.Generation);

                int attempts = Mathf.Max(0, connectionRetries) + 1;
                for (int attempt = 0; attempt < attempts; attempt++)
                {
                    bool connected = await connectionManager.ConnectToAssignmentAsync(trustedAssignment);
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
            catch (Exception exception)
            {
                currentAssignment = null;
                handledAssignmentKey = string.Empty;
                SetState(RECONMatchmakingClientState.Failed,
                    "The party assignment could not be verified or connected: " + exception.Message);
                Debug.LogWarning("[RECON Matchmaking] " + exception.Message, this);
            }
            finally
            {
                assignmentConnectionInProgress = false;
                if (connectionManager != null &&
                    connectionManager.State == RECONServerConnectionState.Failed &&
                    currentAssignment != null)
                    _ = RecoverMatchServerAsync();
            }
        }

        /// <summary>
        /// Stops reconnect/recovery activity after the player chooses to leave a
        /// completed match. This does not cancel a Matchmaker ticket or leave the party.
        /// </summary>
        public void PrepareForPartyReturn()
        {
            searchCancellation?.Cancel();
            recoveryCancellation?.Cancel();
            recoveryCancellation?.Dispose();
            recoveryCancellation = null;
            recoveryInProgress = false;
            assignmentConnectionInProgress = false;
            isStartingOrPolling = false;
            activeTicketId = string.Empty;
            ClearSavedActiveMatchHint();
            recoveringSavedActiveMatch = false;
            currentAssignment = null;
            currentServerGeneration = 0;
            handledAssignmentKey = string.Empty;
            SetState(RECONMatchmakingClientState.Idle, "Returning to the party lobby.");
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
            {
                SetState(RECONMatchmakingClientState.Failed, message);
                if (!assignmentConnectionInProgress && currentAssignment != null)
                    _ = RecoverMatchServerAsync();
            }
        }

        private async Task RecoverMatchServerAsync()
        {
            if (recoveryInProgress || currentAssignment == null || connectionManager == null)
                return;

            recoveryInProgress = true;
            recoveryCancellation?.Cancel();
            recoveryCancellation?.Dispose();
            recoveryCancellation = new CancellationTokenSource();
            CancellationToken token = recoveryCancellation.Token;
            float deadline = Time.realtimeSinceStartup + Mathf.Max(30f, recoveryTimeoutSeconds);
            int attemptedGeneration = -1;
            int attemptsForGeneration = 0;

            try
            {
                await EnsureServicesReadyAsync();
                SetState(RECONMatchmakingClientState.Connecting,
                    "Match server connection lost. Looking for the recovered match server...");

                while (!token.IsCancellationRequested && Time.realtimeSinceStartup < deadline)
                {
                    var args = new Dictionary<string, object>
                    {
                        { "matchId", currentAssignment.MatchId }
                    };
                    RECONMatchRecoveryAssignmentResponse recovery;
                    try
                    {
                        recovery = await CloudCodeService.Instance.CallModuleEndpointAsync<RECONMatchRecoveryAssignmentResponse>(
                            recoveryModuleName, recoveryEndpointName, args);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception pollException)
                    {
                        Debug.LogWarning("[RECON Recovery] Assignment poll failed: " + pollException.Message, this);
                        await Task.Delay(TimeSpan.FromSeconds(Mathf.Max(1f, recoveryPollIntervalSeconds)), token);
                        continue;
                    }

                    if (recovery == null ||
                        !string.Equals(recovery.matchId, currentAssignment.MatchId, StringComparison.Ordinal))
                        throw new InvalidOperationException("Recovery service returned a different match identity.");

                    if (string.Equals(recovery.status, "closed", StringComparison.OrdinalIgnoreCase))
                    {
                        ClearSavedActiveMatchHint();
                        currentAssignment = null;
                        currentServerGeneration = 0;
                        recoveringSavedActiveMatch = false;
                        SetState(RECONMatchmakingClientState.Failed,
                            "This match has ended and can no longer be recovered.");
                        return;
                    }

                    bool endpointAvailable =
                        string.Equals(recovery.status, "ready", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(recovery.status, "active", StringComparison.OrdinalIgnoreCase);
                    bool generationAvailable = endpointAvailable &&
                        (currentServerGeneration == 0 || recovery.generation >= currentServerGeneration);
                    if (generationAvailable && recovery.generation != attemptedGeneration)
                    {
                        attemptedGeneration = recovery.generation;
                        attemptsForGeneration = 0;
                    }
                    bool canAttemptGeneration = generationAvailable && attemptsForGeneration < 2;

                    if (canAttemptGeneration)
                    {
                        if (!RECONPlacementHintProvider.TryParsePublicIPv4(recovery.ip, out _) ||
                            recovery.port < 1 || recovery.port > 65535)
                            throw new InvalidOperationException("Recovery service returned an invalid public IPv4 server endpoint.");

                        var candidate = new RECONMatchServerAssignment
                        {
                            MatchId = recovery.matchId,
                            ServerIp = recovery.ip,
                            ExternalUdpPort = recovery.port,
                            Generation = recovery.generation
                        };

                        attemptsForGeneration++;
                        bool started = await connectionManager.ConnectToAssignmentAsync(candidate);
                        if (started)
                        {
                            float connectDeadline = Time.realtimeSinceStartup +
                                Mathf.Max(5f, recoveryConnectTimeoutSeconds);
                            while (!token.IsCancellationRequested &&
                                   Time.realtimeSinceStartup < connectDeadline &&
                                   (connectionManager.State == RECONServerConnectionState.Connecting ||
                                    connectionManager.State == RECONServerConnectionState.RequestingCredential))
                                await Task.Delay(250, token);

                            if (connectionManager.State == RECONServerConnectionState.Connecting ||
                                connectionManager.State == RECONServerConnectionState.RequestingCredential)
                                connectionManager.DisconnectFromMatch();

                            if (connectionManager.State == RECONServerConnectionState.Connected)
                            {
                                currentAssignment = candidate;
                                currentServerGeneration = candidate.Generation;
                                recoveringSavedActiveMatch = false;
                                SetState(RECONMatchmakingClientState.Connected,
                                    "Reconnected to the recovered RECON match.");
                                return;
                            }
                        }
                    }

                    await Task.Delay(TimeSpan.FromSeconds(Mathf.Max(1f, recoveryPollIntervalSeconds)), token);
                }

                if (!token.IsCancellationRequested)
                    SetState(RECONMatchmakingClientState.Failed,
                        "The match server could not be recovered before the recovery window expired.");
            }
            catch (OperationCanceledException)
            {
                // Recovery was cancelled because the client left the match or component was disabled.
            }
            catch (Exception exception)
            {
                SetState(RECONMatchmakingClientState.Failed,
                    "Match recovery could not continue: " + exception.Message);
                Debug.LogWarning("[RECON Recovery] " + exception.Message, this);
            }
            finally
            {
                recoveryInProgress = false;
            }
        }


        private static bool IsSafeMatchId(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 50)
                return false;
            foreach (char c in value)
                if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_'))
                    return false;
            return true;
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
