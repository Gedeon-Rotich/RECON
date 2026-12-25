using System;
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

            long expiry = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + CredentialLifetimeSeconds;
            string payload = "recon-admission-v1|" + matchId + "|" + context.PlayerId + "|" +
                expiry.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byte[] signature;
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret.Value)))
                signature = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));

            string encodedSignature = Convert.ToBase64String(signature).TrimEnd('=')
                .Replace('+', '-').Replace('/', '_');
            string credential = "v1." + expiry.ToString(
                System.Globalization.CultureInfo.InvariantCulture) + "." + encodedSignature;

            // Never log the signing secret or the credential itself.
            return new RECONAdmissionCredentialResponse
            {
                version = 1,
                matchId = matchId,
                playerId = context.PlayerId,
                expiresAtUnixSeconds = expiry,
                credential = credential
            };
        }

        private static bool IsSafeMatchId(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 50) return false;
            foreach (char c in value)
                if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            return true;
        }
    }

    public sealed class RECONAdmissionCredentialResponse
    {
        public int version { get; set; }
        public string matchId { get; set; }
        public string playerId { get; set; }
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
