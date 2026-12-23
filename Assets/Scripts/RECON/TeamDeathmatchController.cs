using System;
using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Handles local prototype Team Deathmatch scoring.
    /// Elimination reports and score changes must be validated by the server in multiplayer.
    /// </summary>
    public class TeamDeathmatchController : MonoBehaviour
    {
        [Header("Required Managers")]
        [SerializeField] private TeamManager teamManager;
        [SerializeField] private MatchManager matchManager;

        [Header("Match Settings")]
        [Min(1)]
        [SerializeField] private int scoreLimit = 50;

        private bool matchHasWinner;

        public RECONTeam WinningTeam { get; private set; } = RECONTeam.None;
        public int ScoreLimit => scoreLimit;
        public bool MatchHasWinner => matchHasWinner;

        public event Action<RECONTeam> OnTeamDeathmatchWon;

        private void Awake()
        {
            scoreLimit = Mathf.Max(1, scoreLimit);

            if (teamManager == null)
                teamManager = FindFirstObjectByType<TeamManager>();

            if (matchManager == null)
                matchManager = FindFirstObjectByType<MatchManager>();

            if (teamManager == null || matchManager == null)
            {
                Debug.LogError(
                    "TeamDeathmatchController requires TeamManager and MatchManager.",
                    this
                );
            }
        }

        public void RegisterElimination(GameObject killer, GameObject victim)
        {
            if (matchHasWinner || !CanScoreElimination(killer, victim))
                return;

            RECONTeam killerTeam = teamManager.GetPlayerTeam(killer);
            teamManager.AddScore(killerTeam, 1);

            CheckForWinner(killerTeam);
        }

        private bool CanScoreElimination(GameObject killer, GameObject victim)
        {
            if (teamManager == null || matchManager == null)
                return false;

            if (matchManager.CurrentMatchState != MatchState.InProgress ||
                matchManager.CurrentGameMode != GameMode.TeamDeathmatch)
            {
                return false;
            }

            if (killer == null || victim == null || killer == victim)
                return false;

            return teamManager.AreEnemies(killer, victim);
        }

        private void CheckForWinner(RECONTeam scoringTeam)
        {
            if (teamManager == null || matchManager == null ||
                teamManager.GetScore(scoringTeam) < scoreLimit)
            {
                return;
            }

            matchHasWinner = true;
            WinningTeam = scoringTeam;

            Debug.Log(scoringTeam + " team wins Team Deathmatch!", this);
            OnTeamDeathmatchWon?.Invoke(scoringTeam);

            matchManager.EndMatch();
        }

        public void ResetController()
        {
            matchHasWinner = false;
            WinningTeam = RECONTeam.None;

            if (teamManager != null)
                teamManager.ResetScores();
        }

        private void OnDestroy()
        {
            OnTeamDeathmatchWon = null;
        }
    }
}
