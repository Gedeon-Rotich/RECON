using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Unity.Entities;
using Unity.NetCode;
using RECON.Entities;
using Unity.Networking.Transport;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.Core;
using UnityEngine;

namespace RECON
{
    [Serializable]
    public sealed class RECONMatchServerAssignment
    {
        public string MatchId;
        public string ServerIp;
        public int ExternalUdpPort;
        public int Generation;
    }

    [Serializable]
    public sealed class RECONAdmissionCredentialResponse
    {
        public int version;
        public string matchId;
        public string playerId;
        public int generation;
        public string ip;
        public int port;
        public long expiresAtUnixSeconds;
        public string credential;
    }

    public enum RECONServerConnectionState
    {
        Idle,
        RequestingCredential,
        Connecting,
        Connected,
        Reconnecting,
        Failed
    }

    /// <summary>
    /// Consumes a trusted Matchmaker server assignment, claims a short-lived
    /// admission credential from Cloud Code, and connects Netcode for Entities.
    /// Unexpected transport loss gets a bounded reconnect attempt using a fresh
    /// credential; intentional match exit never triggers reconnect.
    /// </summary>
    public sealed class RECONMatchConnectionManager : MonoBehaviour
    {
        [Header("Cloud Code")]
        [SerializeField] private string cloudCodeModuleName = "RECONAdmissionCredentialModule";
        [SerializeField] private string credentialEndpointName = "ClaimAdmissionCredential";

        [Header("Connection")]
        [SerializeField, Min(5f)] private float connectionTimeoutSeconds = 20f;
        [SerializeField] private bool automaticReconnectEnabled = true;
        [SerializeField, Min(0.5f)] private float reconnectBaseDelaySeconds = 2f;
        [SerializeField, Min(1f)] private float reconnectMaximumDelaySeconds = 6f;
        [SerializeField, Range(0, 2)] private int maximumAutomaticReconnectAttempts = 2;

        private Entity connectionEntity = Entity.Null;
        private World clientWorld;
        private Coroutine monitorRoutine;
        private Coroutine reconnectRoutine;
        private bool operationInProgress;
        private bool intentionalDisconnect;
        private bool hasConnectedThisMatch;
        private int automaticReconnectAttempts;
        private RECONMatchServerAssignment lastAssignment;

        public RECONServerConnectionState State { get; private set; } = RECONServerConnectionState.Idle;
        public string LastError { get; private set; } = string.Empty;
        public int AutomaticReconnectAttempts => automaticReconnectAttempts;
        public bool HasReconnectableMatch => hasConnectedThisMatch && lastAssignment != null;
        public int MaximumAutomaticReconnectAttempts => Mathf.Clamp(maximumAutomaticReconnectAttempts, 0, 2);
        public bool AutomaticReconnectEnabled => automaticReconnectEnabled;
        public event Action<RECONServerConnectionState, string> OnStateChanged;
        public event Action OnConnected;
        public event Action<int> OnReconnectAttemptStarted;
        public event Action OnReconnectExhausted;

