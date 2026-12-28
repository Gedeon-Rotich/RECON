using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Apis.Matchmaker;
using Unity.Services.Matchmaker.Model;
using IExecutionContext = Unity.Services.CloudCode.Core.IExecutionContext;

namespace RECON.EdgegapAllocator;

public sealed class ModuleConfig : ICloudCodeSetup
{
    public void Setup(ICloudCodeConfig config)
    {
        config.Dependencies.AddSingleton(GameApiClient.Create());
        config.Dependencies.AddSingleton<IHttpClientFactory, HttpClientFactory>();
    }
}

public sealed class HttpClientFactory : IHttpClientFactory
{
    public HttpClient Create(string token)
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", token);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }

}

public interface IHttpClientFactory
{
    HttpClient Create(string token);
}

public sealed class RECONEdgegapAllocator(
    IGameApiClient gameApiClient,
    IHttpClientFactory httpFactory,
    ILogger<RECONEdgegapAllocator> logger) : IMatchmakerAllocator
{
    private const string EdgegapBaseUrl = "https://api.edgegap.com";
    private const string TokenSecretName = "EDGEGAP_API_TOKEN";
    private const string ApplicationSecretName = "RECON_EDGEGAP_APPLICATION";
    private const string VersionSecretName = "RECON_EDGEGAP_VERSION";
    private const string PortSecretName = "RECON_EDGEGAP_PORT_NAME";
    private const string JournalUrlSecretName = "RECON_EDGEGAP_JOURNAL_API_URL";
    private const string JournalTokenSecretName = "RECON_EDGEGAP_JOURNAL_API_TOKEN";
    private const int MaxPlayers = 100;

    [CloudCodeFunction("Matchmaker_AllocateServer")]
    public async Task<AllocateResponse> Allocate(IExecutionContext context, AllocateRequest request)
    {
        if (request?.MatchmakingResults?.MatchProperties == null ||
            string.IsNullOrWhiteSpace(request.MatchId))
            return new AllocateResponse(AllocateStatus.Error) { Message = "Matchmaker did not provide a valid match ID and match properties." };

        Uri? journalUri = null;
        string? journalToken = null;
        string? rosterHash = null;
        try
        {
            var token = await ReadSecret(context, TokenSecretName);
            var app = await ReadSecret(context, ApplicationSecretName);
            var version = await ReadSecret(context, VersionSecretName);
            var portName = await ReadSecret(context, PortSecretName);
            var journalUrl = await ReadSecret(context, JournalUrlSecretName);
            journalToken = await ReadSecret(context, JournalTokenSecretName);

            if (!Uri.TryCreate(journalUrl, UriKind.Absolute, out journalUri) ||
                journalUri.Scheme != Uri.UriSchemeHttps)
                return new AllocateResponse(AllocateStatus.Error) { Message = "The trusted allocation journal URL must use HTTPS." };

            if (!TryExtractPublicPlayerIps(request.MatchmakingResults.MatchProperties, out var playerIps, out var rosterError))
                return new AllocateResponse(AllocateStatus.Error) { Message = rosterError };

            var canonicalRoster = string.Join("\n", playerIps.Select(ip => ip.ToString()).OrderBy(ip => ip, StringComparer.Ordinal));
            rosterHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRoster))).ToLowerInvariant();
            var journal = await CallJournalAsync(journalUri, journalToken, "begin",
                new { matchId = request.MatchId, rosterHash });

            if (journal.Status == "created" && !string.IsNullOrWhiteSpace(journal.RequestId))
            {
                logger.LogInformation("Reusing journaled Edgegap request for match {MatchId}", request.MatchId);
                return CreatedResponse(journal.RequestId, request.MatchId, portName);
            }
            if (journal.Status != "creating" || !journal.Started)
                return new AllocateResponse(AllocateStatus.Error)
                {
                    Message = "A previous Edgegap allocation attempt exists in state '" + journal.Status +
                        "'. No second deployment was created; operator reconciliation is required."
                };

            var users = playerIps.Select(ip => new
            {
                user_type = "ip_address",
                user_data = new { ip_address = ip.ToString() }
            }).ToArray();

            var body = new
            {
                application = app,
                version,
                users,
                environment_variables = new[]
                {
                    new { key = "MATCH_ID", value = request.MatchId, is_hidden = false },
                    new { key = "RECON_MATCHMAKER_PROVIDER", value = "unity-cloud-code", is_hidden = false }
                },
                tags = new[] { "recon", "recon-" + SafeTag(request.MatchId) }
            };

            using var client = httpFactory.Create(token);
            try
            {
                using var response = await client.PostAsync(
                    EdgegapBaseUrl + "/v2/deployments",
                    new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
                var responseText = await response.Content.ReadAsStringAsync();

                if ((int)response.StatusCode != 202)
                {
                    if ((int)response.StatusCode is >= 400 and < 500)
                    {
                        await CallJournalAsync(journalUri, journalToken, "reject",
                            new { matchId = request.MatchId, rosterHash });
                        logger.LogError("Edgegap rejected allocation for match {MatchId}; HTTP {StatusCode}",
                            request.MatchId, (int)response.StatusCode);
                        return new AllocateResponse(AllocateStatus.Error)
                        {
                            Message = "Edgegap rejected the allocation request (HTTP " + (int)response.StatusCode + ")."
                        };
                    }

                    await CallJournalAsync(journalUri, journalToken, "uncertain",
                        new { matchId = request.MatchId, rosterHash });
                    return new AllocateResponse(AllocateStatus.Error)
                    {
                        Message = "Edgegap returned an ambiguous server error. The allocation is quarantined for operator reconciliation; no automatic retry will occur."
                    };
                }

                using var document = JsonDocument.Parse(responseText);
                if (!document.RootElement.TryGetProperty("request_id", out var idElement) ||
                    string.IsNullOrWhiteSpace(idElement.GetString()))
                {
                    await CallJournalAsync(journalUri, journalToken, "uncertain",
                        new { matchId = request.MatchId, rosterHash });
                    return new AllocateResponse(AllocateStatus.Error)
                    {
                        Message = "Edgegap accepted the request without a usable request ID. The allocation is quarantined for operator reconciliation."
                    };
                }

                var requestId = idElement.GetString()!;
                var completed = await CallJournalAsync(journalUri, journalToken, "complete",
                    new { matchId = request.MatchId, rosterHash, providerRequestId = requestId });
                if (completed.Status != "created" || completed.RequestId != requestId)
                    throw new InvalidOperationException("The Edgegap request ID could not be durably committed to the allocation journal.");
                logger.LogInformation("Edgegap deployment request journaled for match {MatchId}", request.MatchId);
                return CreatedResponse(requestId, request.MatchId, portName);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Edgegap create outcome is ambiguous for match {MatchId}", request.MatchId);
                try
                {
                    await CallJournalAsync(journalUri, journalToken, "uncertain",
                        new { matchId = request.MatchId, rosterHash });
                }
                catch (Exception journalException)
                {
                    logger.LogError(journalException, "Could not mark Edgegap allocation uncertain for match {MatchId}; its creating journal row still blocks duplicates.", request.MatchId);
                }
                return new AllocateResponse(AllocateStatus.Error)
                {
                    Message = "The Edgegap create outcome is ambiguous. The durable journal blocks duplicate deployment; operator reconciliation is required."
                };
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "RECON Edgegap allocation stopped before safe completion for match {MatchId}", request.MatchId);
            if (journalUri != null && !string.IsNullOrWhiteSpace(journalToken) &&
                !string.IsNullOrWhiteSpace(rosterHash))
            {
                try
                {
                    await CallJournalAsync(journalUri, journalToken, "uncertain",
                        new { matchId = request.MatchId, rosterHash });
                }
                catch (Exception journalException)
                {
                    logger.LogError(journalException, "Allocation journal remains unchanged; duplicate creation is not attempted.");
                }
            }
            return new AllocateResponse(AllocateStatus.Error)
            {
                Message = "The allocation could not be safely completed. No automatic duplicate deployment will be attempted."
            };
        }
    }

    [CloudCodeFunction("Matchmaker_PollAllocation")]
    public async Task<PollResponse> Poll(IExecutionContext context, PollRequest request)
    {
        if (request?.AllocationData == null ||
            !request.AllocationData.TryGetValue("requestId", out var requestIdValue) ||
            !request.AllocationData.TryGetValue("portName", out var portNameValue))
            return new PollResponse(PollStatus.Error) { Message = "Allocation data is incomplete." };

        var requestId = requestIdValue?.ToString();
        var portName = portNameValue?.ToString();
        if (string.IsNullOrWhiteSpace(requestId) || string.IsNullOrWhiteSpace(portName) ||
            requestId.Length > 128 || requestId.Any(char.IsControl))
            return new PollResponse(PollStatus.Error) { Message = "Allocation request identifier is invalid." };

        try
        {
            var token = await ReadSecret(context, TokenSecretName);
            using var client = httpFactory.Create(token);
            using var response = await client.GetAsync(EdgegapBaseUrl + "/v1/status/" + Uri.EscapeDataString(requestId));
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Edgegap status returned HTTP {StatusCode} for request {RequestId}", (int)response.StatusCode, requestId);
                return response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500
                    ? new PollResponse(PollStatus.Pending)
                    : new PollResponse(PollStatus.Error) { Message = "Edgegap could not retrieve the deployment status." };
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;
            var state = root.TryGetProperty("current_status", out var stateValue) ? stateValue.GetString() : null;

            if (string.Equals(state, "Ready", StringComparison.OrdinalIgnoreCase))
            {
                if (!root.TryGetProperty("public_ip", out var ipValue) ||
                    !IPAddress.TryParse(ipValue.GetString(), out var ip) ||
                    ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                    return new PollResponse(PollStatus.Error) { Message = "Ready deployment has no valid IPv4 public endpoint." };

                if (!root.TryGetProperty("ports", out var ports) ||
                    !ports.TryGetProperty(portName, out var port) ||
                    !port.TryGetProperty("external", out var externalPort) ||
                    !externalPort.TryGetInt32(out var portNumber) ||
                    portNumber is < 1 or > 65535)
                    return new PollResponse(PollStatus.Error) { Message = "Ready deployment is missing the configured external UDP port mapping." };

                return new PollResponse(PollStatus.Allocated)
                {
                    AssignmentData = AssignmentData.IpPort(ip.ToString(), portNumber)
                };
            }

            if (string.Equals(state, "Error", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "Terminated", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "Terminating", StringComparison.OrdinalIgnoreCase))
                return new PollResponse(PollStatus.Error) { Message = "Edgegap deployment entered a terminal failure state." };

            return new PollResponse(PollStatus.Pending);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Transient Edgegap polling failure for request {RequestId}", requestId);
            return new PollResponse(PollStatus.Pending);
        }
    }

    private static AllocateResponse CreatedResponse(string requestId, string matchId, string portName) =>
        new(AllocateStatus.Created)
        {
            AllocationData = new Dictionary<string, object>
            {
                ["requestId"] = requestId,
                ["matchId"] = matchId,
                ["portName"] = portName
            }
        };

    private static async Task<JournalResult> CallJournalAsync(Uri baseUri, string token, string action, object payload)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var url = new Uri(baseUri, "/v1/edgegap/allocations/" + action);
        using var response = await client.PostAsync(url,
            new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
        var content = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(content);
        var root = document.RootElement;
        var status = root.TryGetProperty("status", out var state) ? state.GetString() ?? "unknown" : "unknown";
        var requestId = root.TryGetProperty("requestId", out var id) ? id.GetString() : null;
        var started = root.TryGetProperty("started", out var began) && began.ValueKind == JsonValueKind.True;
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.Conflict)
            throw new InvalidOperationException("Trusted allocation journal rejected the " + action +
                " transition (HTTP " + (int)response.StatusCode + ", state " + status + ").");
        return new JournalResult(status, requestId, started);
    }

    private sealed record JournalResult(string Status, string? RequestId, bool Started);

    private async Task<string> ReadSecret(IExecutionContext context, string name)
    {
        var secret = await gameApiClient.SecretManager.GetSecret(context, name);
        if (string.IsNullOrWhiteSpace(secret?.Value))
            throw new InvalidOperationException("Required Unity Secret Manager value is empty: " + name);
        return secret.Value;
    }

    private static bool TryExtractPublicPlayerIps(
        Dictionary<string, object> properties,
        out List<IPAddress> playerIps,
        out string error)
    {
        playerIps = new List<IPAddress>();
        error = "Matchmaker did not provide a complete player placement roster.";

        if (!properties.TryGetValue("Players", out var playersObject) || playersObject == null)
            return false;

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(playersObject));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            return false;

        var players = document.RootElement;
        if (players.GetArrayLength() == 0)
        {
            error = "Matchmaker returned an empty player roster; allocation is refused.";
            return false;
        }
        if (players.GetArrayLength() > MaxPlayers)
        {
            error = "Match roster exceeds the configured 100-player limit.";
            return false;
        }

        var index = 0;
        foreach (var player in players.EnumerateArray())
        {
            index++;
            if (player.ValueKind != JsonValueKind.Object ||
                (!player.TryGetProperty("CustomData", out var custom) &&
                 !player.TryGetProperty("customData", out custom)) ||
                custom.ValueKind != JsonValueKind.Object ||
                !custom.TryGetProperty("player_ip", out var ipElement) ||
                ipElement.ValueKind != JsonValueKind.String)
            {
                error = "Player " + index + " has no valid consented player_ip placement hint; the complete roster is required.";
                playerIps.Clear();
                return false;
            }

            var value = ipElement.GetString();
            if (!IPAddress.TryParse(value, out var ip) ||
                ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
                !IsPublicIpv4(ip))
            {
                error = "Player " + index + " has an invalid or non-public IPv4 placement hint; allocation is refused.";
                playerIps.Clear();
                return false;
            }

            // Keep one placement entry per player. Multiple players can legitimately share
            // one public NAT address; deduplicating IPs would shrink the Edgegap user roster.
            playerIps.Add(ip);
        }

        error = string.Empty;
        return true;
    }

    private static bool IsPublicIpv4(IPAddress address)
    {
        var b = address.GetAddressBytes();
        if (b.Length != 4)
            return false;

        // Reject non-global, private, loopback, link-local, shared, documentation,
        // benchmarking, multicast and reserved IPv4 ranges.
        return !(
            b[0] == 0 ||
            b[0] == 10 ||
            b[0] == 127 ||
            (b[0] == 100 && b[1] >= 64 && b[1] <= 127) ||
            (b[0] == 169 && b[1] == 254) ||
            (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
            (b[0] == 192 && b[1] == 0 && b[2] == 0) ||
            (b[0] == 192 && b[1] == 0 && b[2] == 2) ||
            (b[0] == 192 && b[1] == 88 && b[2] == 99) ||
            (b[0] == 192 && b[1] == 168) ||
            (b[0] == 198 && (b[1] == 18 || b[1] == 19)) ||
            (b[0] == 198 && b[1] == 51 && b[2] == 100) ||
            (b[0] == 203 && b[1] == 0 && b[2] == 113) ||
            b[0] >= 224
        );
    }

    private static string SafeTag(string value) =>
        new(value.Where(char.IsLetterOrDigit).Take(14).ToArray());
}
