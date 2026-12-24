using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;

namespace RECON.Online
{
    /// <summary>
    /// Reads the current Unity Lobby and exposes its real members as a fixed
    /// four-slot online squad. This component does not own or modify the local
    /// prototype roster.
    ///
    /// Call SetLobbyId with the lobby.Id returned by CreateLobbyAsync or
    /// JoinLobbyByCodeAsync. Player display names are read from Player.Data
    /// using the key "displayName".
    /// </summary>
    public sealed class OnlineSquadRoster : MonoBehaviour
    {
        public const int SquadCapacity = 4;
        public const string DisplayNameKey = "displayName";

        [Serializable]
        public sealed class SquadSlot
        {
            public int Index;
            public bool IsOccupied;
            public string PlayerId;
            public string DisplayName;
            public bool IsHost;
        }

        [Serializable]
        public sealed class SquadChangedEvent : UnityEngine.Events.UnityEvent<SquadSlot[]> { }

        [Header("Refresh")]
        [SerializeField, Min(1f)] private float refreshIntervalSeconds = 2f;
        [SerializeField] private bool refreshImmediately = true;

        [Header("Events")]
        [SerializeField] private SquadChangedEvent onSquadChanged = new SquadChangedEvent();

        private readonly SquadSlot[] slots = new SquadSlot[SquadCapacity];
        private string lobbyId;
        private bool isRefreshing;
        private Coroutine refreshLoop;

        public IReadOnlyList<SquadSlot> Slots => slots;
        public string LobbyId => lobbyId;
        public SquadChangedEvent OnSquadChanged => onSquadChanged;

        private void Awake()
        {
            for (int i = 0; i < SquadCapacity; i++)
            {
                slots[i] = EmptySlot(i);
            }
        }

        private void OnEnable()
        {
            if (!string.IsNullOrWhiteSpace(lobbyId))
                StartRefreshLoop();
        }

        private void OnDisable()
        {
            if (refreshLoop != null)
            {
                StopCoroutine(refreshLoop);
                refreshLoop = null;
            }
        }

        /// <summary>Begin tracking a lobby returned by Unity Lobby Services.</summary>
        public void SetLobbyId(string newLobbyId)
        {
            lobbyId = string.IsNullOrWhiteSpace(newLobbyId) ? null : newLobbyId.Trim();
            PublishEmptyAndStart();
        }

        /// <summary>Stop tracking online members and clear only this online roster.</summary>
        public void ClearLobby()
        {
            lobbyId = null;
            if (refreshLoop != null)
            {
                StopCoroutine(refreshLoop);
                refreshLoop = null;
            }

            PublishEmpty();
        }

        private void PublishEmptyAndStart()
        {
            PublishEmpty();

            if (!isActiveAndEnabled || string.IsNullOrWhiteSpace(lobbyId))
                return;

            StartRefreshLoop();
        }

        private void StartRefreshLoop()
        {
            if (refreshLoop != null)
                StopCoroutine(refreshLoop);

            refreshLoop = StartCoroutine(RefreshLoop());
        }

        private IEnumerator RefreshLoop()
        {
            if (refreshImmediately)
                yield return RefreshOnce();

            var wait = new WaitForSeconds(refreshIntervalSeconds);
            while (enabled && !string.IsNullOrWhiteSpace(lobbyId))
            {
                yield return wait;
                yield return RefreshOnce();
            }

            refreshLoop = null;
        }

        private IEnumerator RefreshOnce()
        {
            if (isRefreshing || string.IsNullOrWhiteSpace(lobbyId))
                yield break;

            isRefreshing = true;
            Task<Lobby> request;

            try
            {
                request = LobbyService.Instance.GetLobbyAsync(lobbyId);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RECON] Unable to start online squad refresh: " + exception.Message);
                isRefreshing = false;
                yield break;
            }

            while (!request.IsCompleted)
                yield return null;

            if (request.IsFaulted || request.IsCanceled)
            {
                Debug.LogWarning("[RECON] Online squad refresh failed: " +
                    (request.Exception != null ? request.Exception.GetBaseException().Message : "request cancelled"));
                isRefreshing = false;
                yield break;
            }

            if (request.Result != null && lobbyId != null)
                ApplyLobby(request.Result);

            isRefreshing = false;
        }

        private void ApplyLobby(Lobby lobby)
        {
            var next = new SquadSlot[SquadCapacity];
            for (int i = 0; i < SquadCapacity; i++)
                next[i] = EmptySlot(i);

            if (lobby.Players != null)
            {
                int count = Mathf.Min(lobby.Players.Count, SquadCapacity);
                for (int i = 0; i < count; i++)
                {
                    Player player = lobby.Players[i];
                    string displayName = GetDisplayName(player);

                    next[i] = new SquadSlot
                    {
                        Index = i,
                        IsOccupied = true,
                        PlayerId = player.Id,
                        DisplayName = displayName,
                        IsHost = player.Id == lobby.HostId
                    };
                }
            }

            if (!AreEquivalent(slots, next))
            {
                Array.Copy(next, slots, SquadCapacity);
                onSquadChanged?.Invoke(slots);
            }
        }

        private static string GetDisplayName(Player player)
        {
            if (player != null && player.Data != null &&
                player.Data.TryGetValue(DisplayNameKey, out PlayerDataObject nameData) &&
                nameData != null && !string.IsNullOrWhiteSpace(nameData.Value))
            {
                return nameData.Value.Trim();
            }

            if (player == null || string.IsNullOrWhiteSpace(player.Id))
                return "Unknown Operator";

            string id = player.Id;
            return "Operator " + id.Substring(0, Math.Min(6, id.Length));
        }

        private void PublishEmpty()
        {
            var changed = false;
            for (int i = 0; i < SquadCapacity; i++)
            {
                SquadSlot empty = EmptySlot(i);
                if (!AreEquivalent(slots[i], empty))
                    changed = true;
                slots[i] = empty;
            }

            if (changed)
                onSquadChanged?.Invoke(slots);
        }

        private static SquadSlot EmptySlot(int index)
        {
            return new SquadSlot
            {
                Index = index,
                IsOccupied = false,
                PlayerId = string.Empty,
                DisplayName = string.Empty,
                IsHost = false
            };
        }

        private static bool AreEquivalent(SquadSlot[] a, SquadSlot[] b)
        {
            for (int i = 0; i < SquadCapacity; i++)
                if (!AreEquivalent(a[i], b[i]))
                    return false;
            return true;
        }

        private static bool AreEquivalent(SquadSlot a, SquadSlot b)
        {
            return a.IsOccupied == b.IsOccupied &&
                   a.PlayerId == b.PlayerId &&
                   a.DisplayName == b.DisplayName &&
                   a.IsHost == b.IsHost;
        }
    }
}
