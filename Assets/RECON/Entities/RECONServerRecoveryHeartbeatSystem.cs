using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Entities;

namespace RECON.Entities
{
    [Serializable]
    internal sealed class RECONServerHeartbeatPayload
    {
        public string matchId;
        public string environmentId;
        public string serverInstanceId;
        public int serverGeneration;
        public string publicIp;
        public int externalUdpPort;
        public int checkpointSequence;
        public long sentAtUnixSeconds;
    }

    /// <summary>
    /// Authenticated server heartbeat. The recovery service must validate the instance
    /// and generation against the hosting provider's allocation record before accepting it.
    /// </summary>
    public static class RECONMatchRecoveryServiceClient
    {
        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(5)
        };

        public static async Task SendHeartbeatAsync(string matchId, string environmentId,
            string instanceId, int generation, string publicIp, int externalUdpPort,
            int checkpointSequence)
        {
            if (!RECONMatchCheckpointRemoteStorage.IsConfigured)
                throw new InvalidOperationException("External recovery service is not configured.");
            if (string.IsNullOrWhiteSpace(instanceId) || generation < 1 ||
                string.IsNullOrWhiteSpace(publicIp) || externalUdpPort < 1 || externalUdpPort > 65535)
                throw new InvalidOperationException("Dedicated-server recovery identity or public endpoint is invalid.");

            string baseUrl = Environment.GetEnvironmentVariable(RECONMatchCheckpointRemoteStorage.BaseUrlEnvironmentVariable);
            string url = baseUrl.TrimEnd('/') + "/v1/matches/" + Uri.EscapeDataString(matchId) +
                "/server/heartbeat?environmentId=" + Uri.EscapeDataString(environmentId);
            string token = Environment.GetEnvironmentVariable(RECONMatchCheckpointRemoteStorage.TokenEnvironmentVariable);
            var payload = new RECONServerHeartbeatPayload
            {
                matchId = matchId,
                environmentId = environmentId,
                serverInstanceId = instanceId,
                serverGeneration = generation,
                publicIp = publicIp,
                externalUdpPort = externalUdpPort,
                checkpointSequence = checkpointSequence,
                sentAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };

            using (var request = new HttpRequestMessage(HttpMethod.Post, url))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
                request.Headers.Add("X-RECON-Server-Instance", instanceId);
                request.Headers.Add("X-RECON-Server-Generation", generation.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
                request.Content = new StringContent(JsonUtility.ToJson(payload), Encoding.UTF8, "application/json");
                using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("Recovery heartbeat rejected (HTTP " +
                            (int)response.StatusCode + ").");
                }
            }
        }
    }

    [WorldSystemFilter(Unity.Entities.WorldSystemFilterFlags.ServerSimulation)]
    [Unity.Entities.UpdateInGroup(typeof(Unity.Entities.InitializationSystemGroup))]
    [Unity.Entities.UpdateAfter(typeof(RECONServerAdmissionBootstrapSystem))]
    public partial class RECONServerRecoveryHeartbeatSystem : Unity.Entities.SystemBase
    {
        private const double HeartbeatIntervalSeconds = 5.0;
        private double nextHeartbeatAt;
        private Task pendingHeartbeat;

        protected override void OnCreate()
        {
            RequireForUpdate<RECONAdmissionRosterStatus>();
        }

        protected override void OnUpdate()
        {
            if (!RECONMatchCheckpointRemoteStorage.IsConfigured)
                return;
            if (pendingHeartbeat != null)
            {
                if (!pendingHeartbeat.IsCompleted) return;
                if (pendingHeartbeat.IsFaulted)
                    Debug.LogError("RECON recovery heartbeat failed: " +
                        pendingHeartbeat.Exception?.GetBaseException().Message);
                pendingHeartbeat = null;
            }

            var roster = SystemAPI.GetSingleton<RECONAdmissionRosterStatus>();
            if (roster.State != 2 || Time.ElapsedTime < nextHeartbeatAt)
                return;

            try
            {
                string matchId = Environment.GetEnvironmentVariable("MATCH_ID");
                string environmentId = Environment.GetEnvironmentVariable("UNITY_ENVIRONMENT_ID");
                string instanceId = Environment.GetEnvironmentVariable("RECON_SERVER_INSTANCE_ID");
                string generationText = Environment.GetEnvironmentVariable("RECON_SERVER_GENERATION");
                string publicIp = Environment.GetEnvironmentVariable("RECON_PUBLIC_IP");
                string portText = Environment.GetEnvironmentVariable("RECON_PUBLIC_UDP_PORT");
                if (!int.TryParse(generationText, out int generation) ||
                    !int.TryParse(portText, out int publicPort))
                    throw new InvalidOperationException("RECON_SERVER_GENERATION and RECON_PUBLIC_UDP_PORT must be valid integers.");

                int checkpointSequence = SystemAPI.TryGetSingleton<RECONMatchCheckpointControl>(out var control)
                    ? control.Sequence : 0;
                pendingHeartbeat = RECONMatchRecoveryServiceClient.SendHeartbeatAsync(
                    matchId, environmentId, instanceId, generation, publicIp, publicPort, checkpointSequence);
                nextHeartbeatAt = Time.ElapsedTime + HeartbeatIntervalSeconds;
            }
            catch (Exception exception)
            {
                Debug.LogError("RECON recovery heartbeat could not start: " + exception.Message);
                nextHeartbeatAt = Time.ElapsedTime + HeartbeatIntervalSeconds;
            }
        }

        protected override void OnDestroy()
        {
            // Do not block world shutdown waiting for an HTTP request.
            pendingHeartbeat = null;
        }
    }
}
