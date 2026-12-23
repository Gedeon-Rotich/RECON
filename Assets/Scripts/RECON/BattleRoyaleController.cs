
using System;
using System.Collections.Generic;
using UnityEngine;

namespace RECON
{
    public class BattleRoyaleController : MonoBehaviour
    {
        [Header("Required Manager")]
        [SerializeField] private MatchManager matchManager;

        private readonly HashSet<GameObject> registeredPlayers =
            new HashSet<GameObject>();

        private readonly HashSet<GameObject> alivePlayers =
            new HashSet<GameObject>();

        private readonly Dictionary<GameObject, Action> eliminationHandlers =
            new Dictionary<GameObject, Action>();

        private bool matchHasWinner;

        public int RegisteredPlayerCount => registeredPlayers.Count;
        public int AlivePlayerCount => alivePlayers.Count;
        public bool MatchHasWinner => matchHasWinner;

        public GameObject WinningPlayer { get; private set; }

        public event Action<GameObject> OnBattleRoyaleWon;
        public event Action OnBattleRoyaleDraw;
        public event Action<int> OnAlivePlayerCountChanged;

        private void Awake()
        {
            if (matchManager == null)
            {
                Debug.LogError(
                    "BattleRoyaleController requires a MatchManager reference."
                );
            }
        }

        private void OnEnable()
        {
            if (matchManager != null)
            {
                matchManager.OnMatchStarted += StartBattleRoyale;
            }
        }

        private void OnDisable()
        {
            if (matchManager != null)
            {
                matchManager.OnMatchStarted -= StartBattleRoyale;
            }

            foreach (var entry in eliminationHandlers)
            {
                PlayerHealth health = entry.Key != null
                    ? entry.Key.GetComponent<PlayerHealth>()
                    : null;

                if (health != null)
                {
                    health.OnPlayerEliminated -= entry.Value;
                }
            }

            eliminationHandlers.Clear();
        }

        public void RegisterPlayer(GameObject player)
        {
            if (player == null || registeredPlayers.Contains(player))
                return;

            PlayerHealth health = player.GetComponent<PlayerHealth>();

            if (health == null)
            {
                Debug.LogError(
                    player.name + " requires a PlayerHealth component."
                );
                return;
            }

            registeredPlayers.Add(player);

            Action handler = () => HandlePlayerEliminated(player);

            eliminationHandlers.Add(player, handler);

            health.OnPlayerEliminated += handler;

            if (matchManager != null &&
                matchManager.CurrentMatchState == MatchState.InProgress &&
                matchManager.CurrentGameMode == GameMode.BattleRoyale &&
                !health.IsEliminated)
            {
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
                {
                    health.OnPlayerEliminated -= handler;
                }

                eliminationHandlers.Remove(player);
            }

            registeredPlayers.Remove(player);
            alivePlayers.Remove(player);

            OnAlivePlayerCountChanged?.Invoke(alivePlayers.Count);
        }

        private void StartBattleRoyale()
        {
            if (matchManager == null ||
                matchManager.CurrentGameMode != GameMode.BattleRoyale)
                return;

            matchHasWinner = false;
            WinningPlayer = null;

            alivePlayers.Clear();

            foreach (GameObject player in registeredPlayers)
            {
                if (player == null)
                    continue;

                PlayerHealth health = player.GetComponent<PlayerHealth>();

                if (health != null && !health.IsEliminated)
                {
                    alivePlayers.Add(player);
                }
            }

            OnAlivePlayerCountChanged?.Invoke(alivePlayers.Count);

            Debug.Log(
                "Battle Royale started with " +
                alivePlayers.Count + " surviving players."
            );
        }

        private void HandlePlayerEliminated(GameObject player)
        {
            if (matchHasWinner || player == null)
                return;

            if (matchManager == null ||
                matchManager.CurrentGameMode != GameMode.BattleRoyale ||
                matchManager.CurrentMatchState != MatchState.InProgress)
                return;

            if (!alivePlayers.Remove(player))
                return;

            OnAlivePlayerCountChanged?.Invoke(alivePlayers.Count);

            CheckForWinner();
        }

        private void CheckForWinner()
        {
            if (registeredPlayers.Count < 2)
                return;

            if (alivePlayers.Count == 1)
            {
                foreach (GameObject player in alivePlayers)
                {
                    matchHasWinner = true;
                    WinningPlayer = player;

                    Debug.Log(
                        "BATTLE ROYALE WINNER: " + player.name
                    );

                    OnBattleRoyaleWon?.Invoke(player);

                    matchManager.EndMatch();
                    return;
                }
            }
            else if (alivePlayers.Count == 0)
            {
                matchHasWinner = true;

                Debug.Log("Battle Royale ended with no winner.");

                OnBattleRoyaleDraw?.Invoke();

                matchManager.EndMatch();
            }
        }

        public void ResetBattleRoyale()
        {
            matchHasWinner = false;
            WinningPlayer = null;

            alivePlayers.Clear();

            OnAlivePlayerCountChanged?.Invoke(0);
        }
    }
}
