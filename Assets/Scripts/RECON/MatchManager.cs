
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

    public class MatchManager : MonoBehaviour
    {
        [Header("Game Mode")]
        [SerializeField] private GameMode gameMode =
            GameMode.BattleRoyale;

        [Header("Match Settings")]
        [SerializeField] private float matchDuration = 900f;
        [SerializeField] private bool startMatchOnAwake = false;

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
            matchDuration = Mathf.Max(1f, matchDuration);
            remainingTime = matchDuration;

            if (startMatchOnAwake)
            {
                StartMatch();
            }
        }

        private void Update()
        {
            if (matchState != MatchState.InProgress)
                return;

            remainingTime -= Time.deltaTime;
            remainingTime = Mathf.Max(0f, remainingTime);

            OnMatchTimerUpdated?.Invoke(remainingTime);

            if (remainingTime <= 0f)
            {
                EndMatch();
            }
        }

        public void StartMatch()
        {
            if (matchState == MatchState.InProgress)
                return;

            matchState = MatchState.Starting;

            remainingTime = matchDuration;

            matchState = MatchState.InProgress;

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
            if (matchState == MatchState.InProgress)
                return;

            gameMode = newMode;
        }

        public void ResetMatch()
        {
            remainingTime = matchDuration;
            matchState = MatchState.Waiting;
        }
    }
}
