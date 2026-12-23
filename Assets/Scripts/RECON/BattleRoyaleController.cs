using System;
using System.Collections.Generic;
using UnityEngine;

namespace RECON
{
    [DisallowMultipleComponent]
    public class BattleRoyaleController : MonoBehaviour
    {
        [Header("Required Manager")]
        [SerializeField] private MatchManager matchManager;

        [Header("Player Limits")]
        [SerializeField] private int maximumPlayers = 100;
        [SerializeField] private int minimumPlayersForWinner = 2;

        private readonly HashSet<GameObject> registeredPlayers =
            new HashSet<GameObject>();

        private readonly HashSet<GameObject> alivePlayers =
            new HashSet<GameObject>();

        private readonly Dictionary<GameObject, int> placements =
            new Dictionary<GameObject, int>();

        private readonly Dictionary<GameObject, Action> eliminationHandlers =
            new Dictionary<GameObject, Action>();

        private bool matchHasWinner;
        private bool hasInitializedCurrentMatch;
        private int participantsInCurrentMatch;

        public int RegisteredPlayerCount => registeredPlayers.Count;
        public int AlivePlayerCount => alivePlayers.Count;
        public bool MatchHasWinner => matchHasWinner;
        public GameObject WinningPlayer { get; private set; }

        public int GetPlacement(GameObject player)
        {
            if (player == null)
                return 0;

            if (WinningPlayer == player)
                return 1;

            if (placements.TryGetValue(player, out int placement))
                return placement;

            return alivePlayers.Contains(player) ? 1 : 0;
        }

        public event Action<GameObject> OnBattleRoyaleWon;
        public event Action OnBattleRoyaleDraw;
        public event Action<int> OnAlivePlayerCountChanged;

        private void Awake()
        {
            maximumPlayers = Mathf.Max(2, maximumPlayers);
            minimumPlayersForWinner = Mathf.Clamp(
                minimumPlayersForWinner, 2, maximumPlayers
            );

            if (matchManager == null)
                matchManager = FindFirstObjectByType<MatchManager>();

            if (matchManager == null)
                Debug.LogError(
                    "BattleRoyaleController requires a MatchManager reference.",
                    this
                );
        }

        private void OnEnable()
        {
            if (matchManager != null)
            {
                matchManager.OnMatchStarted -= StartBattleRoyale;
                matchManager.OnMatchStarted += StartBattleRoyale;
                matchManager.OnMatchCompleted -= HandleMatchCompleted;
                matchManager.OnMatchCompleted += HandleMatchCompleted;
            }

            // Rebind player events if this component was disabled and re-enabled.
            foreach (GameObject player in registeredPlayers)
                BindEliminationHandler(player);

            // Awake/OnEnable order can mean the match began before this
            // component subscribed to OnMatchStarted.
            if (IsBattleRoyaleInProgress() && !hasInitializedCurrentMatch)
                StartBattleRoyale();
        }

        private void OnDisable()
        {
            if (matchManager != null)
            {
                matchManager.OnMatchStarted -= StartBattleRoyale;
                matchManager.OnMatchCompleted -= HandleMatchCompleted;
            }

            foreach (var entry in eliminationHandlers)
            {
                if (entry.Key == null)
                    continue;

                PlayerHealth health = entry.Key.GetComponent<PlayerHealth>();

                if (health != null)
                    health.OnPlayerEliminated -= entry.Value;
            }

            // Keep registered/alive sets intact. OnEnable will restore subscriptions.
            eliminationHandlers.Clear();
        }

        public void RegisterPlayer(GameObject player)
        {
            if (player == null || registeredPlayers.Contains(player))
                return;

            if (registeredPlayers.Count >= maximumPlayers)
            {
                Debug.LogWarning(
                    "Battle Royale player limit reached (" + maximumPlayers + ").",
                    player
                );
                return;
            }

            PlayerHealth health = player.GetComponent<PlayerHealth>();

            if (health == null)
            {
                Debug.LogError(
                    player.name + " requires a PlayerHealth component.",
                    player
                );
                return;
            }

            registeredPlayers.Add(player);

            BindEliminationHandler(player);

            if (IsBattleRoyaleInProgress() && !health.IsEliminated)
            {
                participantsInCurrentMatch++;
                alivePlayers.Add(player);
                OnAlivePlayerCountChanged?.Invoke(alivePlayers.Count);
            }
        }

