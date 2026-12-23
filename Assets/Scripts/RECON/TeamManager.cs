
using System;
using System.Collections.Generic;
using UnityEngine;

namespace RECON
{
    public enum RECONTeam
    {
        None,
        Red,
        Blue
    }

    public class TeamManager : MonoBehaviour
    {
        private Dictionary<GameObject, RECONTeam> playerTeams =
            new Dictionary<GameObject, RECONTeam>();

        private int redTeamScore;
        private int blueTeamScore;

        public int RedTeamScore => redTeamScore;
        public int BlueTeamScore => blueTeamScore;

        public event Action<RECONTeam, int> OnTeamScoreChanged;
        public event Action<GameObject, RECONTeam> OnPlayerTeamChanged;

        public void RegisterPlayer(GameObject player, RECONTeam team)
        {
            if (player == null || team == RECONTeam.None)
                return;

            playerTeams[player] = team;

            OnPlayerTeamChanged?.Invoke(player, team);

            Debug.Log(player.name + " joined " + team + " team.");
        }

        public void UnregisterPlayer(GameObject player)
        {
            if (player == null)
                return;

            playerTeams.Remove(player);
        }

        public void SetPlayerTeam(GameObject player, RECONTeam newTeam)
        {
            if (player == null)
                return;

            if (newTeam == RECONTeam.None)
            {
                UnregisterPlayer(player);
                return;
            }

            RegisterPlayer(player, newTeam);
        }

        public RECONTeam GetPlayerTeam(GameObject player)
        {
            if (player == null)
                return RECONTeam.None;

            if (playerTeams.TryGetValue(player, out RECONTeam team))
            {
                return team;
            }

            return RECONTeam.None;
        }

        public bool AreEnemies(GameObject playerA, GameObject playerB)
        {
            RECONTeam teamA = GetPlayerTeam(playerA);
            RECONTeam teamB = GetPlayerTeam(playerB);

            if (teamA == RECONTeam.None || teamB == RECONTeam.None)
                return false;

            return teamA != teamB;
        }

        public void AddScore(RECONTeam team, int points = 1)
        {
            if (points <= 0)
                return;

            int newScore;

            switch (team)
            {
                case RECONTeam.Red:
                    redTeamScore += points;
                    newScore = redTeamScore;
                    break;

                case RECONTeam.Blue:
                    blueTeamScore += points;
                    newScore = blueTeamScore;
                    break;

                default:
                    return;
            }

            OnTeamScoreChanged?.Invoke(team, newScore);

            Debug.Log(team + " team score: " + newScore);
        }

        public int GetScore(RECONTeam team)
        {
            switch (team)
            {
                case RECONTeam.Red:
                    return redTeamScore;

                case RECONTeam.Blue:
                    return blueTeamScore;

                default:
                    return 0;
            }
        }

        public void ResetScores()
        {
            redTeamScore = 0;
            blueTeamScore = 0;

            OnTeamScoreChanged?.Invoke(RECONTeam.Red, redTeamScore);
            OnTeamScoreChanged?.Invoke(RECONTeam.Blue, blueTeamScore);
        }

        private void OnDestroy()
        {
            playerTeams.Clear();
        }
    }
}
