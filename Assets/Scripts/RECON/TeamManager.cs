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

    /// <summary>
    /// Tracks local prototype team membership and Team Deathmatch scores.
    /// Multiplayer migration must move ownership and score changes to the server.
    /// </summary>
    public class TeamManager : MonoBehaviour
    {
        private readonly Dictionary<GameObject, RECONTeam> playerTeams =
            new Dictionary<GameObject, RECONTeam>();

        private int redTeamScore;
        private int blueTeamScore;

        public int RedTeamScore => redTeamScore;
        public int BlueTeamScore => blueTeamScore;
        public int RegisteredPlayerCount => playerTeams.Count;

        public event Action<RECONTeam, int> OnTeamScoreChanged;
        public event Action<GameObject, RECONTeam> OnPlayerTeamChanged;

        public void RegisterPlayer(GameObject player, RECONTeam team)
        {
            if (player == null || !IsPlayableTeam(team))
                return;

            RemoveDestroyedPlayers();

            if (playerTeams.TryGetValue(player, out RECONTeam currentTeam) &&
                currentTeam == team)
            {
                return;
            }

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

            return playerTeams.TryGetValue(player, out RECONTeam team)
                ? team
                : RECONTeam.None;
        }

        public bool AreEnemies(GameObject playerA, GameObject playerB)
        {
            if (playerA == null || playerB == null || playerA == playerB)
                return false;

            RECONTeam teamA = GetPlayerTeam(playerA);
            RECONTeam teamB = GetPlayerTeam(playerB);

            return IsPlayableTeam(teamA) &&
                   IsPlayableTeam(teamB) &&
                   teamA != teamB;
        }

        public int GetTeamPlayerCount(RECONTeam team)
        {
            if (!IsPlayableTeam(team))
                return 0;

            RemoveDestroyedPlayers();

            int count = 0;
            foreach (KeyValuePair<GameObject, RECONTeam> entry in playerTeams)
            {
                if (entry.Value == team)
                    count++;
            }

            return count;
        }

        public void AddScore(RECONTeam team, int points = 1)
        {
            if (!IsPlayableTeam(team) || points <= 0)
                return;

            int newScore;

            if (team == RECONTeam.Red)
            {
                redTeamScore = (int)Math.Min(int.MaxValue, (long)redTeamScore + points);
                newScore = redTeamScore;
            }
            else
            {
                blueTeamScore = (int)Math.Min(int.MaxValue, (long)blueTeamScore + points);
                newScore = blueTeamScore;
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

        public void ClearPlayers()
        {
            playerTeams.Clear();
        }

        private static bool IsPlayableTeam(RECONTeam team)
        {
            return team == RECONTeam.Red || team == RECONTeam.Blue;
        }

        private void RemoveDestroyedPlayers()
        {
            List<GameObject> destroyedPlayers = null;

            foreach (KeyValuePair<GameObject, RECONTeam> entry in playerTeams)
            {
                if (entry.Key != null)
                    continue;

                if (destroyedPlayers == null)
                    destroyedPlayers = new List<GameObject>();

                destroyedPlayers.Add(entry.Key);
            }

            if (destroyedPlayers == null)
                return;

            foreach (GameObject player in destroyedPlayers)
                playerTeams.Remove(player);
        }

        private void OnDestroy()
        {
            playerTeams.Clear();
            OnTeamScoreChanged = null;
            OnPlayerTeamChanged = null;
        }
    }
}
