using System;
using System.Collections.Generic;
using UnityEngine;

namespace RECON
{
    public enum RECONLobbyState
    {
        Disconnected,
        MainMenu,
        CreatingParty,
        InParty,
        Searching,
        MatchFound,
        Connecting,
        LoadingMatch,
        InMatch,
        ReturningToParty,
        Error
    }

    public enum RECONSquadSize
    {
        Solo = 1,
        Duo = 2,
        Squad = 4
    }

    [Serializable]
    public class RECONLobbyPlayer
    {
        [SerializeField] private string playerId;
        [SerializeField] private string displayName;
        [SerializeField] private int selectedOperatorIndex = -1;
        [SerializeField] private bool isReady;
        [SerializeField] private bool hasReturnedFromMatch;
        [SerializeField] private bool isPartyLeader;
        [SerializeField] private int squadNumber = 1;
        [SerializeField] private int squadSlot = 1;

        public string PlayerId => playerId;
        public string DisplayName => displayName;
        public int SelectedOperatorIndex => selectedOperatorIndex;
        public bool IsReady => isReady;
        public bool HasReturnedFromMatch => hasReturnedFromMatch;
        public bool IsPartyLeader => isPartyLeader;
        public int SquadNumber => squadNumber;
        public int SquadSlot => squadSlot;

        public RECONLobbyPlayer(string id, string name, bool partyLeader)
        {
            playerId = id;
            displayName = name;
            isPartyLeader = partyLeader;
            selectedOperatorIndex = -1;
            isReady = false;
        }

        internal void SetReady(bool ready) => isReady = ready;
        internal void SetReturnedFromMatch(bool returned) => hasReturnedFromMatch = returned;
        internal void SetOperatorSnapshot(int index) => selectedOperatorIndex = index;
        internal void SetOperator(int index)
        {
            selectedOperatorIndex = index;
            isReady = false;
        }
        internal void SetPartyLeader(bool leader) => isPartyLeader = leader;
        internal void SetSquadPosition(int number, int slot)
        {
            squadNumber = number;
            squadSlot = slot;
        }
    }

    /// <summary>
    /// Lobby model that can consume authenticated Unity Multiplayer Services
    /// party membership, readiness, and host-controlled queue settings from Unity
    /// Multiplayer Services. Matchmaking remains prototype-only.
    /// </summary>
    public class RECONLobbyManager : MonoBehaviour
    {
        [Header("Party Rules")]
        [SerializeField, Min(1)] private int partyCapacity = 4;
        [SerializeField] private GameMode selectedGameMode = GameMode.BattleRoyale;
        [SerializeField] private RECONSquadSize selectedSquadSize = RECONSquadSize.Squad;
        [SerializeField] private string localPlayerId = "local-player";
        [SerializeField] private string localDisplayName = "Player";
        [SerializeField] private CharacterSelectionManager characterSelectionManager;

        private readonly List<RECONLobbyPlayer> partyMembers =
            new List<RECONLobbyPlayer>();

        private RECONLobbyState lobbyState = RECONLobbyState.MainMenu;
        private string partyId;
        private string lastError = string.Empty;

        public RECONLobbyState State => lobbyState;
        public GameMode SelectedGameMode => selectedGameMode;
        public RECONSquadSize SelectedSquadSize => selectedSquadSize;
        public int CurrentSquadCapacity => (int)selectedSquadSize;
        public string PartyId => partyId;
        public string LocalPlayerId => localPlayerId;
        public string LastError => lastError;
        public int PartyCapacity => partyCapacity;
        public int PartyCount => partyMembers.Count;
        public bool AreAllPartyMembersReady
        {
            get
            {
                if (partyMembers.Count == 0)
                    return false;
                for (int i = 0; i < partyMembers.Count; i++)
                {
                    if (!partyMembers[i].IsReady)
                        return false;
                }
                return true;
            }
        }
        public bool IsPartyLeader => FindPlayer(localPlayerId)?.IsPartyLeader ?? false;
        public IReadOnlyList<RECONLobbyPlayer> PartyMembers => partyMembers;

        public event Action<RECONLobbyState> OnLobbyStateChanged;
        public event Action OnPartyChanged;
        public event Action<RECONLobbyPlayer> OnPlayerJoined;
        public event Action<string> OnPlayerLeft;
        public event Action<GameMode> OnGameModeChanged;
        public event Action OnMatchmakingRequested;
        public event Action OnMatchmakingCancelled;

        private void Awake()
        {
            partyCapacity = Mathf.Max(1, partyCapacity);
            if (string.IsNullOrWhiteSpace(localPlayerId))
                localPlayerId = Guid.NewGuid().ToString("N");
            if (string.IsNullOrWhiteSpace(localDisplayName))
                localDisplayName = "Player";
        }


