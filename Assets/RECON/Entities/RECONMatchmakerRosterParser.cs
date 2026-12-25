using System;
using System.Collections.Generic;
using UnityEngine;

namespace RECON.Entities
{
    [Serializable]
    public sealed class RECONMatchmakerResults
    {
        public RECONMatchmakerMatchProperties matchProperties;
        public string matchId;
        public string environmentId;
    }

    [Serializable]
    public sealed class RECONMatchmakerMatchProperties
    {
        public RECONMatchmakerTeam[] teams;
        public RECONMatchmakerPlayer[] players;
    }

    [Serializable]
    public sealed class RECONMatchmakerTeam
    {
        public string teamName;
        public string teamId;
        public string[] playerIDs;
    }

    [Serializable]
    public sealed class RECONMatchmakerPlayer
    {
        public string id;
        public RECONMatchmakerCustomData customData;
    }

    [Serializable]
    public sealed class RECONMatchmakerCustomData
    {
        public string partySessionId;
        public int partySlot;
        public int squadSize;
        public string operatorId;
    }

    [Serializable]
    public sealed class RECONVerifiedMatchRoster
    {
        public string MatchId;
        public string EnvironmentId;
        public readonly List<RECONVerifiedRosterPlayer> Players = new List<RECONVerifiedRosterPlayer>(100);
    }

    [Serializable]
    public struct RECONVerifiedRosterPlayer
    {
        public string UnityPlayerId;
        public int SquadId;
        public int PartySlot;
        public int SquadSize;
        public string OperatorId;
    }

    /// <summary>
    /// Parses and validates the official Unity Matchmaker StoredMatchmakingResults response.
    /// IMPORTANT: this validates structure and team consistency only. The JSON must first be
    /// retrieved by a trusted server-side adapter using server credentials over authenticated TLS.
    /// Never pass client-supplied JSON to this validator and treat it as an authenticated roster.
    /// </summary>
    public static class RECONMatchmakerRosterParser
    {
        public const int MaximumMatchPlayers = 100;
        public const int MaximumSquadPlayers = 4;

        public static bool TryParseAndValidate(string json, out RECONVerifiedMatchRoster roster, out string error)
        {
            roster = null;
            error = null;

            if (string.IsNullOrWhiteSpace(json))
                return Reject("Matchmaker results payload is empty.", out error);

            RECONMatchmakerResults response;
            try
            {
                response = JsonUtility.FromJson<RECONMatchmakerResults>(json);
            }
            catch (Exception exception)
            {
                return Reject("Matchmaker results JSON could not be parsed: " + exception.Message, out error);
            }

            if (response == null || string.IsNullOrWhiteSpace(response.matchId) || string.IsNullOrWhiteSpace(response.environmentId) ||
                response.matchProperties == null ||
                response.matchProperties.teams == null ||
                response.matchProperties.players == null)
                return Reject("Matchmaker results are missing match ID, teams, or players.", out error);

            var result = new RECONVerifiedMatchRoster { MatchId = response.matchId, EnvironmentId = response.environmentId };
            var playerIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var player in response.matchProperties.players)
            {
                if (player == null || string.IsNullOrWhiteSpace(player.id) || !playerIds.Add(player.id))
                    return Reject("Matchmaker results contain an empty or duplicate player ID.", out error);
            }

            if (playerIds.Count < 1 || playerIds.Count > MaximumMatchPlayers)
                return Reject("Match roster must contain between 1 and 100 players.", out error);

            var assignedPlayers = new HashSet<string>(StringComparer.Ordinal);
            var squadIds = new HashSet<string>(StringComparer.Ordinal);
            var partyToTeam = new Dictionary<string, string>(StringComparer.Ordinal);
            var partySlots = new HashSet<string>(StringComparer.Ordinal);
            var partySquadSizes = new Dictionary<string, int>(StringComparer.Ordinal);
            int nextSquadId = 1;

            foreach (var team in response.matchProperties.teams)
            {
                if (team == null || string.IsNullOrWhiteSpace(team.teamId) ||
                    !squadIds.Add(team.teamId) || team.playerIDs == null ||
                    team.playerIDs.Length < 1 || team.playerIDs.Length > MaximumSquadPlayers)
                    return Reject("Matchmaker returned an invalid squad/team definition.", out error);

                foreach (var playerId in team.playerIDs)
                {
                    if (string.IsNullOrWhiteSpace(playerId) ||
                        !playerIds.Contains(playerId) ||
                        !assignedPlayers.Add(playerId))
                        return Reject("A team references an unknown or multiply assigned player.", out error);

                    var player = FindPlayer(response.matchProperties.players, playerId);
                    var customData = player.customData;
                    int slot = customData != null ? customData.partySlot : -1;
                    int squadSize = customData != null ? customData.squadSize : -1;
                    string partyId = customData != null ? customData.partySessionId : null;
                    if (slot < 0 || slot > 3 || squadSize < 1 || squadSize > MaximumSquadPlayers || string.IsNullOrWhiteSpace(partyId))
                        return Reject("A player has invalid party ID, slot, or squad-size metadata.", out error);
                    if (partyToTeam.TryGetValue(partyId, out var existingTeam) && !string.Equals(existingTeam, team.teamId, StringComparison.Ordinal))
                        return Reject("A party was split across multiple Matchmaker teams.", out error);
                    partyToTeam[partyId] = team.teamId;
                    if (partySquadSizes.TryGetValue(partyId, out var existingSize) && existingSize != squadSize)
                        return Reject("A party contains inconsistent squad-size metadata.", out error);
                    partySquadSizes[partyId] = squadSize;
                    if (!partySlots.Add(partyId + ":" + slot))
                        return Reject("A party contains a duplicate party slot.", out error);

                    result.Players.Add(new RECONVerifiedRosterPlayer
                    {
                        UnityPlayerId = playerId,
                        SquadId = nextSquadId,
                        PartySlot = slot,
                        SquadSize = squadSize,
                        OperatorId = customData != null ? customData.operatorId : string.Empty
                    });
                }

                nextSquadId++;
            }

            if (assignedPlayers.Count != playerIds.Count)
                return Reject("One or more matched players are not assigned to a team.", out error);
            foreach (var party in partySquadSizes)
            {
                int memberCount = 0;
                foreach (var rosterPlayer in result.Players)
                {
                    var source = FindPlayer(response.matchProperties.players, rosterPlayer.UnityPlayerId);
                    if (source != null && source.customData != null && source.customData.partySessionId == party.Key)
                        memberCount++;
                }
                if (memberCount > party.Value)
                    return Reject("A party has more members than its selected squad size.", out error);
            }

            roster = result;
            return true;
        }

        private static RECONMatchmakerPlayer FindPlayer(RECONMatchmakerPlayer[] players, string id)
        {
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && string.Equals(players[i].id, id, StringComparison.Ordinal))
                    return players[i];
            return null;
        }

        private static bool Reject(string message, out string error)
        {
            error = message;
            return false;
        }
    }
}
