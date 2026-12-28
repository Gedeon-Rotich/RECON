using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Unity.Entities;
using Unity.NetCode;
using Unity.Networking.Transport;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Loads authoritative Matchmaker team results before opening the dedicated-server UDP socket.
    /// All credentials are injected as server environment secrets; none are stored in the project.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup), OrderFirst = true)]
    public partial class RECONServerAdmissionBootstrapSystem : SystemBase
    {
        private Task<string> loadTask;
        private Task<string> remoteCheckpointLoadTask;
        private Task<string> cosmeticLoadoutTask;
        private bool cosmeticLoadoutsApplied;
        private string matchId;
        private string environmentId;
        private bool finished;

        protected override void OnCreate()
        {
            RequireForUpdate<NetworkStreamDriver>();
        }

        protected override void OnUpdate()
        {
            if (finished) return;

            if (!SystemAPI.TryGetSingletonEntity<RECONMatchAdmissionConfig>(out var admissionEntity))
                return; // Shared multiplayer SubScene has not finished loading yet.

            var config = EntityManager.GetComponentData<RECONMatchAdmissionConfig>(admissionEntity);
            if (!config.RequireAdmissionRoster)
            {
                FailClosed("RECONMatchAdmissionConfig.RequireAdmissionRoster must be enabled.");
                return;
            }

            if (loadTask == null)
            {
                try
                {
                    matchId = RequiredEnvironment("MATCH_ID");
                    string projectId = RequiredEnvironment("UNITY_PROJECT_ID");
                    environmentId = RequiredEnvironment("UNITY_ENVIRONMENT_ID");
                    string keyId = RequiredEnvironment("UNITY_SERVICE_ACCOUNT_KEY_ID");
                    string keySecret = RequiredEnvironment("UNITY_SERVICE_ACCOUNT_SECRET");
                    bool requireRecoveryCheckpoint = string.Equals(
                        Environment.GetEnvironmentVariable("RECON_EXPECT_CHECKPOINT"), "true",
                        StringComparison.OrdinalIgnoreCase);
                    if (requireRecoveryCheckpoint && !RECONMatchCheckpointRemoteStorage.IsConfigured)
                        throw new InvalidOperationException("Replacement server requires external checkpoint storage.");

                    string hmacSecret = RequiredEnvironment(RECONAdmissionCredentialVerifier.SecretEnvironmentVariable);
                    if (Encoding.UTF8.GetByteCount(hmacSecret) < 32)
                        throw new InvalidOperationException("RECON_ADMISSION_HMAC_SECRET must contain at least 32 UTF-8 bytes.");

                    if (RECONMatchCheckpointRemoteStorage.HasAnyConfiguration &&
                        !RECONMatchCheckpointRemoteStorage.IsConfigured)
                        throw new InvalidOperationException("Both RECON_CHECKPOINT_API_URL and RECON_CHECKPOINT_API_TOKEN must be configured together.");

                    if (RECONMatchCheckpointRemoteStorage.IsConfigured)
                    {
                        string instanceId = Environment.GetEnvironmentVariable("RECON_SERVER_INSTANCE_ID");
                        if (string.IsNullOrWhiteSpace(instanceId))
                            instanceId = RequiredEnvironment("ARBITRIUM_REQUEST_ID");
                        if (instanceId.Length > 128)
                            throw new InvalidOperationException("RECON_SERVER_INSTANCE_ID is too long.");
                        foreach (char c in instanceId)
                            if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.'))
                                throw new InvalidOperationException("RECON_SERVER_INSTANCE_ID contains unsupported characters.");
                        string generationText = Environment.GetEnvironmentVariable("RECON_SERVER_GENERATION");
                        if (string.IsNullOrWhiteSpace(generationText))
                            generationText = "1";
                        if (!int.TryParse(generationText, out int generation) || generation < 1)
                            throw new InvalidOperationException("RECON_SERVER_GENERATION must be a positive integer.");
                        string publicIp = Environment.GetEnvironmentVariable("RECON_PUBLIC_IP");
                        if (string.IsNullOrWhiteSpace(publicIp))
                            publicIp = RequiredEnvironment("ARBITRIUM_PUBLIC_IP");
                        if (!IPAddress.TryParse(publicIp, out var parsedPublicIp) ||
                            parsedPublicIp.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                            throw new InvalidOperationException("RECON_PUBLIC_IP must be a valid public IPv4 address.");
                        string externalPortText = Environment.GetEnvironmentVariable("RECON_PUBLIC_UDP_PORT");
                        if (string.IsNullOrWhiteSpace(externalPortText))
                            externalPortText = RequiredEnvironment("ARBITRIUM_PORT_GAMEPORT_EXTERNAL");
                        if (!int.TryParse(externalPortText, out int externalPort) ||
                            externalPort < 1 || externalPort > 65535)
                            throw new InvalidOperationException("RECON_PUBLIC_UDP_PORT must be between 1 and 65535.");
                    }

                    var status = EntityManager.GetComponentData<RECONAdmissionRosterStatus>(admissionEntity);
                    status.State = 1;
                    EntityManager.SetComponentData(admissionEntity, status);
                    loadTask = RECONMatchmakerResultsClient.FetchResultsJsonAsync(
                        projectId, environmentId, matchId, keyId, keySecret);
                }
                catch (Exception exception)
                {
                    FailClosed(exception.Message);
                }
                return;
            }

            if (!loadTask.IsCompleted) return;
            if (loadTask.IsFaulted || loadTask.IsCanceled)
            {
                string reason = loadTask.Exception?.GetBaseException().Message ?? "Matchmaker result request was cancelled.";
                FailClosed("Trusted Matchmaker roster retrieval failed: " + reason);
                return;
            }

            try
            {
                if (!RECONMatchmakerRosterParser.TryParseAndValidate(loadTask.Result, out var roster, out var error))
                    throw new InvalidOperationException("Matchmaker roster validation failed: " + error);
                if (!string.Equals(roster.MatchId, matchId, StringComparison.Ordinal))
                    throw new InvalidOperationException("Matchmaker response match ID does not match the allocation MATCH_ID.");
                if (!string.Equals(roster.EnvironmentId, environmentId, StringComparison.Ordinal))
                    throw new InvalidOperationException("Matchmaker response environment does not match the dedicated-server environment.");

                if (!cosmeticLoadoutsApplied)
                {
                    if (cosmeticLoadoutTask == null) { cosmeticLoadoutTask = FetchCosmeticLoadoutsAsync(roster); return; }
                    if (!cosmeticLoadoutTask.IsCompleted) return;
                    if (cosmeticLoadoutTask.IsFaulted || cosmeticLoadoutTask.IsCanceled)
                        throw new InvalidOperationException("Trusted cosmetic loadout lookup failed: " +
                            (cosmeticLoadoutTask.Exception?.GetBaseException().Message ?? "request cancelled"));
                    ApplyCosmeticLoadouts(roster, cosmeticLoadoutTask.Result);
                    cosmeticLoadoutsApplied = true;
                }

                var entries = EntityManager.GetBuffer<RECONMatchAdmissionEntry>(admissionEntity);
                entries.Clear();
                foreach (var player in roster.Players)
                {
                    if (string.IsNullOrWhiteSpace(player.UnityPlayerId) ||
                        player.UnityPlayerId.Length > 64 || player.SquadId <= 0)
                        throw new InvalidOperationException("Validated roster contains an invalid player identity or squad.");
                    entries.Add(new RECONMatchAdmissionEntry
                    {
                        NetworkId = 0,
                        SquadId = player.SquadId,
                        IsAdmitted = true,
                        CredentialConsumed = false,
                        UnityPlayerId = new Unity.Collections.FixedString64Bytes(player.UnityPlayerId),
                        OperatorSkinId = GetCosmeticHash(player.UnityPlayerId,"operator_skin"),
                        WeaponSkinId = GetCosmeticHash(player.UnityPlayerId,"weapon_skin"),
                        ParachuteId = GetCosmeticHash(player.UnityPlayerId,"parachute"),
                        BannerId = GetCosmeticHash(player.UnityPlayerId,"banner"),
                        EmblemId = GetCosmeticHash(player.UnityPlayerId,"emblem")
                    });
                }

                if (entries.Length < 1 || entries.Length > RECONMatchmakerRosterParser.MaximumMatchPlayers)
                    throw new InvalidOperationException("Loaded admission roster must contain between 1 and 100 players.");

                // Capacity is checked against the baked server player Ghost, not a client setting.
                // Do this before opening the UDP listener so a misconfigured build cannot accept
                // a roster that its authoritative match rules can never start.
                if (!SystemAPI.TryGetSingleton<RECONPlayerSpawner>(out var playerSpawner) ||
                    playerSpawner.PlayerPrefab == Entity.Null ||
                    !EntityManager.Exists(playerSpawner.PlayerPrefab) ||
                    !EntityManager.HasComponent<RECONMatchConfig>(playerSpawner.PlayerPrefab))
                    throw new InvalidOperationException("Server player Ghost or its baked RECONMatchConfig is missing.");

                var matchConfig = EntityManager.GetComponentData<RECONMatchConfig>(playerSpawner.PlayerPrefab);
                if (matchConfig.MaximumPlayers < 2 ||
                    matchConfig.MaximumPlayers > RECONMatchmakerRosterParser.MaximumMatchPlayers ||
                    matchConfig.MinimumPlayers < 2 ||
                    matchConfig.MinimumPlayers > matchConfig.MaximumPlayers)
                    throw new InvalidOperationException("Baked Battle Royale player limits are invalid; expected 2 <= minimum <= maximum <= 100.");

                if (entries.Length < matchConfig.MinimumPlayers)
                    throw new InvalidOperationException("Matchmaker roster has fewer players than the baked Battle Royale minimum.");
                if (entries.Length > matchConfig.MaximumPlayers)
                    throw new InvalidOperationException("Matchmaker roster exceeds the baked Battle Royale maximum.");

                // A checkpoint is accepted only when its HMAC, age, match/environment IDs,
                // schema and complete player/squad roster all match this fresh Matchmaker result.
                if (RECONMatchCheckpointRemoteStorage.HasAnyConfiguration &&
                    !RECONMatchCheckpointRemoteStorage.IsConfigured)
                    throw new InvalidOperationException("Both RECON_CHECKPOINT_API_URL and RECON_CHECKPOINT_API_TOKEN must be configured together.");

                string checkpointSecret = Environment.GetEnvironmentVariable(RECONAdmissionCredentialVerifier.SecretEnvironmentVariable);
                RECONMatchCheckpointData checkpoint = null;
                string checkpointError = null;
                bool hasCheckpoint = false;
                if (RECONMatchCheckpointRemoteStorage.IsConfigured)
                {
                    if (remoteCheckpointLoadTask == null)
                    {
                        remoteCheckpointLoadTask = RECONMatchCheckpointRemoteStorage.LoadEnvelopeAsync(matchId, environmentId);
                        return;
                    }
                    if (!remoteCheckpointLoadTask.IsCompleted) return;
                    if (remoteCheckpointLoadTask.IsFaulted || remoteCheckpointLoadTask.IsCanceled)
                        throw new InvalidOperationException("External checkpoint retrieval failed: " +
                            (remoteCheckpointLoadTask.Exception?.GetBaseException().Message ?? "request cancelled"));
                    string remoteEnvelope = remoteCheckpointLoadTask.Result;
                    remoteCheckpointLoadTask = Task.FromResult(remoteEnvelope);
                    if (!string.IsNullOrWhiteSpace(remoteEnvelope))
                    {
                        hasCheckpoint = RECONMatchCheckpointStore.TryLoadEnvelopeJson(remoteEnvelope,
                            matchId, environmentId, checkpointSecret, out checkpoint, out checkpointError);
                    }
                }
                else
                {
                    hasCheckpoint = RECONMatchCheckpointStore.TryLoad(matchId, environmentId,
                        checkpointSecret, out checkpoint, out checkpointError);
                }

                bool recoveryCheckpointRequired = string.Equals(
                    Environment.GetEnvironmentVariable("RECON_EXPECT_CHECKPOINT"), "true",
                    StringComparison.OrdinalIgnoreCase);
                if (recoveryCheckpointRequired && !hasCheckpoint && string.IsNullOrEmpty(checkpointError))
                    throw new InvalidOperationException("Replacement server expected a durable checkpoint, but none exists. Refusing to start a fresh match with the old match ID.");

                if (hasCheckpoint)
                {
                    if (!TryApplyCheckpoint(checkpoint, entries, out var restoreError))
                        throw new InvalidOperationException("Stored match checkpoint cannot be safely restored: " + restoreError);
                    var checkpointControl = EntityManager.GetComponentData<RECONMatchCheckpointControl>(admissionEntity);
                    checkpointControl.RestorePending = true;
                    checkpointControl.RestoreBarrierActive = true;
                    checkpointControl.RestoreBarrierDeadlineUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + RECONServerReconnectLeaseSystem.ReconnectGraceSeconds;
                    checkpointControl.Sequence = checkpoint.Sequence;
                    checkpointControl.RestoredRuntime = checkpoint.Runtime;
                    EntityManager.SetComponentData(admissionEntity, checkpointControl);
                    Debug.Log("RECON: authenticated checkpoint accepted; restoring the existing match after players reconnect.");
                }
                else if (!string.IsNullOrEmpty(checkpointError))
                {
                    throw new InvalidOperationException("Stored match checkpoint was rejected: " + checkpointError);
                }

                ushort port = RECONDedicatedServerBootstrap.ReadListenPort();
                var endpoint = NetworkEndpoint.AnyIpv4.WithPort(port);
                using (var driverQuery = EntityManager.CreateEntityQuery(ComponentType.ReadWrite<NetworkStreamDriver>()))
                {
                    if (driverQuery.IsEmptyIgnoreFilter)
                        throw new InvalidOperationException("Netcode NetworkStreamDriver singleton is unavailable.");
                    var driver = driverQuery.GetSingletonRW<NetworkStreamDriver>();
                    driver.ValueRW.RequireConnectionApproval = true;
                    driver.ValueRW.Listen(endpoint);
                }

                var ready = EntityManager.GetComponentData<RECONAdmissionRosterStatus>(admissionEntity);
                ready.State = 2;
                ready.PlayerCount = entries.Length;
                EntityManager.SetComponentData(admissionEntity, ready);
                finished = true;
                Debug.Log($"RECON dedicated server ready: Matchmaker roster verified ({entries.Length} players); listening on 0.0.0.0:{port}/UDP.");
            }
            catch (Exception exception)
            {
                FailClosed(exception.Message);
            }
        }

        private static bool TryApplyCheckpoint(RECONMatchCheckpointData checkpoint,
            Unity.Entities.DynamicBuffer<RECONMatchAdmissionEntry> entries, out string error)
        {
            error = null;
            if (checkpoint == null || checkpoint.Players == null || checkpoint.Players.Length != entries.Length)
            {
                error = "Checkpoint roster size differs from the verified Matchmaker roster.";
                return false;
            }

            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            for (int p = 0; p < checkpoint.Players.Length; p++)
            {
                var saved = checkpoint.Players[p];
                if (string.IsNullOrWhiteSpace(saved.UnityPlayerId) || !seen.Add(saved.UnityPlayerId))
                {
                    error = "Checkpoint contains an empty or duplicate player identity.";
                    return false;
                }

                int rosterIndex = -1;
                for (int i = 0; i < entries.Length; i++)
                {
                    if (!string.Equals(entries[i].UnityPlayerId.ToString(), saved.UnityPlayerId, StringComparison.Ordinal))
                        continue;
                    rosterIndex = i;
                    break;
                }
                if (rosterIndex < 0 || entries[rosterIndex].SquadId != saved.SquadId)
                {
                    error = "Checkpoint player identity or squad does not match Matchmaker.";
                    return false;
                }
                if (!saved.HasEverSpawned || !saved.HasRecoverySnapshot)
                {
                    error = "Checkpoint is missing a complete server snapshot for a match participant.";
                    return false;
                }

                var entry = entries[rosterIndex];
                entry.NetworkId = 0;
                entry.HasEverSpawned = true;
                entry.CredentialConsumed = false;
                entry.ApprovalStartedAtUnixSeconds = 0;
                entry.ReconnectAttempts = saved.WasAdmitted ? (byte)1 : (byte)0;
                entry.ReconnectExpiresAtUnixSeconds = saved.WasAdmitted
                    ? now + RECONServerReconnectLeaseSystem.ReconnectGraceSeconds : 0;
                entry.RecoverySnapshot = saved.Snapshot;
                entry.HasRecoverySnapshot = true;
                entry.RecoveryWasEliminated = saved.WasEliminated || saved.Snapshot.Vitals.IsEliminated;
                entry.IsAdmitted = saved.WasAdmitted && !entry.RecoveryWasEliminated;
                entries[rosterIndex] = entry;
            }
            return true;
        }

        private void FailClosed(string reason)
        {
            finished = true;
            if (SystemAPI.TryGetSingletonEntity<RECONMatchAdmissionConfig>(out var entity) &&
                EntityManager.HasComponent<RECONAdmissionRosterStatus>(entity))
            {
                var status = EntityManager.GetComponentData<RECONAdmissionRosterStatus>(entity);
                status.State = 3;
                status.PlayerCount = 0;
                EntityManager.SetComponentData(entity, status);
            }
            Debug.LogError("RECON dedicated server remains offline: " + reason);
        }

        private static readonly HttpClient CosmeticHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        private static readonly Dictionary<string,Dictionary<string,int>> CosmeticByPlayer = new Dictionary<string,Dictionary<string,int>>(StringComparer.Ordinal);
        private static async Task<string> FetchCosmeticLoadoutsAsync(RECONVerifiedMatchRoster roster)
        {
            string root=RequiredEnvironment("RECON_CHECKPOINT_API_URL").TrimEnd('/');
            string token=RequiredEnvironment("RECON_CHECKPOINT_API_TOKEN");
            string instance=Environment.GetEnvironmentVariable("RECON_SERVER_INSTANCE_ID");
            if(string.IsNullOrWhiteSpace(instance))instance=RequiredEnvironment("ARBITRIUM_REQUEST_ID");
            string generationValue=Environment.GetEnvironmentVariable("RECON_SERVER_GENERATION");
            if(string.IsNullOrWhiteSpace(generationValue))generationValue="1"; // First-generation Edgegap allocations begin at generation 1.
            if(!int.TryParse(generationValue,out int generation)||generation<1)
                throw new InvalidOperationException("RECON_SERVER_GENERATION is required for cosmetic lookup.");
            string url=root+"/v1/matches/"+Uri.EscapeDataString(roster.MatchId)+"/cosmetic-loadouts?environmentId="+Uri.EscapeDataString(roster.EnvironmentId);
            string payload=JsonSerializer.Serialize(new{playerIds=roster.Players.ConvertAll(p=>p.UnityPlayerId).ToArray()});
            using(var req=new HttpRequestMessage(HttpMethod.Post,url)){
                req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
                req.Headers.Add("X-RECON-Server-Instance",instance);
                req.Headers.Add("X-RECON-Server-Generation",generation.ToString(System.Globalization.CultureInfo.InvariantCulture));
                req.Content=new StringContent(payload,Encoding.UTF8,"application/json");
                using(var response=await CosmeticHttp.SendAsync(req).ConfigureAwait(false)){
                    if(!response.IsSuccessStatusCode)throw new InvalidOperationException("Active server cosmetic lookup rejected (HTTP "+(int)response.StatusCode+").");
                    string json=await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if(Encoding.UTF8.GetByteCount(json)>131072)throw new InvalidOperationException("Cosmetic roster response exceeded size limit.");
                    return json;
                }
            }
        }
        private static void ApplyCosmeticLoadouts(RECONVerifiedMatchRoster roster,string json)
        {
            var response=JsonUtility.FromJson<RECONServerCosmeticLoadoutResponse>(json);
            if(response==null||response.loadouts==null||response.loadouts.Length!=roster.Players.Count||response.matchId!=roster.MatchId||response.generation<1)
                throw new InvalidOperationException("Coordinator returned an incomplete or mismatched cosmetic roster.");
            CosmeticByPlayer.Clear();var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var item in response.loadouts){
                if(item==null||string.IsNullOrWhiteSpace(item.playerId)||!seen.Add(item.playerId)||!roster.Players.Exists(p=>p.UnityPlayerId==item.playerId))
                    throw new InvalidOperationException("Cosmetic roster contains an unknown or duplicate player.");
                CosmeticByPlayer[item.playerId]=new Dictionary<string,int>(StringComparer.Ordinal){
                    ["operator_skin"]=RECONCosmeticId.Hash(item.operatorSkinId),["weapon_skin"]=RECONCosmeticId.Hash(item.weaponSkinId),
                    ["parachute"]=RECONCosmeticId.Hash(item.parachuteId),["banner"]=RECONCosmeticId.Hash(item.bannerId),["emblem"]=RECONCosmeticId.Hash(item.emblemId)};
            }
        }
        private static int GetCosmeticHash(string playerId,string slot)=>CosmeticByPlayer.TryGetValue(playerId,out var values)&&values.TryGetValue(slot,out int id)?id:0;

        private static string RequiredEnvironment(string name)
        {
            string value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value))
                throw new InvalidOperationException("Required dedicated-server environment variable is missing: " + name);
            return value.Trim();
        }
    }

    internal static class RECONMatchmakerResultsClient
    {
        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        public static async Task<string> FetchResultsJsonAsync(string projectId, string environmentId,
            string matchId, string keyId, string keySecret)
        {
            string credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes(keyId + ":" + keySecret));
            using (var tokenRequest = new HttpRequestMessage(HttpMethod.Post,
                "https://services.api.unity.com/auth/v2/token-exchange?projectId=" +
                Uri.EscapeDataString(projectId) + "&environmentId=" + Uri.EscapeDataString(environmentId)))
            {
                tokenRequest.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
                tokenRequest.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                using (var tokenResponse = await Http.SendAsync(tokenRequest))
                {
                    string tokenBody = await tokenResponse.Content.ReadAsStringAsync();
                    if (!tokenResponse.IsSuccessStatusCode)
                        throw new InvalidOperationException("Unity Service Account token exchange failed (HTTP " +
                            (int)tokenResponse.StatusCode + "). Check service-account role and environment configuration.");
                    var token = JsonUtility.FromJson<RECONServiceAccountTokenResponse>(tokenBody);
                    if (token == null || string.IsNullOrWhiteSpace(token.accessToken))
                        throw new InvalidOperationException("Unity token exchange returned no access token.");

                    string url = "https://matchmaker.services.api.unity.com/v2/projects/" +
                        Uri.EscapeDataString(projectId) + "/matches/" +
                        Uri.EscapeDataString(matchId) + "/matchmaking-results";
                    using (var resultsRequest = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        resultsRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.accessToken);
                        using (var resultsResponse = await Http.SendAsync(resultsRequest))
                        {
                            string resultsBody = await resultsResponse.Content.ReadAsStringAsync();
                            if (!resultsResponse.IsSuccessStatusCode)
                                throw new InvalidOperationException("Unity Matchmaker results request failed (HTTP " +
                                    (int)resultsResponse.StatusCode + "). Verify MATCH_ID and Matchmaker read permissions.");
                            return resultsBody;
                        }
                    }
                }
            }
        }
    }

    [Serializable]
    internal sealed class RECONServiceAccountTokenResponse
    {
        public string accessToken;
    }
    [Serializable] internal sealed class RECONServerCosmeticLoadoutResponse { public string matchId; public int generation; public RECONServerCosmeticLoadout[] loadouts; }
    [Serializable] internal sealed class RECONServerCosmeticLoadout { public string playerId; public string operatorSkinId; public string weaponSkinId; public string parachuteId; public string bannerId; public string emblemId; }

}
