using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Multiplayer;

namespace RECON
{
    [Serializable]
    public sealed class RECONOnlinePartyMember
    {
        public string PlayerId;
        public string DisplayName;
        public bool IsReady;
        public bool HasReturnedFromMatch;
        public int SelectedOperatorIndex;

        public RECONOnlinePartyMember(string playerId, string displayName, bool isReady, bool hasReturnedFromMatch, int selectedOperatorIndex)
        {
            PlayerId = playerId;
            DisplayName = displayName;
            IsReady = isReady;
            HasReturnedFromMatch = hasReturnedFromMatch;
            SelectedOperatorIndex = selectedOperatorIndex;
        }
    }

    /// <summary>
    /// First Unity Multiplayer Services integration layer for RECON.
    /// Creates and joins party sessions without starting gameplay networking.
    /// Netcode for Entities connection and dedicated match allocation are separate steps.
    /// </summary>
    public class RECONMultiplayerServicesBridge : MonoBehaviour
    {
        public const string PartySessionType = "recon-party";

        [Header("Party Session")]
        [SerializeField, Min(1)] private int maximumPartyPlayers = 4;
        [SerializeField] private string sessionName = "RECON Party";

        [Header("Placement Privacy")]
        [SerializeField] private RECONPlacementHintProvider placementHintProvider;

        private ISession currentSession;
        private bool localPlacementConsent;
        public bool HasLocalPlacementConsent => localPlacementConsent;
        private bool isBusy;
        private bool servicesReady;
        private string lastStatusMessage = string.Empty;
        private NetworkReachability lastInternetReachability;
        private float lastAutomaticReconnectAttempt = -100f;

        public bool IsBusy => isBusy;
        public bool IsServicesReady => servicesReady;
        public bool IsSignedIn => AuthenticationService.Instance != null &&
                                  AuthenticationService.Instance.IsSignedIn;
        public string CurrentJoinCode => currentSession != null ? currentSession.Code : string.Empty;
        public string CurrentSessionId => currentSession != null ? currentSession.Id : string.Empty;

        public event Action<string> OnStatusChanged;
        public event Action<string> OnJoinCodeAvailable;
        public event Action<bool, string> OnOperationCompleted;
        public event Action<IReadOnlyList<RECONOnlinePartyMember>, string, string, string> OnPartyRosterChanged;
        public event Action<int, int> OnPartySettingsChanged;
        public event Action<RECONMatchServerAssignment> OnMatchAssignmentReceived;
        public event Action<string> OnPartyMatchPhaseChanged;
        private string lastPublishedAssignmentKey = string.Empty;
        private const string MatchPhasePropertyKey = "recon_match_phase";

        public bool HasPartySession => currentSession != null;
        public bool IsCurrentPlayerSessionHost => currentSession != null && currentSession.IsHost;

        private const string PartySessionPreferencePrefix = "RECON.PartySession.";

        private async void Start()
        {
            lastInternetReachability = Application.internetReachability;
            if (await InitializeAsync())
                await TryReconnectToSavedPartyAsync();
        }

        private void Update()
        {
            NetworkReachability currentReachability = Application.internetReachability;
            if (lastInternetReachability == NetworkReachability.NotReachable &&
                currentReachability != NetworkReachability.NotReachable)
                TryStartAutomaticCurrentSessionReconnect();

            lastInternetReachability = currentReachability;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
                TryStartAutomaticCurrentSessionReconnect();
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused)
                TryStartAutomaticCurrentSessionReconnect();
        }

        private void TryStartAutomaticCurrentSessionReconnect()
        {
            if (currentSession == null || isBusy)
                return;

            float now = Time.realtimeSinceStartup;
            if (now - lastAutomaticReconnectAttempt < 8f)
                return;

            lastAutomaticReconnectAttempt = now;
            _ = TryReconnectCurrentPartyAsync();
        }

        private string CurrentPartySessionPreferenceKey
        {
            get
            {
                if (!IsSignedIn)
                    return string.Empty;
                return PartySessionPreferencePrefix + AuthenticationService.Instance.PlayerId;
            }
        }

        public bool HasSavedPartySession
        {
            get
            {
                string key = CurrentPartySessionPreferenceKey;
                return !string.IsNullOrEmpty(key) && !string.IsNullOrWhiteSpace(PlayerPrefs.GetString(key + ".id", string.Empty));
            }
        }

        private void SavePartySessionIdentity(ISession session)
        {
            string key = CurrentPartySessionPreferenceKey;
            if (session == null || string.IsNullOrEmpty(key))
                return;
            PlayerPrefs.SetString(key + ".id", session.Id);
            PlayerPrefs.SetString(key + ".type", PartySessionType);
            PlayerPrefs.Save();
        }

