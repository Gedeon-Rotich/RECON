using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using UnityEngine;

namespace RECON
{
    [Serializable]
    public sealed class RECONSeasonLeaderboardResponse
    {
        public string category;
        public string environmentId;
        public string season;
        public string rankingPolicy;
        public List<RECONSeasonLeaderboardEntry> entries;
    }

    [Serializable]
    public sealed class RECONSeasonLeaderboardEntry
    {
        public int rank;
        public string playerId;
        public string displayName;
        public int matchesPlayed;
        public int victories;
        public int topFive;
        public int totalKills;
        public double averagePlacement;
        public double damageDealt;
    }

    public sealed class RECONLeaderboardClient : MonoBehaviour
    {
        [SerializeField] private string moduleName = "RECONAdmissionCredentialModule";
        [SerializeField] private string endpointName = "GetSeasonLeaderboard";
        public bool IsLoading { get; private set; }
        public event Action<RECONSeasonLeaderboardResponse> OnLoaded;
        public event Action<string> OnError;

        public async Task<RECONSeasonLeaderboardResponse> LoadAsync(string category, string season)
        {
            if (IsLoading) throw new InvalidOperationException("A leaderboard request is already running.");
            if (AuthenticationService.Instance == null || !AuthenticationService.Instance.IsSignedIn)
                throw new InvalidOperationException("Sign in before loading leaderboards.");
            if (category != "solo" && category != "duo" && category != "squad")
                throw new ArgumentException("Unsupported leaderboard category.", nameof(category));
            if (string.IsNullOrWhiteSpace(season) || season.Length != 7 || season[4] != '-')
                throw new ArgumentException("Season must use UTC YYYY-MM format.", nameof(season));

            IsLoading = true;
            try
            {
                var args = new Dictionary<string, object>
                {
                    { "category", category },
                    { "season", season }
                };
                var board = await CloudCodeService.Instance.CallModuleEndpointAsync<RECONSeasonLeaderboardResponse>(
                    moduleName, endpointName, args);
                if (board == null || board.entries == null || board.entries.Count > 100 ||
                    board.category != category || board.season != season ||
                    string.IsNullOrWhiteSpace(board.environmentId))
                    throw new InvalidOperationException("Leaderboard response did not match the requested board.");
                OnLoaded?.Invoke(board);
                return board;
            }
            catch (Exception exception)
            {
                OnError?.Invoke(exception.Message);
                throw;
            }
            finally { IsLoading = false; }
        }
    }
}