        /// <summary>
        /// Call only after the authenticated Matchmaker ticket reports an allocated server.
        /// The endpoint must be the public address/port returned by the hosting allocator.
        /// </summary>
        public async Task<bool> ConnectToAssignmentAsync(RECONMatchServerAssignment assignment)
        {
            if (operationInProgress || State == RECONServerConnectionState.Connected)
                return FailStart("A match connection is already active.");

            if (assignment == null || string.IsNullOrWhiteSpace(assignment.MatchId) ||
                assignment.MatchId.Length > 50 || string.IsNullOrWhiteSpace(assignment.ServerIp) ||
                assignment.ExternalUdpPort < 1 || assignment.ExternalUdpPort > 65535 ||
                assignment.Generation < 1)
                return FailStart("The Matchmaker assignment is missing a valid match ID, public server IP, UDP port, or generation.");

            if (!RECONPlacementHintProvider.TryParsePublicIPv4(assignment.ServerIp, out string normalizedAddress) ||
                !IPAddress.TryParse(normalizedAddress, out IPAddress parsedAddress) ||
                parsedAddress.AddressFamily != AddressFamily.InterNetwork)
                return FailStart("The allocated server address must be a valid public IPv4 address.");

            // Preserve only the trusted assignment received from the verified Matchmaker flow.
            // A reconnect obtains a new one-use credential; it never reuses the old token.
            if (!hasConnectedThisMatch)
                lastAssignment = new RECONMatchServerAssignment
                {
                    MatchId = assignment.MatchId,
                    ServerIp = normalizedAddress,
                    ExternalUdpPort = assignment.ExternalUdpPort,
                    Generation = assignment.Generation
                };
            else if (lastAssignment == null ||
                     !string.Equals(lastAssignment.MatchId, assignment.MatchId, StringComparison.Ordinal) ||
                     lastAssignment.Generation != assignment.Generation ||
                     lastAssignment.ExternalUdpPort != assignment.ExternalUdpPort ||
                     !string.Equals(lastAssignment.ServerIp, normalizedAddress, StringComparison.Ordinal))
                return FailStart("Reconnect assignment does not match the active match and server generation.");

            intentionalDisconnect = false;
            operationInProgress = true;
            RECONConnectionCredentials.Clear();
            SetState(RECONServerConnectionState.RequestingCredential, "Securing match admission...");

            try
            {
                await EnsureAuthenticatedAsync();
                string authenticatedPlayerId = AuthenticationService.Instance.PlayerId;
                if (string.IsNullOrWhiteSpace(authenticatedPlayerId))
                    throw new InvalidOperationException("Unity Authentication did not provide a player ID.");

                var args = new Dictionary<string, object> { { "matchId", assignment.MatchId } };

                // Cloud Code derives identity from the authenticated execution context.
                // The client never supplies a player ID, squad ID, or recovery snapshot.
                RECONAdmissionCredentialResponse credential =
                    await CloudCodeService.Instance.CallModuleEndpointAsync<RECONAdmissionCredentialResponse>(
                        cloudCodeModuleName, credentialEndpointName, args);

                if (credential == null || credential.version != 2 ||
                    !string.Equals(credential.matchId, assignment.MatchId, StringComparison.Ordinal) ||
                    !string.Equals(credential.playerId, authenticatedPlayerId, StringComparison.Ordinal) ||
                    credential.generation < 1 || credential.port < 1 || credential.port > 65535 ||
                    credential.expiresAtUnixSeconds <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() ||
                    string.IsNullOrWhiteSpace(credential.credential) ||
                    !RECONPlacementHintProvider.TryParsePublicIPv4(credential.ip, out string liveAddress) ||
                    !IPAddress.TryParse(liveAddress, out IPAddress liveParsedAddress) ||
                    liveParsedAddress.AddressFamily != AddressFamily.InterNetwork)
                    throw new InvalidOperationException("Cloud Code returned an invalid, stale or expired generation-bound admission credential.");

                // A reconnect may have crossed a recovery promotion. Refresh the cached
                // endpoint from the coordinator-authorised generation before connecting.
                lastAssignment = new RECONMatchServerAssignment
                {
                    MatchId = credential.matchId,
                    ServerIp = liveAddress,
                    ExternalUdpPort = credential.port,
                    Generation = credential.generation
                };

                World world = World.DefaultGameObjectInjectionWorld;
                if (world == null || !world.IsCreated)
                    throw new InvalidOperationException("The Netcode client world is not available.");

                using (var driverQuery = world.EntityManager.CreateEntityQuery(
                           ComponentType.ReadWrite<NetworkStreamDriver>()))
                {
                    if (driverQuery.IsEmptyIgnoreFilter)
                        throw new InvalidOperationException("The Netcode NetworkStreamDriver is not ready.");

                    if (!NetworkEndpoint.TryParse(liveParsedAddress.ToString(),
                            (ushort)credential.port, out NetworkEndpoint endpoint,
                            NetworkFamily.Ipv4) || !endpoint.IsValid)
                        throw new InvalidOperationException("The current server-generation endpoint could not be parsed.");

                    RECONConnectionCredentials.SetAdmissionCredential(
                        credential.playerId, credential.credential, credential.expiresAtUnixSeconds);

                    var driver = driverQuery.GetSingletonRW<NetworkStreamDriver>();
                    driver.ValueRW.RequireConnectionApproval = true;
                    connectionEntity = driver.ValueRW.Connect(world.EntityManager, endpoint);
                }

                if (connectionEntity == Entity.Null || !world.EntityManager.Exists(connectionEntity))
                    throw new InvalidOperationException("Netcode could not create a connection to the allocated server.");

                clientWorld = world;
                SetState(RECONServerConnectionState.Connecting,
                    "Connecting to match server " + liveParsedAddress + ":" + credential.port +
                    " (generation " + credential.generation + ")...");

                if (monitorRoutine != null)
                    StopCoroutine(monitorRoutine);
                monitorRoutine = StartCoroutine(MonitorConnection());
                return true;
            }
            catch (Exception exception)
            {
                RECONConnectionCredentials.Clear();
                operationInProgress = false;
                LastError = exception.Message;
                SetState(RECONServerConnectionState.Failed, "Could not join the match: " + exception.Message);
                Debug.LogWarning("[RECON Match Connection] " + exception.Message, this);
                ScheduleAutomaticReconnect();
                return false;
            }
        }

