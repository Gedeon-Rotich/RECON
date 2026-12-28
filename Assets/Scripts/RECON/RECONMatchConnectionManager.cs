using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Unity.Collections;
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
        public long expiresAtUnixSeconds;
        public string credential;
    }

    public enum RECONServerConnectionState
    {
        Idle,
        RequestingCredential,
        Connecting,
        Connected,
        Failed
    }

    /// <summary>
    /// Consumes a trusted Matchmaker server assignment, claims a short-lived
    /// admission credential from Cloud Code, and connects Netcode for Entities
    /// to the assigned public UDP endpoint. It does not create Matchmaker tickets.
    /// </summary>
    public sealed class RECONMatchConnectionManager : MonoBehaviour
    {
        [Header("Cloud Code")]
        [SerializeField] private string cloudCodeModuleName = "RECONAdmissionCredentialModule";
        [SerializeField] private string credentialEndpointName = "ClaimAdmissionCredential";

        [Header("Connection")]
        [SerializeField, Min(5f)] private float connectionTimeoutSeconds = 20f;

        private Entity connectionEntity = Entity.Null;
        private World clientWorld;
        private Coroutine monitorRoutine;
        private bool operationInProgress;

        public RECONServerConnectionState State { get; private set; } = RECONServerConnectionState.Idle;
        public string LastError { get; private set; } = string.Empty;
        public event Action<RECONServerConnectionState, string> OnStateChanged;
        public event Action OnConnected;

        /// <summary>
        /// Call this only after the authenticated Matchmaker ticket reports an
        /// allocated server. ServerIp and ExternalUdpPort must be the public
        /// address/port returned by the hosting allocator, not its container port.
        /// </summary>
        public async Task<bool> ConnectToAssignmentAsync(RECONMatchServerAssignment assignment)
        {
            if (operationInProgress || State == RECONServerConnectionState.Connected)
                return FailStart("A match connection is already active.");

            if (assignment == null || string.IsNullOrWhiteSpace(assignment.MatchId) ||
                assignment.MatchId.Length > 50 || string.IsNullOrWhiteSpace(assignment.ServerIp) ||
                assignment.ExternalUdpPort < 1 || assignment.ExternalUdpPort > 65535)
                return FailStart("The Matchmaker assignment is missing a valid match ID, server IP, or external UDP port.");

            if (!RECONPlacementHintProvider.TryParsePublicIPv4(assignment.ServerIp, out string normalizedAddress) ||
                !IPAddress.TryParse(normalizedAddress, out IPAddress parsedAddress) ||
                parsedAddress.AddressFamily != AddressFamily.InterNetwork)
                return FailStart("The allocated server address must be a valid public IPv4 address.");

            operationInProgress = true;
            RECONConnectionCredentials.Clear();
            SetState(RECONServerConnectionState.RequestingCredential, "Securing match admission...");

            try
            {
                await EnsureAuthenticatedAsync();
                string authenticatedPlayerId = AuthenticationService.Instance.PlayerId;
                if (string.IsNullOrWhiteSpace(authenticatedPlayerId))
                    throw new InvalidOperationException("Unity Authentication did not provide a player ID.");

                var args = new Dictionary<string, object>
                {
                    { "matchId", assignment.MatchId }
                };

                // The Cloud Code module derives player identity from the authenticated
                // execution context; the client never supplies a player ID or squad ID.
                RECONAdmissionCredentialResponse credential =
                    await CloudCodeService.Instance.CallModuleEndpointAsync<RECONAdmissionCredentialResponse>(
                        cloudCodeModuleName, credentialEndpointName, args);

                if (credential == null || credential.version != 1 ||
                    !string.Equals(credential.matchId, assignment.MatchId, StringComparison.Ordinal) ||
                    !string.Equals(credential.playerId, authenticatedPlayerId, StringComparison.Ordinal) ||
                    credential.expiresAtUnixSeconds <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() ||
                    string.IsNullOrWhiteSpace(credential.credential))
                    throw new InvalidOperationException("Cloud Code returned an invalid or expired admission credential.");

                World world = World.DefaultGameObjectInjectionWorld;
                if (world == null || !world.IsCreated)
                    throw new InvalidOperationException("The Netcode client world is not available.");

                using (var driverQuery = world.EntityManager.CreateEntityQuery(
                           ComponentType.ReadWrite<NetworkStreamDriver>()))
                {
                    if (driverQuery.IsEmptyIgnoreFilter)
                        throw new InvalidOperationException("The Netcode NetworkStreamDriver is not ready.");

                    if (!NetworkEndpoint.TryParse(parsedAddress.ToString(),
                            (ushort)assignment.ExternalUdpPort, out NetworkEndpoint endpoint,
                            NetworkFamily.Ipv4) || !endpoint.IsValid)
                        throw new InvalidOperationException("The allocated server endpoint could not be parsed.");

                    // The approval RPC system consumes this credential as soon as
                    // Connect creates the NetworkStreamConnection entity.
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
                    "Connecting to match server " + parsedAddress + ":" + assignment.ExternalUdpPort + "...");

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
                return false;
            }
        }

        private void Update()
        {
            // Keep observing the live connection after the initial handshake succeeds.
            if (State != RECONServerConnectionState.Connected || clientWorld == null)
                return;

            if (!clientWorld.IsCreated || connectionEntity == Entity.Null ||
                !clientWorld.EntityManager.Exists(connectionEntity) ||
                !clientWorld.EntityManager.HasComponent<NetworkId>(connectionEntity))
            {
                LastError = "The connection to the match server was lost.";
                connectionEntity = Entity.Null;
                clientWorld = null;
                SetState(RECONServerConnectionState.Failed, LastError);
                Debug.LogWarning("[RECON Match Connection] " + LastError, this);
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

        /// <summary>
        /// Use when leaving a match. A future reconnect must claim a fresh credential;
        /// admission credentials are deliberately one-use.
        /// </summary>
        public void DisconnectFromMatch()
        {
            if (monitorRoutine != null)
            {
                StopCoroutine(monitorRoutine);
                monitorRoutine = null;
            }

            DisconnectPendingConnection();
            RECONConnectionCredentials.Clear();
            operationInProgress = false;
            connectionEntity = Entity.Null;
            clientWorld = null;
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
            RECONConnectionCredentials.Clear();
            operationInProgress = false;
            LastError = message;
            connectionEntity = Entity.Null;
            clientWorld = null;
            monitorRoutine = null;
            SetState(RECONServerConnectionState.Failed, message);
            Debug.LogWarning("[RECON Match Connection] " + message, this);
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
            if (monitorRoutine != null)
            {
                StopCoroutine(monitorRoutine);
                monitorRoutine = null;
            }
            DisconnectPendingConnection();
            RECONConnectionCredentials.Clear();
            operationInProgress = false;
        }
    }
}
