
using System;
using UnityEngine;

namespace RECON
{
    public class TeamDeathmatchController : MonoBehaviour
    {
        [Header("Required Managers")]
        [SerializeField] private TeamManager teamManager;
        [SerializeField] private MatchManager matchManager;

        [Header("Match Settings")]
        [SerializeField] private int scoreLimit = 50;

        private bool matchHasWinner;

        public RECONTeam WinningTeam { get; private set; }
        public int ScoreLimit => scoreLimit;

        public event Action<RECONTeam> OnTeamDeathmatchWon;

        private void Awake()
        {
            scoreLimit = Mathf.Max(1, scoreLimit);

            if (teamManager == null)
            {
                teamManager = FindFirstObjectByType<TeamManager>();
            }

            if (matchManager == null)
            {
                matchManager = FindFirstObjectByType<MatchManager>();
            }

            if (teamManager == null || matchManager == null)
            {
                Debug.LogError(
                    "TeamDeathmatchController requires TeamManager and MatchManager."
                );
            }
        }

        public void RegisterElimination(GameObject killer, GameObject victim)
        {
            if (matchHasWinner)
                return;

            if (teamManager == null || matchManager == null)
                return;

            if (matchManager.CurrentMatchState != MatchState.InProgress)
                return;

            if (matchManager.CurrentGameMode != GameMode.TeamDeathmatch)
                return;

            if (killer == null || victim == null || killer == victim)
                return;

            if (!teamManager.AreEnemies(killer, victim))
                return;

            RECONTeam killerTeam = teamManager.GetPlayerTeam(killer);

            teamManager.AddScore(killerTeam, 1);

            CheckForWinner(killerTeam);
        }

        private void CheckForWinner(RECONTeam scoringTeam)
        {
            if (teamManager.GetScore(scoringTeam) < scoreLimit)
                return;

            matchHasWinner = true;
            WinningTeam = scoringTeam;

            Debug.Log(scoringTeam + " team wins Team Deathmatch!");

            OnTeamDeathmatchWon?.Invoke(scoringTeam);

            matchManager.EndMatch();
        }

        public void ResetController()
        {
            matchHasWinner = false;
            WinningTeam = RECONTeam.None;

            if (teamManager != null)
            {
                teamManager.ResetScores();
            }
        }
    }
}
