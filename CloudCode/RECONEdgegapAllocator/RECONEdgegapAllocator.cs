using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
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

    HttpClient IHttpClientFactory.CreateClient(string name) =>
        throw new NotSupportedException("Use Create(token) so the Edgegap token remains request-scoped.");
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
    private const int MaxPlayers = 100;

    [CloudCodeFunction("Matchmaker_AllocateServer")]
    public async Task<AllocateResponse> Allocate(IExecutionContext context, AllocateRequest request)
    {
        if (request?.MatchmakingResults?.MatchProperties == null ||
            string.IsNullOrWhiteSpace(request.MatchId))
            return new AllocateResponse(AllocateStatus.Error) { Message = "Matchmaker did not provide a valid match ID and match properties." };

        try
        {
            var token = await ReadSecret(context, TokenSecretName);
            var app = await ReadSecret(context, ApplicationSecretName);
            var version = await ReadSecret(context, VersionSecretName);
            var portName = await ReadSecret(context, PortSecretName);

            var playerIps = ExtractPublicPlayerIps(request.MatchmakingResults.MatchProperties);
            if (playerIps.Count == 0)
                return new AllocateResponse(AllocateStatus.Error)
                {
                    Message = "No valid public player_ip placement hints were present. Allocation is stopped rather than deploying to a fabricated location."
                };

            if (playerIps.Count > MaxPlayers)
                return new AllocateResponse(AllocateStatus.Error) { Message = "Match roster exceeds the configured 100-player limit." };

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
                tags = new[] { "recon", "match-" + SafeTag(request.MatchId) }
            };

            using var client = httpFactory.Create(token);
            using var response = await client.PostAsync(
                EdgegapBaseUrl + "/v2/deployments",
                new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
            var responseText = await response.Content.ReadAsStringAsync();

            if ((int)response.StatusCode != 202)
            {
                logger.LogError("Edgegap allocation rejected for match {MatchId}; HTTP {StatusCode}", request.MatchId, (int)response.StatusCode);
                return new AllocateResponse(AllocateStatus.Error)
                {
                    Message = "Edgegap rejected the allocation request (HTTP " + (int)response.StatusCode + ")."
                };
            }

            using var document = JsonDocument.Parse(responseText);
            if (!document.RootElement.TryGetProperty("request_id", out var idElement) ||
                string.IsNullOrWhiteSpace(idElement.GetString()))
                return new AllocateResponse(AllocateStatus.Error) { Message = "Edgegap accepted the request but returned no deployment request ID; operator reconciliation is required." };

            var requestId = idElement.GetString()!;
            logger.LogInformation("Edgegap deployment request {RequestId} created for match {MatchId}", requestId, request.MatchId);
            return new AllocateResponse(AllocateStatus.Created)
            {
                AllocationData = new Dictionary<string, object>
                {
                    ["requestId"] = requestId,
                    ["matchId"] = request.MatchId,
                    ["portName"] = portName
                }
            };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "RECON Edgegap allocation failed for match {MatchId}", request.MatchId);
            return new AllocateResponse(AllocateStatus.Error) { Message = "The hosting provider allocation request failed. Please retry matchmaking." };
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

    private async Task<string> ReadSecret(IExecutionContext context, string name)
    {
        var secret = await gameApiClient.SecretManager.GetSecret(context, name);
        if (string.IsNullOrWhiteSpace(secret?.Value))
            throw new InvalidOperationException("Required Unity Secret Manager value is empty: " + name);
        return secret.Value;
    }

    private static List<IPAddress> ExtractPublicPlayerIps(Dictionary<string, object> properties)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (!properties.TryGetValue("Players", out var playersObject) || playersObject == null)
            return new List<IPAddress>();

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(playersObject));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            return new List<IPAddress>();

        foreach (var player in document.RootElement.EnumerateArray())
        {
            if (!player.TryGetProperty("CustomData", out var custom) &&
                !player.TryGetProperty("customData", out custom))
                continue;
            if (custom.ValueKind != JsonValueKind.Object ||
                !custom.TryGetProperty("player_ip", out var ipElement) ||
                ipElement.ValueKind != JsonValueKind.String)
                continue;

            var value = ipElement.GetString();
            if (!IPAddress.TryParse(value, out var ip) ||
                ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
                IPAddress.IsLoopback(ip) || IsPrivateOrReserved(ip))
                continue;

            result.Add(ip.ToString());
        }

        return result.Select(IPAddress.Parse).ToList();
    }

    private static bool IsPrivateOrReserved(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 ||
               bytes[0] == 127 ||
               (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
               (bytes[0] == 192 && bytes[1] == 168) ||
               (bytes[0] == 169 && bytes[1] == 254) ||
               bytes[0] == 0 || bytes[0] >= 224;
    }

    private static string SafeTag(string value) =>
        new(value.Where(char.IsLetterOrDigit).Take(16).ToArray());
}
