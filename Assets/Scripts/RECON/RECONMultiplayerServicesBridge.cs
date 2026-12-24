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

        public RECONOnlinePartyMember(string playerId, string displayName)
        {
            PlayerId = playerId;
            DisplayName = displayName;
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

        private ISession currentSession;
        private bool isBusy;
        private bool servicesReady;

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

        private async void Start()
        {
            await InitializeAsync();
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
            }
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
                SubscribeToSession();
                PublishPartyRoster();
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
                SubscribeToSession();
                PublishPartyRoster();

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
                UnsubscribeFromSession();
                await currentSession.LeaveAsync();
                currentSession = null;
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
            currentSession.RemovedFromSession += OnRemovedFromSession;
        }

        private void UnsubscribeFromSession()
        {
            if (currentSession == null)
                return;

            currentSession.PlayerJoined -= OnSessionPlayerChanged;
            currentSession.PlayerHasLeft -= OnSessionPlayerChanged;
            currentSession.PlayerPropertiesChanged -= OnSessionPlayerPropertiesChanged;
            currentSession.RemovedFromSession -= OnRemovedFromSession;
        }

        private void OnSessionPlayerChanged(string playerId)
        {
            PublishPartyRoster();
        }

        private void OnSessionPlayerPropertiesChanged()
        {
            PublishPartyRoster();
        }

        private void OnRemovedFromSession()
        {
            UnsubscribeFromSession();
            currentSession = null;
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

                members.Add(new RECONOnlinePartyMember(player.Id, displayName));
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
            OnStatusChanged?.Invoke(message);
            Debug.Log("[RECON Online] " + message, this);
        }

        private void OnDestroy()
        {
            OnStatusChanged = null;
            OnJoinCodeAvailable = null;
            OnOperationCompleted = null;
            OnPartyRosterChanged = null;
            UnsubscribeFromSession();
        }
    }
}