        public void UnregisterPlayer(GameObject player)
        {
            if (player == null)
                return;

            if (eliminationHandlers.TryGetValue(player, out Action handler))
            {
                PlayerHealth health = player.GetComponent<PlayerHealth>();

                if (health != null)
                    health.OnPlayerEliminated -= handler;

                eliminationHandlers.Remove(player);
            }

            bool wasAlive = alivePlayers.Remove(player);
            registeredPlayers.Remove(player);

            if (wasAlive)
            {
                OnAlivePlayerCountChanged?.Invoke(alivePlayers.Count);

                if (IsBattleRoyaleInProgress())
                    CheckForWinner();
            }
        }

        private void StartBattleRoyale()
        {
            if (!IsBattleRoyaleInProgress() || hasInitializedCurrentMatch)
                return;

            hasInitializedCurrentMatch = true;
            matchHasWinner = false;
            WinningPlayer = null;
            placements.Clear();
            alivePlayers.Clear();
            participantsInCurrentMatch = 0;

            RemoveDestroyedPlayers();

            foreach (GameObject player in registeredPlayers)
            {
                PlayerHealth health = player.GetComponent<PlayerHealth>();

                if (health != null && !health.IsEliminated)
                {
                    alivePlayers.Add(player);
                    participantsInCurrentMatch++;
                }
            }

            OnAlivePlayerCountChanged?.Invoke(alivePlayers.Count);

            Debug.Log(
                "Battle Royale started with " + alivePlayers.Count +
                " surviving players (maximum " + maximumPlayers + ")."
            );

            if (registeredPlayers.Count < minimumPlayersForWinner)
            {
                Debug.LogWarning(
                    "Not enough registered players for a Battle Royale match."
                );
            }
        }

        private void BindEliminationHandler(GameObject player)
        {
            if (player == null || eliminationHandlers.ContainsKey(player))
                return;

            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health == null)
                return;

            Action handler = () => HandlePlayerEliminated(player);
            eliminationHandlers.Add(player, handler);
            health.OnPlayerEliminated -= handler;
            health.OnPlayerEliminated += handler;
        }

        private void HandlePlayerEliminated(GameObject player)
        {
            if (matchHasWinner || player == null || !IsBattleRoyaleInProgress())
                return;

            if (!alivePlayers.Remove(player))
                return;

            placements[player] = alivePlayers.Count + 1;
            OnAlivePlayerCountChanged?.Invoke(alivePlayers.Count);
            CheckForWinner();
        }

        private void CheckForWinner()
        {
            if (matchHasWinner || !IsBattleRoyaleInProgress())
                return;

            RemoveDestroyedPlayers();

            // Count participants at match start (plus legitimate late joiners),
            // not the current registrations: disconnecting must not erase a match
            // that already had enough participants to produce a winner.
            if (participantsInCurrentMatch < minimumPlayersForWinner)
                return;

            if (alivePlayers.Count == 1)
            {
                foreach (GameObject player in alivePlayers)
                {
                    matchHasWinner = true;
                    WinningPlayer = player;
                    placements[player] = 1;

                    Debug.Log("BATTLE ROYALE WINNER: " + player.name);
                    OnBattleRoyaleWon?.Invoke(player);
                    matchManager.EndMatch();
                    return;
                }
            }

            if (alivePlayers.Count == 0)
            {
                matchHasWinner = true;
                Debug.Log("Battle Royale ended with no winner.");
                OnBattleRoyaleDraw?.Invoke();
                matchManager.EndMatch();
            }
        }

        private bool IsBattleRoyaleInProgress()
        {
            return matchManager != null &&
                   matchManager.CurrentGameMode == GameMode.BattleRoyale &&
                   matchManager.CurrentMatchState == MatchState.InProgress;
        }

        private void RemoveDestroyedPlayers()
        {
            registeredPlayers.RemoveWhere(player => player == null);
            alivePlayers.RemoveWhere(player => player == null);

            List<GameObject> destroyedKeys = new List<GameObject>();

            foreach (var entry in eliminationHandlers)
            {
                if (entry.Key == null)
                    destroyedKeys.Add(entry.Key);
            }

            foreach (GameObject player in destroyedKeys)
                eliminationHandlers.Remove(player);
        }

        private void HandleMatchCompleted()
        {
            hasInitializedCurrentMatch = false;
        }

        public void ResetBattleRoyale()
        {
            hasInitializedCurrentMatch = false;
            matchHasWinner = false;
            WinningPlayer = null;
            placements.Clear();
            alivePlayers.Clear();
            participantsInCurrentMatch = 0;

            OnAlivePlayerCountChanged?.Invoke(0);
        }
    }
}