        private void Update()
        {
            if (State != RECONServerConnectionState.Connected || clientWorld == null)
                return;

            if (!clientWorld.IsCreated || connectionEntity == Entity.Null ||
                !clientWorld.EntityManager.Exists(connectionEntity) ||
                !clientWorld.EntityManager.HasComponent<NetworkId>(connectionEntity))
            {
                FailConnection("The connection to the match server was lost.");
            }
        }

        private static async Task EnsureAuthenticatedAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync();

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        private IEnumerator MonitorConnection()
        {
            float deadline = Time.realtimeSinceStartup + Mathf.Max(5f, connectionTimeoutSeconds);

            while (Time.realtimeSinceStartup < deadline)
            {
                if (clientWorld == null || !clientWorld.IsCreated ||
                    !clientWorld.EntityManager.Exists(connectionEntity))
                {
                    FailConnection("The server closed or rejected the connection.");
                    yield break;
                }

                if (clientWorld.EntityManager.HasComponent<NetworkId>(connectionEntity))
                {
                    operationInProgress = false;
                    hasConnectedThisMatch = true;
                    automaticReconnectAttempts = 0;
                    SetState(RECONServerConnectionState.Connected, "Connected to the RECON match server.");
                    OnConnected?.Invoke();
                    monitorRoutine = StartCoroutine(MonitorActiveConnection());
                    yield break;
                }

                yield return null;
            }

            DisconnectPendingConnection();
            FailConnection("Connection timed out. The server may be full, unavailable, or still starting.");
        }

        private IEnumerator MonitorActiveConnection()
        {
            var wait = new WaitForSecondsRealtime(0.5f);
            while (true)
            {
                if (clientWorld == null || !clientWorld.IsCreated ||
                    connectionEntity == Entity.Null ||
                    !clientWorld.EntityManager.Exists(connectionEntity))
                {
                    FailConnection("The match server connection was lost.");
                    yield break;
                }

                if (clientWorld.EntityManager.HasComponent<NetworkStreamRequestDisconnect>(connectionEntity))
                {
                    FailConnection("The match server connection was closed.");
                    yield break;
                }

                yield return wait;
            }
        }

        private void ScheduleAutomaticReconnect()
        {
            // Initial admission can race server startup/recovery too. Use the same
            // bounded retry budget for initial join and post-connect transport recovery.
            if (!automaticReconnectEnabled || intentionalDisconnect ||
                lastAssignment == null || reconnectRoutine != null)
                return;

            if (automaticReconnectAttempts >= Mathf.Clamp(maximumAutomaticReconnectAttempts, 0, 2))
            {
                SetState(RECONServerConnectionState.Failed,
                    "Automatic reconnect limit reached. Your match recovery window may have expired.");
                OnReconnectExhausted?.Invoke();
                return;
            }

            SetState(RECONServerConnectionState.Reconnecting,
                hasConnectedThisMatch
                    ? "Connection lost. Preparing secure match recovery..."
                    : "Server is not ready yet. Retrying secure match admission...");
            reconnectRoutine = StartCoroutine(AutomaticReconnectRoutine());
        }

