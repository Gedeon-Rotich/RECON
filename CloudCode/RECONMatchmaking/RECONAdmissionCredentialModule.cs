using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Apis.Extensions;
using Unity.Services.CloudCode.Core;

namespace RECONAdmission
{
    public sealed class RECONAdmissionCredentialModule
    {
        private const string SigningSecretName = "RECON_ADMISSION_HMAC_SECRET";
        private const long CredentialLifetimeSeconds = 300;
        private const string MatchmakerResultsBaseUrl = "https://matchmaker.services.api.unity.com/v2/projects/";

        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };

        [CloudCodeFunction("ClaimAdmissionCredential")]
        public async Task<RECONAdmissionCredentialResponse> ClaimAdmissionCredential(
            IExecutionContext context, IGameApiClient gameApiClient, string matchId)
        {
            if (string.IsNullOrWhiteSpace(context.PlayerId))
                throw new Exception("An authenticated Unity player is required.");
            if (string.IsNullOrWhiteSpace(context.ProjectId) ||
                string.IsNullOrWhiteSpace(context.EnvironmentId) ||
                string.IsNullOrWhiteSpace(context.ServiceToken))
                throw new Exception("Cloud Code service context is unavailable.");
            if (!IsSafeMatchId(matchId))
                throw new Exception("A valid assigned Matchmaker match ID is required.");

            var secret = await gameApiClient.SecretManager.GetSecret(context, SigningSecretName);
            if (secret == null || string.IsNullOrWhiteSpace(secret.Value) ||
                Encoding.UTF8.GetByteCount(secret.Value) < 32)
                throw new Exception("RECON admission credential signing is not configured.");

            string url = MatchmakerResultsBaseUrl + Uri.EscapeDataString(context.ProjectId) +
                "/matches/" + Uri.EscapeDataString(matchId) + "/matchmaking-results";

            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.ServiceToken);
                using (var response = await Http.SendAsync(request))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new Exception("The assigned Matchmaker result could not be verified. Please retry.");