        private void ClearSavedPartySessionIdentity()
        {
            string key = CurrentPartySessionPreferenceKey;
            if (string.IsNullOrEmpty(key))
                return;
            PlayerPrefs.DeleteKey(key + ".id");
            PlayerPrefs.DeleteKey(key + ".type");
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Restores this authenticated player's existing party membership after
        /// an app restart or transient network interruption. It never creates a
        /// new party and never auto-joins a session after membership was removed.
        /// </summary>
        public async Task<bool> TryReconnectToSavedPartyAsync()
        {
            if (isBusy)
                return Complete(false, "Another online party operation is already running.");
            if (currentSession != null)
                return Complete(false, "You are already connected to an online party.");
            if (!await EnsureReadyAsync())
                return false;

            string preferenceKey = CurrentPartySessionPreferenceKey;
            string savedSessionId = string.IsNullOrEmpty(preferenceKey)
                ? string.Empty : PlayerPrefs.GetString(preferenceKey + ".id", string.Empty);
            string savedSessionType = string.IsNullOrEmpty(preferenceKey)
                ? string.Empty : PlayerPrefs.GetString(preferenceKey + ".type", string.Empty);

            if (string.IsNullOrWhiteSpace(savedSessionId))
                return Complete(false, "There is no saved party session on this account.");
            if (!string.Equals(savedSessionType, PartySessionType, StringComparison.Ordinal))
                return Complete(false, "The saved party session type is invalid. Join again using a fresh invite code.");

            isBusy = true;
            SetStatus("Checking your previous party membership...");
            try
            {
                var joinedSessionIds = await MultiplayerService.Instance.GetJoinedSessionIdsAsync();
                bool isStillMember = false;
                foreach (string joinedSessionId in joinedSessionIds)
                {
                    if (string.Equals(joinedSessionId, savedSessionId, StringComparison.Ordinal))
                    {
                        isStillMember = true;
                        break;
                    }
                }

                if (!isStillMember)
                {
                    ClearSavedPartySessionIdentity();
                    lastPublishedAssignmentKey = string.Empty;
                    PublishEmptyPartyRoster();
                    OnJoinCodeAvailable?.Invoke(string.Empty);
                    return Complete(false,
                        "Your previous party membership has expired or you were removed. Ask a party member for a fresh invite code.");
                }

                currentSession = await MultiplayerService.Instance.ReconnectToSessionAsync(
                    savedSessionId,
                    new ReconnectSessionOptions { Type = savedSessionType });
                SavePartySessionIdentity(currentSession);
                SubscribeToSession();

                localPlacementConsent = false;
                if (currentSession.CurrentPlayer.Properties.TryGetValue(
                    "recon_placement_ip", out var placementProperty) &&
                    RECONPlacementHintProvider.TryParsePublicIPv4(
                        placementProperty.Value, out _))
                    localPlacementConsent = true;

                PublishPartyRoster();
                PublishPartySettings();
                PublishMatchPhase();
                PublishMatchAssignment();
                string message = "Reconnected to your previous RECON party.";
                SetStatus(message);
                OnJoinCodeAvailable?.Invoke(currentSession.Code);
                OnOperationCompleted?.Invoke(true, message);
                return true;
            }
            catch (Exception exception)
            {
                string message = "Party reconnection failed. Your saved session reference was kept so you can retry: " +
                    exception.Message;
                SetStatus(message);
                Debug.LogException(exception, this);
                OnOperationCompleted?.Invoke(false, message);
                return false;
            }
            finally
            {
                isBusy = false;
            }
        }

        public async Task<bool> InitializeAsync()
        {
            if (isBusy)
                return false;

            isBusy = true;
            SetStatus("Initializing Unity Gaming Services...");
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized)
                    await UnityServices.InitializeAsync();

                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();

                servicesReady = true;
                SetStatus("Online services ready. Signed in as " +
                          AuthenticationService.Instance.PlayerId);
                OnOperationCompleted?.Invoke(true, "Online services ready.");
                return true;
            }
            catch (Exception exception)
            {
                servicesReady = false;
                string message = "Online services initialization failed: " + exception.Message;
                SetStatus(message);
                Debug.LogException(exception, this);
                OnOperationCompleted?.Invoke(false, message);
                return false;
            }
            finally
            {
                isBusy = false;
                OnStatusChanged?.Invoke(lastStatusMessage);
            }
        }

        /// <summary>
        /// Re-establishes the existing session transport after a temporary
        /// network interruption while this app process is still running.
        /// </summary>
        public async Task<bool> TryReconnectCurrentPartyAsync()
        {
            if (currentSession == null)
                return await TryReconnectToSavedPartyAsync();
            if (isBusy)
                return Complete(false, "Another online party operation is already running.");

            isBusy = true;
            SetStatus("Restoring your online party connection...");
            try
            {
                await currentSession.ReconnectAsync();
                PublishPartyRoster();
                PublishPartySettings();
                PublishMatchPhase();
                PublishMatchAssignment();
                string message = "Your online party connection is restored.";
                SetStatus(message);
                OnJoinCodeAvailable?.Invoke(currentSession.Code);
                OnOperationCompleted?.Invoke(true, message);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                try
                {
                    var joinedSessionIds = await MultiplayerService.Instance.GetJoinedSessionIdsAsync();
                    bool isStillMember = false;
                    foreach (string joinedSessionId in joinedSessionIds)
                    {
                        if (string.Equals(joinedSessionId, currentSession.Id, StringComparison.Ordinal))
                        {
                            isStillMember = true;
                            break;
                        }
                    }

                    if (!isStillMember)
                    {
                        UnsubscribeFromSession();
                        currentSession = null;
                        localPlacementConsent = false;
                        ClearSavedPartySessionIdentity();
                        lastPublishedAssignmentKey = string.Empty;
                        PublishEmptyPartyRoster();
                        OnJoinCodeAvailable?.Invoke(string.Empty);
                        return Complete(false,
                            "Your party membership ended while disconnected. Ask a member for a fresh invite code.");
                    }
                }
                catch (Exception membershipException)
                {
                    Debug.LogWarning("[RECON Online] Could not confirm party membership after reconnect failure: " +
                        membershipException.Message, this);
                }

                return Complete(false,
                    "Party reconnection failed. Your membership reference was kept; retry when your connection is stable.");
            }
            finally
            {
                isBusy = false;
                OnStatusChanged?.Invoke(lastStatusMessage);
            }
        }

        /// <summary>Uses the live session handle when possible, otherwise the saved startup reference.</summary>
        public async Task<bool> TryReconnectPartyAsync()
        {
            if (currentSession != null)
                return await TryReconnectCurrentPartyAsync();
            return await TryReconnectToSavedPartyAsync();
        }

        /// <summary>
        /// Creates a persistent party session. No Relay/direct network is started here:
        /// the party waits for matchmaking and a dedicated match server.
        /// </summary>
        public async Task<bool> CreatePartySessionAsync()
        {
            if (!await EnsureReadyAsync())
                return false;
            if (currentSession != null)
                return Complete(false, "Leave the current party session before creating another.");
            if (HasSavedPartySession)
                return Complete(false, "A previous party membership is saved. Reconnect to it or resolve the stale membership before creating another party.");

            isBusy = true;
            SetStatus("Creating RECON party...");
            try
            {
                SessionOptions options = new SessionOptions
                {
                    MaxPlayers = Mathf.Clamp(maximumPartyPlayers, 1, 4),
                    Name = sessionName,
                    Type = PartySessionType
                }.WithPlayerName(VisibilityPropertyOptions.Member);

                currentSession = await MultiplayerService.Instance.CreateSessionAsync(options);
                SavePartySessionIdentity(currentSession);
                SubscribeToSession();
                localPlacementConsent = false;
                await ClearLocalPlacementHintPropertyAsync(false);
                await SavePartySettingsAsync(0, 4);
                PublishPartyRoster();
                PublishPartySettings();
                PublishMatchPhase();
                string message = "Party created. Share join code: " + currentSession.Code;
                SetStatus(message);
                OnJoinCodeAvailable?.Invoke(currentSession.Code);
                OnOperationCompleted?.Invoke(true, message);
                return true;
            }
            catch (Exception exception)
            {
                string message = "Could not create party: " + exception.Message;
                SetStatus(message);
                Debug.LogException(exception, this);
                OnOperationCompleted?.Invoke(false, message);
                return false;
            }
            finally
            {
                isBusy = false;
            }
        }

        /// <summary>Joins an existing RECON party using its service-generated join code.</summary>
        public async Task<bool> JoinPartyByCodeAsync(string joinCode)
        {
            if (string.IsNullOrWhiteSpace(joinCode))
                return Complete(false, "Enter a party join code.");
            if (!await EnsureReadyAsync())
                return false;
            if (currentSession != null)
                return Complete(false, "Leave the current party session before joining another.");
            if (HasSavedPartySession)
                return Complete(false, "A previous party membership is saved. Reconnect to it or resolve the stale membership before joining another party.");

            isBusy = true;
            SetStatus("Joining RECON party...");
            try
            {
                JoinSessionOptions options = new JoinSessionOptions
                {
                    Type = PartySessionType
                }.WithPlayerName(VisibilityPropertyOptions.Member);

                currentSession = await MultiplayerService.Instance.JoinSessionByCodeAsync(
                    joinCode.Trim(), options);
                SavePartySessionIdentity(currentSession);
                SubscribeToSession();
                localPlacementConsent = false;
                await ClearLocalPlacementHintPropertyAsync(false);
                PublishPartyRoster();
                PublishPartySettings();
                PublishMatchPhase();
                PublishMatchAssignment();
                string message = "Joined party session " + currentSession.Id;
                SetStatus(message);
                OnJoinCodeAvailable?.Invoke(currentSession.Code);
                OnOperationCompleted?.Invoke(true, message);
                return true;
            }
            catch (Exception exception)
            {
                string message = "Could not join party: " + exception.Message;
                SetStatus(message);
                Debug.LogException(exception, this);
                OnOperationCompleted?.Invoke(false, message);
                return false;
            }
            finally
            {
                isBusy = false;
            }
        }

        public async Task<bool> LeavePartySessionAsync()
        {
            if (currentSession == null)
                return Complete(false, "There is no active online party session.");

            isBusy = true;
            SetStatus("Leaving party session...");
            try
            {
                await ClearLocalPlacementHintPropertyAsync(false);
                localPlacementConsent = false;
                UnsubscribeFromSession();
                await currentSession.LeaveAsync();
                currentSession = null;
                ClearSavedPartySessionIdentity();
                lastPublishedAssignmentKey = string.Empty;
                PublishEmptyPartyRoster();
                SetStatus("You left the online party.");
                OnJoinCodeAvailable?.Invoke(string.Empty);
                OnOperationCompleted?.Invoke(true, "Party session left.");
                return true;
            }
            catch (Exception exception)
            {
                string message = "Could not leave party session: " + exception.Message;
                SetStatus(message);
                Debug.LogException(exception, this);
                OnOperationCompleted?.Invoke(false, message);
                return false;
            }
            finally
            {
                isBusy = false;
            }
        }


        private void SubscribeToSession()
        {
            if (currentSession == null)
                return;

            currentSession.PlayerJoined += OnSessionPlayerChanged;
            currentSession.PlayerHasLeft += OnSessionPlayerChanged;
            currentSession.PlayerPropertiesChanged += OnSessionPlayerPropertiesChanged;
            currentSession.SessionPropertiesChanged += OnSessionPropertiesChanged;
            currentSession.SessionHostChanged += OnSessionHostChanged;
            currentSession.RemovedFromSession += OnRemovedFromSession;
        }

        private void UnsubscribeFromSession()
        {
            if (currentSession == null)
                return;

            currentSession.PlayerJoined -= OnSessionPlayerChanged;
            currentSession.PlayerHasLeft -= OnSessionPlayerChanged;
            currentSession.PlayerPropertiesChanged -= OnSessionPlayerPropertiesChanged;
            currentSession.SessionPropertiesChanged -= OnSessionPropertiesChanged;
            currentSession.SessionHostChanged -= OnSessionHostChanged;
            currentSession.RemovedFromSession -= OnRemovedFromSession;
        }

        private void OnSessionPlayerChanged(string playerId)
        {
            PublishPartyRoster();
            if (currentSession != null && currentSession.IsHost)
                _ = TryClearMatchAssignmentAfterPartyReturnAsync();
        }

        private void OnSessionPlayerPropertiesChanged()
        {
            PublishPartyRoster();
            if (currentSession != null && currentSession.IsHost)
                _ = TryClearMatchAssignmentAfterPartyReturnAsync();
        }

        private void OnSessionPropertiesChanged()
        {
            PublishPartySettings();
            PublishPartyRoster();
            PublishMatchPhase();
            PublishMatchAssignment();
        }

        private void OnSessionHostChanged(string newHostId)
        {
            PublishPartyRoster();
            PublishPartySettings();
            PublishMatchPhase();
            PublishMatchAssignment();
            SetStatus("Party host changed. Current party leader: " +
                (string.IsNullOrWhiteSpace(newHostId) ? "updating..." : newHostId));
            if (currentSession != null && currentSession.IsHost)
                _ = TryClearMatchAssignmentAfterPartyReturnAsync();
        }

        /// <summary>
        /// Publishes only this authenticated player's consented placement hint.
        /// The IP property is private to the player/service, not visible to squad members.
        /// </summary>
        public async Task<bool> SetLocalPlacementConsentAsync(bool consent)
        {
            if (currentSession == null)
                return Complete(false, "Join an online party before changing placement privacy.");
            if (isBusy)
                return Complete(false, "Another online party operation is already running.");

            isBusy = true;
            try
            {
                if (!consent)
                {
                    localPlacementConsent = false;
                    await ClearLocalPlacementHintPropertyAsync(true);
                    PublishPartyRoster();
                    return Complete(true, "Placement sharing withdrawn. You must opt in again before matchmaking.");
                }

                if (placementHintProvider == null)
                    placementHintProvider = FindFirstObjectByType<RECONPlacementHintProvider>();
                if (placementHintProvider == null)
                    return Complete(false, "Placement provider is missing. Configure RECONPlacementHintProvider in the scene.");

                string placementIp = await placementHintProvider.GetPlacementIPv4Async(true);
                currentSession.CurrentPlayer.SetProperty(
                    "recon_placement_ip",
                    new PlayerProperty(visibility: VisibilityOptions.Private, value: placementIp));
                await currentSession.SaveCurrentPlayerDataAsync();
                localPlacementConsent = true;
                PublishPartyRoster();
                return Complete(true, "Placement sharing enabled for this party session. Your IP is not shown to squad members.");
            }
            catch (Exception exception)
            {
                localPlacementConsent = false;
                Debug.LogException(exception, this);
                return Complete(false, "Could not update placement privacy: " + exception.Message);
            }
            finally
            {
                isBusy = false;
            }
        }

        private async Task ClearLocalPlacementHintPropertyAsync(bool resetReady)
        {
            if (currentSession == null)
                return;

            currentSession.CurrentPlayer.SetProperty(
                "recon_placement_ip",
                new PlayerProperty(visibility: VisibilityOptions.Private, value: string.Empty));
            currentSession.CurrentPlayer.SetProperty(
                "recon_returned",
                new PlayerProperty(visibility: VisibilityOptions.Member, value: "false"));
            if (resetReady)
            {
                currentSession.CurrentPlayer.SetProperty(
                    "recon_ready",
                    new PlayerProperty(visibility: VisibilityOptions.Member, value: "false"));
            }
            await currentSession.SaveCurrentPlayerDataAsync();
        }

        /// <summary>
        /// Marks this authenticated party member as safely back from the match.
        /// The host clears the shared server assignment only after every current
        /// party member has published the same return marker.
        /// </summary>
        public async Task<bool> MarkLocalPostMatchReturnedAsync()
        {
            if (currentSession == null)
                return Complete(false, "The online party session is no longer available.");
            if (isBusy)
                return Complete(false, "Another online party operation is already running.");

            isBusy = true;
            try
            {
                currentSession.CurrentPlayer.SetProperty(
                    "recon_returned",
                    new PlayerProperty(visibility: VisibilityOptions.Member, value: "true"));
                currentSession.CurrentPlayer.SetProperty(
                    "recon_ready",
                    new PlayerProperty(visibility: VisibilityOptions.Member, value: "false"));
                await currentSession.SaveCurrentPlayerDataAsync();
                PublishPartyRoster();

                if (currentSession.IsHost)
                    await TryClearMatchAssignmentAfterPartyReturnAsync();

                return Complete(true, "Return recorded. The shared match assignment clears after the whole party returns.");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                return Complete(false, "Could not record the party return: " + exception.Message);
            }
            finally
            {
                isBusy = false;
            }
        }

        private bool checkingPartyReturn;
        private async Task TryClearMatchAssignmentAfterPartyReturnAsync()
        {
            if (checkingPartyReturn || currentSession == null || !currentSession.IsHost)
                return;

            checkingPartyReturn = true;
            try
            {
                foreach (var player in currentSession.Players)
                {
                    if (!player.Properties.TryGetValue("recon_returned", out var returnedProperty) ||
                        !string.Equals(returnedProperty.Value, "true", StringComparison.OrdinalIgnoreCase))
                        return;
                }

                IHostSession host = currentSession.AsHost();
                host.SetProperty("recon_match_id", new SessionProperty(string.Empty, VisibilityOptions.Member));
                host.SetProperty("recon_server_ip", new SessionProperty(string.Empty, VisibilityOptions.Member));
                host.SetProperty("recon_server_port", new SessionProperty("0", VisibilityOptions.Member));
                host.SetProperty(MatchPhasePropertyKey, new SessionProperty("idle", VisibilityOptions.Member));
                await host.SavePropertiesAsync();
                lastPublishedAssignmentKey = string.Empty;
                PublishMatchPhase();
                PublishMatchAssignment();
                SetStatus("Every party member has returned. The old match assignment was cleared.");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                SetStatus("All players returned, but the old match assignment could not be cleared: " + exception.Message);
            }
            finally
            {
                checkingPartyReturn = false;
            }
        }

        /// <summary>Publishes this player's ready state to all party members.</summary>
        public async Task<bool> SetLocalReadyAsync(bool ready)
        {
            if (currentSession == null)
                return Complete(false, "Join an online party before changing ready status.");

            try
            {
                currentSession.CurrentPlayer.SetProperty(
                    "recon_ready",
                    new PlayerProperty(visibility: VisibilityOptions.Member, value: ready ? "true" : "false"));
                if (ready)
                    currentSession.CurrentPlayer.SetProperty(
                        "recon_returned",
                        new PlayerProperty(visibility: VisibilityOptions.Member, value: "false"));
                await currentSession.SaveCurrentPlayerDataAsync();
                PublishPartyRoster();
                return Complete(true, ready ? "You are ready." : "You are not ready.");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                return Complete(false, "Could not update ready status: " + exception.Message);
            }
        }

        /// <summary>Publishes this player's operator selection to the party roster.</summary>
        public async Task<bool> SetLocalOperatorAsync(int operatorIndex)
        {
            if (currentSession == null)
                return Complete(false, "Join an online party before selecting an operator.");
            if (operatorIndex < 0)
                return Complete(false, "Invalid operator selection.");

            try
            {
                currentSession.CurrentPlayer.SetProperty(
                    "recon_operator",
                    new PlayerProperty(visibility: VisibilityOptions.Member, value: operatorIndex.ToString()));
                // Changing operator resets readiness so the player must confirm again.
                currentSession.CurrentPlayer.SetProperty(
                    "recon_ready",
                    new PlayerProperty(visibility: VisibilityOptions.Member, value: "false"));
                await currentSession.SaveCurrentPlayerDataAsync();
                PublishPartyRoster();
                return Complete(true, "Operator selection synchronized.");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                return Complete(false, "Could not synchronize operator: " + exception.Message);
            }
        }

        /// <summary>Removes another member using the SDK-enforced host-only session operation.</summary>
        public async Task<bool> RemovePartyMemberAsync(string playerId)
        {
            if (currentSession == null)
                return Complete(false, "There is no active online party.");
            if (!currentSession.IsHost)
                return Complete(false, "Only the current online party host can remove members.");
            if (string.IsNullOrWhiteSpace(playerId))
                return Complete(false, "Select a party member to remove.");
            if (string.Equals(playerId, AuthenticationService.Instance.PlayerId, StringComparison.Ordinal))
                return Complete(false, "You cannot remove yourself. Use Leave Party instead.");
            bool targetExists = false;
            foreach (var player in currentSession.Players)
                if (player.Id == playerId) { targetExists = true; break; }
            if (!targetExists)
                return Complete(false, "That player is no longer in this party.");
            isBusy = true;
            SetStatus("Removing party member...");
            try
            {
                await currentSession.AsHost().RemovePlayerAsync(playerId);
                PublishPartyRoster();
                return Complete(true, "Party member removed.");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                return Complete(false, "Could not remove party member: " + exception.Message);
            }
            finally { isBusy = false; }
        }

        /// <summary>Only the actual Unity session host can change shared queue settings.</summary>
        public async Task<bool> SetPartySettingsAsync(int gameMode, int squadSize)
        {
            if (currentSession == null)
                return Complete(false, "Join an online party before changing party settings.");
            if (!currentSession.IsHost)
                return Complete(false, "Only the online party host can change party settings.");
            if (gameMode < 0 || gameMode > 1)
                return Complete(false, "Invalid game mode.");
            if (squadSize != 1 && squadSize != 2 && squadSize != 4)
                return Complete(false, "Invalid squad size.");
            if (gameMode == 1)
                squadSize = 4;
            if (currentSession.Players.Count > squadSize)
                return Complete(false, "The party has too many players for that squad size.");

            return await SavePartySettingsAsync(gameMode, squadSize);
        }

        private async Task<bool> SavePartySettingsAsync(int gameMode, int squadSize)
        {
            if (currentSession == null || !currentSession.IsHost)
                return false;
            try
            {
                IHostSession hostSession = currentSession.AsHost();
                hostSession.SetProperty("recon_game_mode",
                    new SessionProperty(gameMode.ToString(), VisibilityOptions.Member));
                hostSession.SetProperty("recon_squad_size",
                    new SessionProperty(squadSize.ToString(), VisibilityOptions.Member));
                await hostSession.SavePropertiesAsync();
                PublishPartySettings();
                SetStatus("Party settings synchronized.");
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                SetStatus("Could not save party settings: " + exception.Message);
                return false;
            }
        }

        private void PublishPartySettings()
        {
            if (currentSession == null)
                return;
            int gameMode = 0;
            int squadSize = 4;
            if (currentSession.Properties.TryGetValue("recon_game_mode", out var modeProperty))
                int.TryParse(modeProperty.Value, out gameMode);
            if (currentSession.Properties.TryGetValue("recon_squad_size", out var squadProperty))
                int.TryParse(squadProperty.Value, out squadSize);
            OnPartySettingsChanged?.Invoke(gameMode, squadSize);
        }


        /// <summary>
        /// Publishes the allocated public match endpoint to all members of this party.
        /// Only the current party host can write these session properties.
        /// </summary>
        public async Task<bool> PublishMatchAssignmentAsync(string matchId, string serverIp, int externalUdpPort)
        {
            if (currentSession == null || !currentSession.IsHost)
                return false;
            if (!IsSafeMatchId(matchId) ||
                !RECONPlacementHintProvider.TryParsePublicIPv4(serverIp, out string normalizedIp) ||
                externalUdpPort < 1 || externalUdpPort > 65535)
                return false;

            try
            {
                string portText = externalUdpPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
                bool alreadyPublished =
                    currentSession.Properties.TryGetValue("recon_match_id", out var existingMatch) &&
                    currentSession.Properties.TryGetValue("recon_server_ip", out var existingIp) &&
                    currentSession.Properties.TryGetValue("recon_server_port", out var existingPort) &&
                    currentSession.Properties.TryGetValue(MatchPhasePropertyKey, out var existingPhase) &&
                    string.Equals(existingMatch.Value, matchId, StringComparison.Ordinal) &&
                    string.Equals(existingIp.Value, normalizedIp, StringComparison.Ordinal) &&
                    string.Equals(existingPort.Value, portText, StringComparison.Ordinal) &&
                    string.Equals(existingPhase.Value, "assigned", StringComparison.Ordinal);

                if (!alreadyPublished)
                {
                    IHostSession host = currentSession.AsHost();
                    host.SetProperty("recon_match_id", new SessionProperty(matchId, VisibilityOptions.Member));
                    host.SetProperty("recon_server_ip", new SessionProperty(normalizedIp, VisibilityOptions.Member));
                    host.SetProperty("recon_server_port", new SessionProperty(portText, VisibilityOptions.Member));
                    host.SetProperty(MatchPhasePropertyKey, new SessionProperty("assigned", VisibilityOptions.Member));
                    await host.SavePropertiesAsync();
                }

                PublishMatchPhase();
                PublishMatchAssignment();
                SetStatus("Match server assigned. Joining squad...");
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                SetStatus("Could not share the match server assignment: " + exception.Message);
                return false;
            }
        }

        /// <summary>Clears a previous assignment when matchmaking is cancelled or reset.</summary>
        public async Task<bool> ClearMatchAssignmentAsync()
        {
            if (currentSession == null || !currentSession.IsHost)
                return false;
            try
            {
                IHostSession host = currentSession.AsHost();
                host.SetProperty("recon_match_id", new SessionProperty(string.Empty, VisibilityOptions.Member));
                host.SetProperty("recon_server_ip", new SessionProperty(string.Empty, VisibilityOptions.Member));
                host.SetProperty("recon_server_port", new SessionProperty("0", VisibilityOptions.Member));
                host.SetProperty(MatchPhasePropertyKey, new SessionProperty("idle", VisibilityOptions.Member));
                await host.SavePropertiesAsync();
                lastPublishedAssignmentKey = string.Empty;
                PublishMatchPhase();
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                return false;
            }
        }

        /// <summary>
        /// Writes a party-visible matchmaking coordination hint. This is display-only:
        /// Cloud Code verifies tickets and the dedicated server controls gameplay state.
        /// </summary>
        public async Task<bool> PublishMatchPhaseAsync(string phase)
        {
            if (currentSession == null || !currentSession.IsHost)
                return false;
            if (phase != "idle" && phase != "searching" && phase != "assigned" &&
                phase != "reconciling")
                return false;
            try
            {
                IHostSession host = currentSession.AsHost();
                host.SetProperty(MatchPhasePropertyKey, new SessionProperty(phase, VisibilityOptions.Member));
                await host.SavePropertiesAsync();
                PublishMatchPhase();
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                SetStatus("Could not synchronize party matchmaking status: " + exception.Message);
                return false;
            }
        }

        private void PublishMatchPhase()
        {
            if (currentSession == null)
                return;
            string phase = "idle";
            if (currentSession.Properties.TryGetValue(MatchPhasePropertyKey, out var phaseProperty) &&
                !string.IsNullOrWhiteSpace(phaseProperty.Value))
                phase = phaseProperty.Value;
            OnPartyMatchPhaseChanged?.Invoke(phase);
        }

        private void PublishMatchAssignment()
        {
            if (currentSession == null)
                return;

            // Endpoint properties can outlive a failed/cancelled search or a stale
            // client cache. They are usable only while the host marks this session
            // as actively assigned; Cloud Code still verifies the Matchmaker ticket.
            if (!currentSession.Properties.TryGetValue(MatchPhasePropertyKey, out var phaseProperty) ||
                !string.Equals(phaseProperty.Value, "assigned", StringComparison.Ordinal))
            {
                lastPublishedAssignmentKey = string.Empty;
                return;
            }

            if (!currentSession.Properties.TryGetValue("recon_match_id", out var matchProperty) ||
                !currentSession.Properties.TryGetValue("recon_server_ip", out var ipProperty) ||
                !currentSession.Properties.TryGetValue("recon_server_port", out var portProperty))
                return;

            string matchId = matchProperty.Value;
            string ip = ipProperty.Value;
            if (!IsSafeMatchId(matchId) ||
                !RECONPlacementHintProvider.TryParsePublicIPv4(ip, out string normalizedIp) ||
                !int.TryParse(portProperty.Value, out int port) || port < 1 || port > 65535)
            {
                lastPublishedAssignmentKey = string.Empty;
                return;
            }

            string key = matchId + "|" + normalizedIp + "|" + port;
            if (string.Equals(key, lastPublishedAssignmentKey, StringComparison.Ordinal))
                return;

            lastPublishedAssignmentKey = key;
            OnMatchAssignmentReceived?.Invoke(new RECONMatchServerAssignment
            {
                MatchId = matchId,
                ServerIp = normalizedIp,
                ExternalUdpPort = port,
                Generation = 1
            });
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

        private void OnRemovedFromSession()
        {
            UnsubscribeFromSession();
            currentSession = null;
            localPlacementConsent = false;
            ClearSavedPartySessionIdentity();
            lastPublishedAssignmentKey = string.Empty;
            PublishEmptyPartyRoster();
            OnJoinCodeAvailable?.Invoke(string.Empty);
            SetStatus("You were removed from the online party.");
        }

        private void PublishPartyRoster()
        {
            if (currentSession == null)
            {
                PublishEmptyPartyRoster();
                return;
            }

            List<RECONOnlinePartyMember> members = new List<RECONOnlinePartyMember>();
            foreach (var player in currentSession.Players)
            {
                string displayName = player.GetPlayerName();
                if (string.IsNullOrWhiteSpace(displayName))
                    displayName = "Player " + player.Id.Substring(0, Math.Min(6, player.Id.Length));

                bool isReady = player.Properties.TryGetValue("recon_ready", out var readyProperty) &&
                               string.Equals(readyProperty.Value, "true", StringComparison.OrdinalIgnoreCase);
                bool hasReturned = player.Properties.TryGetValue("recon_returned", out var returnedProperty) &&
                                   string.Equals(returnedProperty.Value, "true", StringComparison.OrdinalIgnoreCase);
                int selectedOperatorIndex = -1;
                if (player.Properties.TryGetValue("recon_operator", out var operatorProperty))
                    int.TryParse(operatorProperty.Value, out selectedOperatorIndex);
                members.Add(new RECONOnlinePartyMember(
                    player.Id, displayName, isReady, hasReturned, selectedOperatorIndex));
            }

            string localId = AuthenticationService.Instance.PlayerId;
            OnPartyRosterChanged?.Invoke(members, currentSession.Host, localId, currentSession.Id);
        }

        private void PublishEmptyPartyRoster()
        {
            OnPartyRosterChanged?.Invoke(
                new List<RECONOnlinePartyMember>(), string.Empty,
                AuthenticationService.Instance != null && AuthenticationService.Instance.IsSignedIn
                    ? AuthenticationService.Instance.PlayerId : string.Empty,
                string.Empty);
        }

        private async Task<bool> EnsureReadyAsync()
        {
            if (servicesReady && AuthenticationService.Instance.IsSignedIn)
                return true;
            return await InitializeAsync();
        }

        private bool Complete(bool success, string message)
        {
            SetStatus(message);
            OnOperationCompleted?.Invoke(success, message);
            return success;
        }

        private void SetStatus(string message)
        {
            lastStatusMessage = message ?? string.Empty;
            OnStatusChanged?.Invoke(lastStatusMessage);
            Debug.Log("[RECON Online] " + lastStatusMessage, this);
        }

        private void OnDestroy()
        {
            OnStatusChanged = null;
            OnJoinCodeAvailable = null;
            OnOperationCompleted = null;
            OnPartyRosterChanged = null;
            OnPartySettingsChanged = null;
            OnPartyMatchPhaseChanged = null;
            localPlacementConsent = false;
            UnsubscribeFromSession();
        }
    }
}