        /// <summary>
        /// Replaces the local prototype roster with the current authenticated
        /// Multiplayer Services party membership snapshot. Membership and host
        /// identity come from the session service, not client-entered IDs.
        /// </summary>
        public void ApplyOnlinePartyRoster(
            IReadOnlyList<RECONOnlinePartyMember> onlineMembers,
            string sessionHostId,
            string authenticatedLocalPlayerId,
            string onlineSessionId)
        {
            partyMembers.Clear();
            localPlayerId = authenticatedLocalPlayerId ?? string.Empty;
            partyId = string.IsNullOrWhiteSpace(onlineSessionId) ? null : onlineSessionId;

            if (onlineMembers == null || onlineMembers.Count == 0)
            {
                partyId = null;
                lastError = string.Empty;
                SetState(RECONLobbyState.MainMenu);
                OnPartyChanged?.Invoke();
                return;
            }

            int count = Mathf.Min(onlineMembers.Count, Mathf.Clamp(partyCapacity, 1, 4));
            for (int i = 0; i < count; i++)
            {
                RECONOnlinePartyMember onlineMember = onlineMembers[i];
                if (onlineMember == null || string.IsNullOrWhiteSpace(onlineMember.PlayerId))
                    continue;

                bool isLeader = onlineMember.PlayerId == sessionHostId;
                RECONLobbyPlayer member = new RECONLobbyPlayer(
                    onlineMember.PlayerId,
                    string.IsNullOrWhiteSpace(onlineMember.DisplayName)
                        ? "Player" : onlineMember.DisplayName,
                    isLeader);
                member.SetReady(onlineMember.IsReady);
                member.SetReturnedFromMatch(onlineMember.HasReturnedFromMatch);
                member.SetOperatorSnapshot(onlineMember.SelectedOperatorIndex);
                partyMembers.Add(member);
            }

            RefreshSquadPositions();
            RECONLobbyPlayer localMember = FindPlayer(localPlayerId);
            if (localMember != null && localMember.SelectedOperatorIndex >= 0 &&
                characterSelectionManager != null &&
                characterSelectionManager.CanSelectOperator(localMember.SelectedOperatorIndex))
            {
                characterSelectionManager.SelectOperator(localMember.SelectedOperatorIndex);
            }
            lastError = string.Empty;
            SetState(RECONLobbyState.InParty);
            OnPartyChanged?.Invoke();
        }

        /// <summary>Applies settings read from the authenticated online session snapshot.</summary>
        public void ApplyOnlinePartySettings(int gameMode, int squadSize)
        {
            if (Enum.IsDefined(typeof(GameMode), gameMode))
                selectedGameMode = (GameMode)gameMode;
            if (squadSize == 1 || squadSize == 2 || squadSize == 4)
                selectedSquadSize = (RECONSquadSize)squadSize;
            if (selectedGameMode == GameMode.TeamDeathmatch)
                selectedSquadSize = RECONSquadSize.Squad;
            RefreshSquadPositions();
            OnGameModeChanged?.Invoke(selectedGameMode);
            OnPartyChanged?.Invoke();
        }