                    string json = await response.Content.ReadAsStringAsync();
                    using (var document = JsonDocument.Parse(json))
                    {
                        var root = document.RootElement;
                        if (!root.TryGetProperty("matchId", out var returnedMatchId) ||
                            !string.Equals(returnedMatchId.GetString(), matchId, StringComparison.Ordinal) ||
                            !root.TryGetProperty("environmentId", out var returnedEnvironmentId) ||
                            !string.Equals(returnedEnvironmentId.GetString(), context.EnvironmentId, StringComparison.Ordinal) ||
                            !root.TryGetProperty("matchProperties", out var properties) ||
                            !properties.TryGetProperty("players", out var players) ||
                            players.ValueKind != JsonValueKind.Array)
                            throw new Exception("Matchmaker returned an invalid result for this match.");

                        int matches = 0;
                        foreach (var player in players.EnumerateArray())
                        {
                            if (player.TryGetProperty("id", out var id) &&
                                string.Equals(id.GetString(), context.PlayerId, StringComparison.Ordinal))
                                matches++;
                        }
                        if (matches != 1)
                            throw new Exception("The authenticated player is not uniquely assigned to this match.");
                    }
                }
            }

            // Resolve the live generation at credential issuance; reconnects repeat this lookup.
            var liveAssignment = await FetchActiveAssignmentAsync(context, gameApiClient, matchId);
            long expiry = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + CredentialLifetimeSeconds;
            string payload = "recon-admission-v2|" + matchId + "|" +
                liveAssignment.generation.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
                context.PlayerId + "|" + expiry.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byte[] signature;
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret.Value)))
                signature = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));

            string encodedSignature = Convert.ToBase64String(signature).TrimEnd('=')
                .Replace('+', '-').Replace('/', '_');
            string credential = "v2." + expiry.ToString(
                System.Globalization.CultureInfo.InvariantCulture) + "." + encodedSignature;

            // Never log the signing secret or the credential itself.
            return new RECONAdmissionCredentialResponse
            {
                version = 2,
                matchId = matchId,
                playerId = context.PlayerId,
                generation = liveAssignment.generation,
                ip = liveAssignment.ip,
                port = liveAssignment.port,
                expiresAtUnixSeconds = expiry,
                credential = credential
            };
        }

        private static async Task<RECONMatchRecoveryAssignmentResponse> FetchActiveAssignmentAsync(
            IExecutionContext context, IGameApiClient gameApiClient, string matchId)
        {
            var tokenSecret = await gameApiClient.SecretManager.GetSecret(context, "RECON_RECOVERY_LOOKUP_API_TOKEN");
            var baseUrlSecret = await gameApiClient.SecretManager.GetSecret(context, "RECON_CHECKPOINT_API_URL");
            string token = tokenSecret == null ? null : tokenSecret.Value;
            string baseUrl = baseUrlSecret == null ? null : baseUrlSecret.Value;
            if (string.IsNullOrWhiteSpace(token) || Encoding.UTF8.GetByteCount(token) < 32 ||
                !Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) || baseUri.Scheme != Uri.UriSchemeHttps)
                throw new Exception("Read-only live-match lookup is not configured in Cloud Code Secret Manager.");
            string url = baseUri.AbsoluteUri.TrimEnd('/') + "/v1/matches/" + Uri.EscapeDataString(matchId) +
                "/recovery-assignment?environmentId=" + Uri.EscapeDataString(context.EnvironmentId);
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using (var response = await Http.SendAsync(request))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new Exception("The live match assignment is unavailable; retry after the server is healthy.");
                    string json = await response.Content.ReadAsStringAsync();
                    var assignment = JsonSerializer.Deserialize<RECONMatchRecoveryAssignmentResponse>(json,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (assignment == null || assignment.matchId != matchId ||
                        assignment.environmentId != context.EnvironmentId || assignment.status != "active" ||
                        assignment.generation < 1 || assignment.port < 1 || assignment.port > 65535 ||
                        !IPAddress.TryParse(assignment.ip, out var ip) ||
                        ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                        throw new Exception("The coordinator did not return a valid active server generation.");
                    return assignment;
                }
            }
        }
        [CloudCodeFunction("GetMatchRecoveryAssignment")]
        public async Task<RECONMatchRecoveryAssignmentResponse> GetMatchRecoveryAssignment(
            IExecutionContext context, IGameApiClient gameApiClient, string matchId)
        {
            if (string.IsNullOrWhiteSpace(context.PlayerId) ||
                string.IsNullOrWhiteSpace(context.ProjectId) ||
                string.IsNullOrWhiteSpace(context.EnvironmentId) ||
                string.IsNullOrWhiteSpace(context.ServiceToken))
                throw new Exception("An authenticated Unity player and service context are required.");
            if (!IsSafeMatchId(matchId))
                throw new Exception("A valid match ID is required.");

            // Verify the caller belongs to this exact Matchmaker match before exposing
            // any replacement endpoint. The caller cannot provide a player ID.
            string resultsUrl = MatchmakerResultsBaseUrl + Uri.EscapeDataString(context.ProjectId) +
                "/matches/" + Uri.EscapeDataString(matchId) + "/matchmaking-results";
            using (var request = new HttpRequestMessage(HttpMethod.Get, resultsUrl))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.ServiceToken);
                using (var response = await Http.SendAsync(request))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new Exception("The Matchmaker roster could not be verified for recovery.");
                    string json = await response.Content.ReadAsStringAsync();
                    using (var document = JsonDocument.Parse(json))
                    {
                        var root = document.RootElement;
                        if (!root.TryGetProperty("matchId", out var returnedMatchId) ||
                            !string.Equals(returnedMatchId.GetString(), matchId, StringComparison.Ordinal) ||
                            !root.TryGetProperty("environmentId", out var returnedEnvironmentId) ||
                            !string.Equals(returnedEnvironmentId.GetString(), context.EnvironmentId, StringComparison.Ordinal) ||
                            !root.TryGetProperty("matchProperties", out var properties) ||
                            !properties.TryGetProperty("players", out var players) ||
                            players.ValueKind != JsonValueKind.Array)
                            throw new Exception("Matchmaker returned an invalid recovery roster.");

                        int callerMatches = 0;
                        foreach (var player in players.EnumerateArray())
                            if (player.TryGetProperty("id", out var id) &&
                                string.Equals(id.GetString(), context.PlayerId, StringComparison.Ordinal))
                                callerMatches++;
                        if (callerMatches != 1)
                            throw new Exception("The authenticated player is not uniquely assigned to this match.");
                    }
                }
            }

            var secret = await gameApiClient.SecretManager.GetSecret(context, "RECON_RECOVERY_LOOKUP_API_TOKEN");
            if (secret == null || string.IsNullOrWhiteSpace(secret.Value))
                throw new Exception("Read-only match recovery lookup access is not configured.");

            var baseUrlSecret = await gameApiClient.SecretManager.GetSecret(context, "RECON_CHECKPOINT_API_URL");
            string baseUrl = baseUrlSecret == null ? null : baseUrlSecret.Value;
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
                baseUri.Scheme != Uri.UriSchemeHttps)
                throw new Exception("The match recovery service URL is not configured in Secret Manager.");

            string recoveryUrl = baseUri.AbsoluteUri.TrimEnd('/') + "/v1/matches/" +
                Uri.EscapeDataString(matchId) + "/recovery-assignment?environmentId=" +
                Uri.EscapeDataString(context.EnvironmentId);
            using (var request = new HttpRequestMessage(HttpMethod.Get, recoveryUrl))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret.Value);
                using (var response = await Http.SendAsync(request))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new Exception("The match recovery service is temporarily unavailable.");
                    string json = await response.Content.ReadAsStringAsync();
                    var assignment = JsonSerializer.Deserialize<RECONMatchRecoveryAssignmentResponse>(json,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (assignment == null ||
                        !string.Equals(assignment.matchId, matchId, StringComparison.Ordinal) ||
                        !string.Equals(assignment.environmentId, context.EnvironmentId, StringComparison.Ordinal))
                        throw new Exception("The recovery service returned an assignment for another match.");
                    if (assignment.status != "recovering" && assignment.status != "ready" &&
                        assignment.status != "active" && assignment.status != "closed")
                        throw new Exception("The recovery service returned an unknown match state.");
                    if ((assignment.status == "ready" || assignment.status == "active") &&
                        (assignment.generation < 1 || assignment.port < 1 || assignment.port > 65535 ||
                         !IPAddress.TryParse(assignment.ip, out var ip) ||
                         ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork))
                        throw new Exception("The recovery service returned an invalid replacement endpoint.");
                    return assignment;
                }
            }
        }


        [CloudCodeFunction("GetMyMatchHistory")]
        public async Task<RECONPlayerMatchHistoryResponse> GetMyMatchHistory(
            IExecutionContext context, IGameApiClient gameApiClient)
        {
            // Never accept a player ID from the client: use the authenticated context only.
            if (string.IsNullOrWhiteSpace(context.PlayerId) || !IsSafePlayerId(context.PlayerId) ||
                string.IsNullOrWhiteSpace(context.EnvironmentId))
                throw new Exception("An authenticated Unity player and environment are required.");

            var tokenSecret = await gameApiClient.SecretManager.GetSecret(context, "RECON_RECOVERY_LOOKUP_API_TOKEN");
            var baseUrlSecret = await gameApiClient.SecretManager.GetSecret(context, "RECON_CHECKPOINT_API_URL");
            string token = tokenSecret == null ? null : tokenSecret.Value;
            string baseUrl = baseUrlSecret == null ? null : baseUrlSecret.Value;
            if (string.IsNullOrWhiteSpace(token) || Encoding.UTF8.GetByteCount(token) < 32 ||
                !Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
                baseUri.Scheme != Uri.UriSchemeHttps)
                throw new Exception("Player match history is not configured in Cloud Code Secret Manager.");

            string url = baseUri.AbsoluteUri.TrimEnd('/') + "/v1/players/" +
                Uri.EscapeDataString(context.PlayerId) + "/matches?environmentId=" +
                Uri.EscapeDataString(context.EnvironmentId) + "&limit=20&offset=0";
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using (var response = await Http.SendAsync(request))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new Exception("Player match history is temporarily unavailable. Please try again.");
                    string json = await response.Content.ReadAsStringAsync();
                    var history = JsonSerializer.Deserialize<RECONPlayerMatchHistoryResponse>(json,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (history == null || history.playerId != context.PlayerId ||
                        history.matches == null || history.matches.Count > 20)
                        throw new Exception("The match history service returned an invalid player history.");
                    return history;
                }
            }
        }


        [CloudCodeFunction("GetSeasonLeaderboard")]
        public async Task<RECONSeasonLeaderboardResponse> GetSeasonLeaderboard(
            IExecutionContext context, IGameApiClient gameApiClient, string category, string season)
        {
            if (string.IsNullOrWhiteSpace(context.PlayerId) || string.IsNullOrWhiteSpace(context.EnvironmentId))
                throw new Exception("An authenticated Unity player and environment are required.");
            category = (category ?? string.Empty).Trim().ToLowerInvariant();
            if (category != "solo" && category != "duo" && category != "squad")
                throw new Exception("Choose Solo, Duo or Squad.");
            season = (season ?? string.Empty).Trim();
            if (season.Length != 7 || season[4] != '-' ||
                !int.TryParse(season.Substring(0, 4), out var year) ||
                !int.TryParse(season.Substring(5, 2), out var month) ||
                year < 2026 || month < 1 || month > 12 ||
                season != year.ToString("D4") + "-" + month.ToString("D2"))
                throw new Exception("Season must use UTC YYYY-MM format.");

            var tokenSecret = await gameApiClient.SecretManager.GetSecret(context, "RECON_RECOVERY_LOOKUP_API_TOKEN");
            var baseUrlSecret = await gameApiClient.SecretManager.GetSecret(context, "RECON_CHECKPOINT_API_URL");
            string token = tokenSecret == null ? null : tokenSecret.Value;
            string baseUrl = baseUrlSecret == null ? null : baseUrlSecret.Value;
            if (string.IsNullOrWhiteSpace(token) || Encoding.UTF8.GetByteCount(token) < 32 ||
                !Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
                baseUri.Scheme != Uri.UriSchemeHttps)
                throw new Exception("Season leaderboard access is not configured in Cloud Code Secret Manager.");

            string url = baseUri.AbsoluteUri.TrimEnd('/') + "/v1/leaderboards/" +
                Uri.EscapeDataString(category) + "?environmentId=" +
                Uri.EscapeDataString(context.EnvironmentId) + "&season=" + Uri.EscapeDataString(season);
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using (var response = await Http.SendAsync(request))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new Exception("Season leaderboard is temporarily unavailable. Please try again.");
                    string json = await response.Content.ReadAsStringAsync();
                    var board = JsonSerializer.Deserialize<RECONSeasonLeaderboardResponse>(json,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (board == null || board.entries == null || board.entries.Count > 100 ||
                        board.category != category || board.environmentId != context.EnvironmentId ||
                        board.season != season)
                        throw new Exception("Leaderboard service returned an invalid or mismatched board.");
                    return board;
                }
            }
        }

        private static bool IsSafePlayerId(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 64) return false;
            foreach (char c in value)
                if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            return true;
        }

        private static bool IsSafeMatchId(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 50) return false;
            foreach (char c in value)
                if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            return true;
        }
    }



    public sealed class RECONSeasonLeaderboardResponse
    {
        public string category { get; set; }
        public string environmentId { get; set; }
        public string season { get; set; }
        public string rankingPolicy { get; set; }
        public List<RECONSeasonLeaderboardEntry> entries { get; set; }
    }

    public sealed class RECONSeasonLeaderboardEntry
    {
        public int rank { get; set; }
        public string playerId { get; set; }
        public string displayName { get; set; }
        public int matchesPlayed { get; set; }
        public int victories { get; set; }
        public int topFive { get; set; }
        public int totalKills { get; set; }
        public double averagePlacement { get; set; }
        public double damageDealt { get; set; }
    }

    public sealed class RECONPlayerMatchHistoryResponse
    {
        public string playerId { get; set; }
        public List<RECONPlayerMatchHistoryEntry> matches { get; set; }
        public int limit { get; set; }
        public int offset { get; set; }
    }

    public sealed class RECONPlayerMatchHistoryEntry
    {
        public string matchId { get; set; }
        public string environmentId { get; set; }
        public int matchSequence { get; set; }
        public string winnerPlayerId { get; set; }
        public int alivePlayers { get; set; }
        public int participantsAtStart { get; set; }
        public int squadId { get; set; }
        public int kills { get; set; }
        public double damageDealt { get; set; }
        public double damageReceived { get; set; }
        public int eliminationSequence { get; set; }
        public bool wasEliminated { get; set; }
        public bool wasConnected { get; set; }
        public bool isWinner { get; set; }
        public int placement { get; set; }
        public long completedAtUnixSeconds { get; set; }
    }

    public sealed class RECONMatchRecoveryAssignmentResponse
    {
        public string matchId { get; set; }
        public string environmentId { get; set; }
        public string status { get; set; }
        public int generation { get; set; }
        public string ip { get; set; }
        public int port { get; set; }
        public long updatedAtUnixSeconds { get; set; }
    }

    public sealed class RECONAdmissionCredentialResponse
    {
        public int version { get; set; }
        public string matchId { get; set; }
        public string playerId { get; set; }
        public int generation { get; set; }
        public string ip { get; set; }
        public int port { get; set; }
        public long expiresAtUnixSeconds { get; set; }
        public string credential { get; set; }
    }

    public sealed class RECONAdmissionModuleConfig : ICloudCodeSetup
    {
        public void Setup(ICloudCodeConfig config)
        {
            config.AddGameApiClient();
        }
    }
}
