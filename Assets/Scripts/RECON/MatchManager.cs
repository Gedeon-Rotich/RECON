using System;
using UnityEngine;

namespace RECON
{
    public enum GameMode
    {
        BattleRoyale,
        TeamDeathmatch
    }

    public enum MatchState
    {
        Waiting,
        Starting,
        InProgress,
        Completed
    }

    /// <summary>
    /// Controls the local prototype match lifecycle and timer.
    /// In multiplayer, the server must own match state and publish replicated updates.
    /// </summary>
    public class MatchManager : MonoBehaviour
    {
        [Header("Game Mode")]
        [SerializeField] private GameMode gameMode = GameMode.BattleRoyale;

        [Header("Match Settings")]
        [Min(1f)]
        [SerializeField] private float matchDuration = 900f;
        [SerializeField] private bool startMatchOnAwake;

        private float remainingTime;
        private MatchState matchState = MatchState.Waiting;

        public GameMode CurrentGameMode => gameMode;
        public MatchState CurrentMatchState => matchState;
        public float RemainingTime => remainingTime;

        public event Action OnMatchStarted;
        public event Action OnMatchCompleted;
        public event Action<float> OnMatchTimerUpdated;

        private void Awake()
        {
            if (float.IsNaN(matchDuration) || float.IsInfinity(matchDuration))
                matchDuration = 900f;

            matchDuration = Mathf.Max(1f, matchDuration);
            remainingTime = matchDuration;

            if (startMatchOnAwake)
                StartMatch();
        }

        private void Update()
        {
            if (matchState != MatchState.InProgress)
                return;

            remainingTime = Mathf.Max(0f, remainingTime - Time.deltaTime);
            OnMatchTimerUpdated?.Invoke(remainingTime);

            if (remainingTime <= 0f)
                EndMatch();
        }

        public void StartMatch()
        {
            // A completed match must be explicitly reset before it can start again.
            if (matchState != MatchState.Waiting)
                return;

            matchState = MatchState.Starting;
            remainingTime = matchDuration;
            PlayerHealth[] matchPlayers = FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None);
            for (int i = 0; i < matchPlayers.Length; i++)
            {
                if (matchPlayers[i] != null)
                    matchPlayers[i].StartMatchStats(Time.time);
            }
            matchState = MatchState.InProgress;

            OnMatchTimerUpdated?.Invoke(remainingTime);
            OnMatchStarted?.Invoke();

            Debug.Log("RECON match started: " + gameMode);
        }

        public void EndMatch()
        {
            if (matchState == MatchState.Completed)
                return;

            matchState = MatchState.Completed;
            OnMatchCompleted?.Invoke();

            Debug.Log("RECON match completed!");
        }

        public void SetGameMode(GameMode newMode)
        {
            if (matchState == MatchState.InProgress ||
                !Enum.IsDefined(typeof(GameMode), newMode))
            {
                return;
            }

            gameMode = newMode;
        }

        public void ResetMatch()
        {
            remainingTime = matchDuration;
            matchState = MatchState.Waiting;
            OnMatchTimerUpdated?.Invoke(remainingTime);
        }

        private void OnDestroy()
        {
            OnMatchStarted = null;
            OnMatchCompleted = null;
            OnMatchTimerUpdated = null;
        }
    }
}