        public bool CreateParty()
        {
            if (lobbyState != RECONLobbyState.MainMenu &&
                lobbyState != RECONLobbyState.ReturningToParty)
                return Fail("A party can only be created from the main menu.");

            SetState(RECONLobbyState.CreatingParty);
            partyMembers.Clear();
            partyId = Guid.NewGuid().ToString("N");

            RECONLobbyPlayer leader = new RECONLobbyPlayer(
                localPlayerId, localDisplayName, true);
            partyMembers.Add(leader);
            RefreshSquadPositions();

            lastError = string.Empty;
            SetState(RECONLobbyState.InParty);
            OnPlayerJoined?.Invoke(leader);
            OnPartyChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Adds a member to the local prototype party. Online identity and
        /// invite validation must be supplied by Multiplayer Services later.
        /// </summary>
        public bool AddPartyMember(string playerId, string displayName)
        {
            if (lobbyState != RECONLobbyState.InParty)
                return Fail("Players can only join while the party is open.");
            if (string.IsNullOrWhiteSpace(playerId))
                return Fail("Player ID is required.");
            if (FindPlayer(playerId) != null)
                return Fail("That player is already in this party.");
            if (partyMembers.Count >= Mathf.Min(partyCapacity, (int)selectedSquadSize))
                return Fail("The party is full.");

            RECONLobbyPlayer member = new RECONLobbyPlayer(
                playerId,
                string.IsNullOrWhiteSpace(displayName) ? "Player" : displayName,
                false);

            partyMembers.Add(member);
            RefreshSquadPositions();
            lastError = string.Empty;
            OnPlayerJoined?.Invoke(member);
            OnPartyChanged?.Invoke();
            return true;
        }

        public bool RemovePartyMember(string playerId)
        {
            if (lobbyState != RECONLobbyState.InParty &&
                lobbyState != RECONLobbyState.Searching)
                return Fail("Players cannot leave during this lobby state.");

            RECONLobbyPlayer member = FindPlayer(playerId);
            if (member == null)
                return Fail("Player was not found in this party.");

            if (lobbyState == RECONLobbyState.Searching)
                CancelMatchmaking();

            partyMembers.Remove(member);
            RefreshSquadPositions();
            OnPlayerLeft?.Invoke(playerId);

            if (partyMembers.Count == 0)
            {
                partyId = null;
                SetState(RECONLobbyState.MainMenu);
            }
            else if (member.IsPartyLeader)
            {
                partyMembers[0].SetPartyLeader(true);
                partyMembers[0].SetReady(false);
            }

            OnPartyChanged?.Invoke();
            return true;
        }

        public bool SetReady(string playerId, bool ready)
        {
            if (lobbyState != RECONLobbyState.InParty)
                return Fail("Ready status can only change while in the party.");

            RECONLobbyPlayer player = FindPlayer(playerId);
            if (player == null)
                return Fail("Player was not found in this party.");

            player.SetReady(ready);
            lastError = string.Empty;
            OnPartyChanged?.Invoke();
            return true;
        }

        public bool SetSelectedOperator(string playerId, int operatorIndex)
        {
            if (lobbyState != RECONLobbyState.InParty)
                return Fail("Operators can only be changed while in the party.");
            if (operatorIndex < 0)
                return Fail("Operator index must be zero or greater.");

            RECONLobbyPlayer player = FindPlayer(playerId);
            if (player == null)
                return Fail("Player was not found in this party.");

            // Only the local player's selection can drive this client's preview.
            // Remote selections are replicated later through the online session.
            if (playerId == localPlayerId && characterSelectionManager != null)
            {
                if (!characterSelectionManager.CanSelectOperator(operatorIndex))
                    return Fail("That operator is locked or has no configured character prefab.");

                characterSelectionManager.SelectOperator(operatorIndex);
            }

            player.SetOperator(operatorIndex);
            lastError = string.Empty;
            OnPartyChanged?.Invoke();
            return true;
        }

        /// <summary>Sets the Battle Royale queue size. The current party must fit.</summary>
        public void SetCharacterSelectionManager(CharacterSelectionManager manager)
        {
            characterSelectionManager = manager;
        }

        public bool SetSquadSize(RECONSquadSize size)
        {
            if (!IsPartyLeader)
                return Fail("Only the party leader can change squad size.");
            if (lobbyState != RECONLobbyState.InParty)
                return Fail("Squad size can only change while in the party.");
            if (!Enum.IsDefined(typeof(RECONSquadSize), size))
                return Fail("Invalid squad size.");
            if (partyMembers.Count > (int)size)
                return Fail("The party has too many players for that queue size.");

            selectedSquadSize = size;
            RefreshSquadPositions();
            lastError = string.Empty;
            OnPartyChanged?.Invoke();
            return true;
        }

        public int GetSquadSlot(string playerId)
        {
            RECONLobbyPlayer player = FindPlayer(playerId);
            return player != null ? player.SquadSlot : -1;
        }

        private void RefreshSquadPositions()
        {
            for (int i = 0; i < partyMembers.Count; i++)
                partyMembers[i].SetSquadPosition(1, i + 1);
        }

        public bool SetGameMode(GameMode mode)
        {
            if (!IsPartyLeader)
                return Fail("Only the party leader can change the game mode.");
            if (lobbyState != RECONLobbyState.InParty)
                return Fail("Game mode can only change while in the party.");
            if (!Enum.IsDefined(typeof(GameMode), mode))
                return Fail("Invalid game mode.");

            selectedGameMode = mode;
            if (mode == GameMode.TeamDeathmatch)
                selectedSquadSize = RECONSquadSize.Squad;
            RefreshSquadPositions();
            lastError = string.Empty;
            OnGameModeChanged?.Invoke(mode);
            OnPartyChanged?.Invoke();
            return true;
        }

        public bool RequestMatchmaking()
        {
            if (lobbyState != RECONLobbyState.InParty)
                return Fail("The party is not available for matchmaking.");
            if (!IsPartyLeader)
                return Fail("Only the party leader can start matchmaking.");
            if (partyMembers.Count == 0)
                return Fail("The party is empty.");

            for (int i = 0; i < partyMembers.Count; i++)
            {
                if (!partyMembers[i].IsReady)
                    return Fail(partyMembers[i].DisplayName + " is not ready.");
            }

            lastError = string.Empty;
            SetState(RECONLobbyState.Searching);
            OnMatchmakingRequested?.Invoke();
            return true;
        }

        public bool CancelMatchmaking()
        {
            if (lobbyState != RECONLobbyState.Searching)
                return Fail("Matchmaking is not currently active.");

            SetState(RECONLobbyState.InParty);
            OnMatchmakingCancelled?.Invoke();
            return true;
        }

        /// <summary>
        /// Applies the party host's member-visible matchmaking hint to this local
        /// lobby presentation. This is coordination only, never admission authority.
        /// </summary>
        public void ApplySynchronizedMatchPhase(string phase)
        {
            if (string.Equals(phase, "searching", StringComparison.OrdinalIgnoreCase))
            {
                if (lobbyState == RECONLobbyState.InParty)
                    SetState(RECONLobbyState.Searching);
            }
            else if (string.Equals(phase, "assigned", StringComparison.OrdinalIgnoreCase))
            {
                if (lobbyState == RECONLobbyState.InParty || lobbyState == RECONLobbyState.Searching)
                    SetState(RECONLobbyState.MatchFound);
            }
            else if (string.Equals(phase, "idle", StringComparison.OrdinalIgnoreCase))
            {
                if (lobbyState == RECONLobbyState.Searching || lobbyState == RECONLobbyState.MatchFound)
                    SetState(RECONLobbyState.InParty);
            }
        }

        public bool SetMatchFound()
        {
            if (lobbyState != RECONLobbyState.Searching && lobbyState != RECONLobbyState.InParty)
                return Fail("A match assignment can only be accepted while in a party or searching.");

            SetState(RECONLobbyState.MatchFound);
            return true;
        }

        public bool SetConnecting()
        {
            if (lobbyState != RECONLobbyState.MatchFound)
                return Fail("A match must be allocated before connecting.");

            SetState(RECONLobbyState.Connecting);
            return true;
        }

        public bool SetLoadingMatch()
        {
            if (lobbyState != RECONLobbyState.Connecting)
                return Fail("The client must connect before loading the match.");

            SetState(RECONLobbyState.LoadingMatch);
            return true;
        }

        public bool SetInMatch()
        {
            if (lobbyState != RECONLobbyState.LoadingMatch)
                return Fail("The match scene must load before entering the match.");

            SetState(RECONLobbyState.InMatch);
            return true;
        }

        public bool ReturnToParty()
        {
            if (lobbyState != RECONLobbyState.InMatch &&
                lobbyState != RECONLobbyState.LoadingMatch &&
                lobbyState != RECONLobbyState.Connecting &&
                lobbyState != RECONLobbyState.MatchFound &&
                lobbyState != RECONLobbyState.ReturningToParty &&
                lobbyState != RECONLobbyState.InParty &&
                lobbyState != RECONLobbyState.Error)
                return Fail("There is no active match to return from.");

            SetState(RECONLobbyState.ReturningToParty);
            for (int i = 0; i < partyMembers.Count; i++)
                partyMembers[i].SetReady(false);

            SetState(partyMembers.Count > 0
                ? RECONLobbyState.InParty
                : RECONLobbyState.MainMenu);
            OnPartyChanged?.Invoke();
            return true;
        }

        public bool ReportError(string message)
        {
            lastError = string.IsNullOrWhiteSpace(message)
                ? "An unknown lobby error occurred."
                : message;
            SetState(RECONLobbyState.Error);
            return true;
        }

        public RECONLobbyPlayer GetPlayer(string playerId)
        {
            return FindPlayer(playerId);
        }

        private RECONLobbyPlayer FindPlayer(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
                return null;

            for (int i = 0; i < partyMembers.Count; i++)
            {
                if (partyMembers[i].PlayerId == playerId)
                    return partyMembers[i];
            }

            return null;
        }

        private bool Fail(string message)
        {
            lastError = message;
            Debug.LogWarning("[RECON Lobby] " + message, this);
            return false;
        }

        private void SetState(RECONLobbyState newState)
        {
            if (lobbyState == newState)
                return;

            lobbyState = newState;
            OnLobbyStateChanged?.Invoke(lobbyState);
        }

        private void OnDestroy()
        {
            OnLobbyStateChanged = null;
            OnPartyChanged = null;
            OnPlayerJoined = null;
            OnPlayerLeft = null;
            OnGameModeChanged = null;
            OnMatchmakingRequested = null;
            OnMatchmakingCancelled = null;
            partyMembers.Clear();
        }
    }
}
