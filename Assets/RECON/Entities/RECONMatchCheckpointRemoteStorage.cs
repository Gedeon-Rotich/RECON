using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RECON.Entities
{
    /// <summary>
    /// HTTPS transport for an external durable checkpoint service.
    /// The service stores opaque signed envelopes and must atomically enforce monotonically
    /// increasing X-RECON-Checkpoint-Sequence values per match.
    /// </summary>
    public static class RECONMatchCheckpointRemoteStorage
    {
        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };

        public const string BaseUrlEnvironmentVariable = "RECON_CHECKPOINT_API_URL";
        public const string TokenEnvironmentVariable = "RECON_CHECKPOINT_API_TOKEN";
        private const int MaximumEnvelopeBytes = 10 * 1024 * 1024;

        public static bool HasAnyConfiguration =>
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(BaseUrlEnvironmentVariable)) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TokenEnvironmentVariable));

        public static bool IsConfigured =>
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(BaseUrlEnvironmentVariable)) &&
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TokenEnvironmentVariable));

        public static async Task<string> LoadEnvelopeAsync(string matchId, string environmentId,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            var endpoint = BuildEndpoint(matchId, environmentId);
            using (var request = CreateRequest(HttpMethod.Get, endpoint))
            using (var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false))
            {
                if (response.StatusCode == HttpStatusCode.NotFound) return null;
                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException("External checkpoint read failed (HTTP " +
                        (int)response.StatusCode + ").");
                if (response.Content.Headers.ContentLength.HasValue &&
                    response.Content.Headers.ContentLength.Value > MaximumEnvelopeBytes)
                    throw new InvalidOperationException("External checkpoint exceeds the configured size limit.");
                string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(body) ||
                    Encoding.UTF8.GetByteCount(body) > MaximumEnvelopeBytes)
                    throw new InvalidOperationException("External checkpoint response is empty or exceeds the configured size limit.");
                return body;
            }
        }

        public static async Task SaveEnvelopeAsync(string matchId, string environmentId,
            int sequence, string signedEnvelopeJson, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (sequence <= 0) throw new ArgumentOutOfRangeException(nameof(sequence));
            if (string.IsNullOrWhiteSpace(signedEnvelopeJson))
                throw new ArgumentException("Signed checkpoint envelope is empty.", nameof(signedEnvelopeJson));
            if (Encoding.UTF8.GetByteCount(signedEnvelopeJson) > MaximumEnvelopeBytes)
                throw new InvalidOperationException("Signed checkpoint exceeds the configured size limit.");

            var endpoint = BuildEndpoint(matchId, environmentId);
            using (var request = CreateRequest(HttpMethod.Put, endpoint))
            {
                request.Headers.Add("X-RECON-Checkpoint-Sequence", sequence.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
                request.Content = new StringContent(signedEnvelopeJson, Encoding.UTF8, "application/json");
                using (var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.Conflict ||
                        response.StatusCode == HttpStatusCode.PreconditionFailed)
                        throw new InvalidOperationException("External checkpoint rejected a stale or duplicate sequence.");
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("External checkpoint write failed (HTTP " +
                            (int)response.StatusCode + ").");
                }
            }
        }

        public static async Task DeleteAsync(string matchId, string environmentId,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            var endpoint = BuildEndpoint(matchId, environmentId);
            using (var request = CreateRequest(HttpMethod.Delete, endpoint))
            using (var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false))
            {
                if (response.StatusCode == HttpStatusCode.NotFound) return;
                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException("External checkpoint delete failed (HTTP " +
                        (int)response.StatusCode + ").");
            }
        }

        private static HttpRequestMessage CreateRequest(HttpMethod method, Uri endpoint)
        {
            string token = Environment.GetEnvironmentVariable(TokenEnvironmentVariable);
            if (string.IsNullOrWhiteSpace(token))
                throw new InvalidOperationException(TokenEnvironmentVariable + " is not configured.");
            var request = new HttpRequestMessage(method, endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            // Edgegap assigns the immutable deployment ID and external endpoint at runtime.
            // Local/test hosts may explicitly provide the equivalent RECON_* variables.
            string instanceId = Environment.GetEnvironmentVariable("RECON_SERVER_INSTANCE_ID");
            if (string.IsNullOrWhiteSpace(instanceId))
                instanceId = Environment.GetEnvironmentVariable("ARBITRIUM_REQUEST_ID");
            string generationText = Environment.GetEnvironmentVariable("RECON_SERVER_GENERATION");
            if (string.IsNullOrWhiteSpace(generationText))
                generationText = "1";
            if (string.IsNullOrWhiteSpace(instanceId) ||
                !int.TryParse(generationText, out int generation) || generation < 1)
                throw new InvalidOperationException("RECON_SERVER_INSTANCE_ID and a positive RECON_SERVER_GENERATION are required for remote checkpoint access.");
            request.Headers.Add("X-RECON-Server-Instance", instanceId.Trim());
            request.Headers.Add("X-RECON-Server-Generation", generation.ToString(
                System.Globalization.CultureInfo.InvariantCulture));
            return request;
        }

        private static Uri BuildEndpoint(string matchId, string environmentId)
        {
            if (string.IsNullOrWhiteSpace(matchId) || string.IsNullOrWhiteSpace(environmentId))
                throw new ArgumentException("Match and environment identity are required.");
            string baseUrl = Environment.GetEnvironmentVariable(BaseUrlEnvironmentVariable);
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
                baseUri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException(BaseUrlEnvironmentVariable +
                    " must be an absolute HTTPS URL.");

            string root = baseUri.AbsoluteUri.TrimEnd('/');
            string path = root + "/v1/matches/" + Uri.EscapeDataString(matchId) +
                "/checkpoint?environmentId=" + Uri.EscapeDataString(environmentId);
            return new Uri(path, UriKind.Absolute);
        }
    }
}