        private IEnumerator AutomaticReconnectRoutine()
        {
            int nextAttempt = automaticReconnectAttempts + 1;
            float delay = Mathf.Min(
                Mathf.Max(0.5f, reconnectBaseDelaySeconds) * nextAttempt,
                Mathf.Max(1f, reconnectMaximumDelaySeconds));
            yield return new WaitForSecondsRealtime(delay);

            if (intentionalDisconnect || lastAssignment == null)
            {
                reconnectRoutine = null;
                yield break;
            }

            automaticReconnectAttempts++;
            reconnectRoutine = null;
            OnReconnectAttemptStarted?.Invoke(automaticReconnectAttempts);

            // This also handles the first join: every attempt obtains a fresh, one-use
            // credential from Cloud Code, which re-resolves the active server generation.
            Task<bool> connectTask = ConnectToAssignmentAsync(lastAssignment);
            while (!connectTask.IsCompleted)
                yield return null;

            if (connectTask.IsFaulted || connectTask.IsCanceled || !connectTask.Result)
                ScheduleAutomaticReconnect();
        }

        /// <summary>
        /// Intentional match exit. Clears reconnect eligibility and never retries.
        /// </summary>
        public void DisconnectFromMatch()
        {
            intentionalDisconnect = true;
            if (monitorRoutine != null)
            {
                StopCoroutine(monitorRoutine);
                monitorRoutine = null;
            }
            if (reconnectRoutine != null)
            {
                StopCoroutine(reconnectRoutine);
                reconnectRoutine = null;
            }

            DisconnectPendingConnection();
            RECONConnectionCredentials.Clear();
            operationInProgress = false;
            connectionEntity = Entity.Null;
            clientWorld = null;
            lastAssignment = null;
            hasConnectedThisMatch = false;
            automaticReconnectAttempts = 0;
            SetState(RECONServerConnectionState.Idle, "Disconnected from match server.");
        }

        private void DisconnectPendingConnection()
        {
            if (clientWorld == null || !clientWorld.IsCreated || connectionEntity == Entity.Null)
                return;

            var manager = clientWorld.EntityManager;
            if (manager.Exists(connectionEntity) &&
                manager.HasComponent<NetworkStreamConnection>(connectionEntity) &&
                !manager.HasComponent<NetworkStreamRequestDisconnect>(connectionEntity))
                manager.AddComponent<NetworkStreamRequestDisconnect>(connectionEntity);
        }

        private void FailConnection(string message)
        {
            if (monitorRoutine != null)
            {
                StopCoroutine(monitorRoutine);
                monitorRoutine = null;
            }
            DisconnectPendingConnection();
            RECONConnectionCredentials.Clear();
            operationInProgress = false;
            LastError = message;
            connectionEntity = Entity.Null;
            clientWorld = null;
            SetState(RECONServerConnectionState.Failed, message);
            Debug.LogWarning("[RECON Match Connection] " + message, this);
            ScheduleAutomaticReconnect();
        }

        private bool FailStart(string message)
        {
            LastError = message;
            SetState(RECONServerConnectionState.Failed, message);
            return false;
        }

        private void SetState(RECONServerConnectionState state, string message)
        {
            State = state;
            OnStateChanged?.Invoke(state, message);
        }

        private void OnDisable()
        {
            intentionalDisconnect = true;
            if (monitorRoutine != null)
            {
                StopCoroutine(monitorRoutine);
                monitorRoutine = null;
            }
            if (reconnectRoutine != null)
            {
                StopCoroutine(reconnectRoutine);
                reconnectRoutine = null;
            }
            DisconnectPendingConnection();
            RECONConnectionCredentials.Clear();
            operationInProgress = false;
        }
    }
}