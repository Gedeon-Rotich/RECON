using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Entities;
using Unity.Collections;
using Unity.NetCode;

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

    public sealed class RECONServerFencedException : Exception
    {
        public RECONServerFencedException(string message) : base(message) { }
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
            if (!IsSafeInstanceId(instanceId) || generation < 1 ||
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
                    if (response.StatusCode == System.Net.HttpStatusCode.Conflict ||
                        response.StatusCode == System.Net.HttpStatusCode.PreconditionFailed)
                        throw new RECONServerFencedException("The recovery coordinator promoted a newer server generation.");
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("Recovery heartbeat rejected (HTTP " +
                            (int)response.StatusCode + ").");
                }
            }
        }

        public static async Task ReportMatchCompletionAsync(string matchId, string environmentId,
            string instanceId, int generation, int matchSequence, int winnerNetworkId,
            int alivePlayers, int participantsAtStart)
        {
            if (!RECONMatchCheckpointRemoteStorage.IsConfigured)
                throw new InvalidOperationException("External recovery service is not configured.");
            if (string.IsNullOrWhiteSpace(matchId) || string.IsNullOrWhiteSpace(environmentId) ||
                !IsSafeInstanceId(instanceId) || generation < 1 || matchSequence < 0 ||
                winnerNetworkId < 0 || alivePlayers < 0 || alivePlayers > 100 ||
                participantsAtStart < 0 || participantsAtStart > 100)
                throw new InvalidOperationException("Dedicated-server match completion payload is invalid.");

            string baseUrl = Environment.GetEnvironmentVariable(RECONMatchCheckpointRemoteStorage.BaseUrlEnvironmentVariable);
            string url = baseUrl.TrimEnd('/') + "/v1/matches/" + Uri.EscapeDataString(matchId) +
                "/complete?environmentId=" + Uri.EscapeDataString(environmentId);
            string token = Environment.GetEnvironmentVariable(RECONMatchCheckpointRemoteStorage.TokenEnvironmentVariable);
            var payload = new RECONServerMatchCompletionPayload
            {
                matchId = matchId,
                environmentId = environmentId,
                serverInstanceId = instanceId,
                serverGeneration = generation,
                matchSequence = matchSequence,
                winnerNetworkId = winnerNetworkId,
                alivePlayers = alivePlayers,
                participantsAtStart = participantsAtStart,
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
                    if (response.StatusCode == System.Net.HttpStatusCode.Conflict ||
                        response.StatusCode == System.Net.HttpStatusCode.PreconditionFailed)
                        throw new RECONServerFencedException("The recovery coordinator rejected completion from a stale server generation.");
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("Match completion report rejected (HTTP " +
                            (int)response.StatusCode + ").");
                }
            }
        }


        public static async Task ReportParticipantResultsAsync(string matchId, string environmentId,
            string instanceId, int generation, RECONServerMatchParticipantBatchPayload payload)
        {
            if (!RECONMatchCheckpointRemoteStorage.IsConfigured)
                throw new InvalidOperationException("External recovery service is not configured.");
            if (string.IsNullOrWhiteSpace(matchId) || string.IsNullOrWhiteSpace(environmentId) ||
                !IsSafeInstanceId(instanceId) || generation < 1 || payload == null ||
                payload.participants == null || payload.participants.Length < 1 ||
                payload.participants.Length > 100 || payload.participantsAtStart != payload.participants.Length)
                throw new InvalidOperationException("Dedicated-server participant result batch is invalid.");

            string baseUrl = Environment.GetEnvironmentVariable(RECONMatchCheckpointRemoteStorage.BaseUrlEnvironmentVariable);
            string url = baseUrl.TrimEnd('/') + "/v1/matches/" + Uri.EscapeDataString(matchId) +
                "/participants?environmentId=" + Uri.EscapeDataString(environmentId);
            string token = Environment.GetEnvironmentVariable(RECONMatchCheckpointRemoteStorage.TokenEnvironmentVariable);
            payload.matchId = matchId;
            payload.environmentId = environmentId;
            payload.serverInstanceId = instanceId;
            payload.serverGeneration = generation;
            payload.sentAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            using (var request = new HttpRequestMessage(HttpMethod.Post, url))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
                request.Headers.Add("X-RECON-Server-Instance", instanceId);
                request.Headers.Add("X-RECON-Server-Generation", generation.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
                request.Content = new StringContent(JsonUtility.ToJson(payload), Encoding.UTF8, "application/json");
                using (var response = await Http.SendAsync(request).ConfigureAwait(false))
                {
                    if (response.StatusCode == System.Net.HttpStatusCode.Conflict ||
                        response.StatusCode == System.Net.HttpStatusCode.PreconditionFailed)
                        throw new RECONServerFencedException("The recovery coordinator rejected participant results from a stale server generation.");
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("Participant result batch rejected (HTTP " +
                            (int)response.StatusCode + ").");
                }
            }
        }

        private static bool IsSafeInstanceId(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 128)
                return false;
            foreach (char c in value)
                if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_'))
                    return false;
            return true;
        }
    }

    [Serializable]
    internal sealed class RECONServerMatchCompletionPayload
    {
        public string matchId;
        public string environmentId;
        public string serverInstanceId;
        public int serverGeneration;
        public int matchSequence;
        public int winnerNetworkId;
        public int alivePlayers;
        public int participantsAtStart;
        public long sentAtUnixSeconds;
    }

    [WorldSystemFilter(Unity.Entities.WorldSystemFilterFlags.ServerSimulation)]
    [Unity.Entities.UpdateInGroup(typeof(Unity.Entities.InitializationSystemGroup))]
    [Unity.Entities.UpdateAfter(typeof(RECONServerAdmissionBootstrapSystem))]
    public partial class RECONServerRecoveryHeartbeatSystem : Unity.Entities.SystemBase
    {
        private const double HeartbeatIntervalSeconds = 5.0;
        private double nextHeartbeatAt;
        private Task pendingHeartbeat;
        private bool fenced;

        protected override void OnCreate()
        {
            RequireForUpdate<RECONAdmissionRosterStatus>();
        }

        protected override void OnUpdate()
        {
            if (fenced || !RECONMatchCheckpointRemoteStorage.IsConfigured)
                return;
            if (pendingHeartbeat != null)
            {
                if (!pendingHeartbeat.IsCompleted) return;
                if (pendingHeartbeat.IsFaulted)
                {
                    Exception failure = pendingHeartbeat.Exception?.GetBaseException();
                    if (failure is RECONServerFencedException)
                    {
                        FenceThisServer(failure.Message);
                        return;
                    }
                    Debug.LogError("RECON recovery heartbeat failed: " + failure?.Message);
                }
                pendingHeartbeat = null;
            }

            var roster = SystemAPI.GetSingleton<RECONAdmissionRosterStatus>();
            if (roster.State != 2)
            {
                // A pre-match roster timeout sets admission state to 3. Keep its
                // authoritative server lease alive long enough to report that abort.
                if (roster.State != 3)
                    return;
                var completedQuery = GetEntityQuery(
                    ComponentType.ReadOnly<RECONPlayerTag>(),
                    ComponentType.ReadOnly<RECONMatchRuntime>());
                using var completedEntities = completedQuery.ToEntityArray(Allocator.Temp);
                bool hasCompletedRuntime = false;
                for (int i = 0; i < completedEntities.Length; i++)
                    if (EntityManager.GetComponentData<RECONMatchRuntime>(completedEntities[i]).State == 3)
                    {
                        hasCompletedRuntime = true;
                        break;
                    }
                if (!hasCompletedRuntime)
                    return;
            }
            if (SystemAPI.Time.ElapsedTime < nextHeartbeatAt)
                return;
            // Keep heartbeating after the remote checkpoint is deleted. The dedicated
            // server reports the final result after the results grace; only then does the
            // coordinator close the match and fence this generation.
            try
            {
                string matchId = Environment.GetEnvironmentVariable("MATCH_ID");
                string environmentId = Environment.GetEnvironmentVariable("UNITY_ENVIRONMENT_ID");
                string instanceId = Environment.GetEnvironmentVariable("RECON_SERVER_INSTANCE_ID");
                if (string.IsNullOrWhiteSpace(instanceId))
                    instanceId = Environment.GetEnvironmentVariable("ARBITRIUM_REQUEST_ID");
                string generationText = Environment.GetEnvironmentVariable("RECON_SERVER_GENERATION");
                if (string.IsNullOrWhiteSpace(generationText))
                    generationText = "1";
                string publicIp = Environment.GetEnvironmentVariable("RECON_PUBLIC_IP");
                if (string.IsNullOrWhiteSpace(publicIp))
                    publicIp = Environment.GetEnvironmentVariable("ARBITRIUM_PUBLIC_IP");
                string portText = Environment.GetEnvironmentVariable("RECON_PUBLIC_UDP_PORT");
                if (string.IsNullOrWhiteSpace(portText))
                    portText = Environment.GetEnvironmentVariable("ARBITRIUM_PORT_GAMEPORT_EXTERNAL");
                if (!int.TryParse(generationText, out int generation) ||
                    !int.TryParse(portText, out int publicPort))
                    throw new InvalidOperationException("RECON_SERVER_GENERATION and RECON_PUBLIC_UDP_PORT must be valid integers.");

                int checkpointSequence = SystemAPI.TryGetSingleton<RECONMatchCheckpointControl>(out var control)
                    ? control.Sequence : 0;
                pendingHeartbeat = RECONMatchRecoveryServiceClient.SendHeartbeatAsync(
                    matchId, environmentId, instanceId, generation, publicIp, publicPort, checkpointSequence);
                nextHeartbeatAt = SystemAPI.Time.ElapsedTime + HeartbeatIntervalSeconds;
            }
            catch (Exception exception)
            {
                Debug.LogError("RECON recovery heartbeat could not start: " + exception.Message);
                nextHeartbeatAt = SystemAPI.Time.ElapsedTime + HeartbeatIntervalSeconds;
            }
        }

        private void FenceThisServer(string reason)
        {
            if (fenced) return;
            fenced = true;

            if (SystemAPI.TryGetSingleton<RECONAdmissionRosterStatus>(out var status))
            {
                status.State = 3;
                status.PlayerCount = 0;
                SystemAPI.SetSingleton(status);
            }

            var query = GetEntityQuery(ComponentType.ReadWrite<NetworkStreamConnection>());
            using (var connections = query.ToEntityArray(Allocator.Temp))
            {
                foreach (var connection in connections)
                {
                    if (!EntityManager.Exists(connection) ||
                        EntityManager.HasComponent<NetworkStreamRequestDisconnect>(connection))
                        continue;
                    EntityManager.AddComponent<NetworkStreamRequestDisconnect>(connection);
                }
            }

            Debug.LogError("RECON server fenced and all clients disconnected: " + reason);
        }

        protected override void OnDestroy()
        {
            // Do not block world shutdown waiting for an HTTP request.
            pendingHeartbeat = null;
        }
    }


    [Serializable]
    internal sealed class RECONServerMatchParticipantBatchPayload
    {
        public string matchId;
        public string environmentId;
        public string serverInstanceId;
        public int serverGeneration;
        public int matchSequence;
        public string winnerUnityPlayerId;
        public int alivePlayers;
        public int participantsAtStart;
        public long sentAtUnixSeconds;
        public RECONServerMatchParticipantPayload[] participants;
    }

    [Serializable]
    internal sealed class RECONServerMatchParticipantPayload
    {
        public string playerId;
        public int squadId;
        public int networkId;
        public int kills;
        public double damageDealt;
        public double damageReceived;
        public int eliminationSequence;
        public bool wasEliminated;
        public bool wasConnected;
        public bool isWinner;
        public int placement;
    }

    /// <summary>
    /// Reports the server-authoritative ECS result after a short results-screen grace period.
    /// The coordinator fences this generation and queues active/pending Edgegap deployments
    /// for idempotent provider shutdown.
    /// </summary>
    [WorldSystemFilter(Unity.Entities.WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(RECONServerBattleRoyaleMatchSystem))]
    public partial class RECONServerMatchCompletionSystem : SystemBase
    {
        private const double ResultsGraceSeconds = 20.0;
        private const double RetrySeconds = 10.0;
        private double completedAt = -1;
        private double nextAttemptAt;
        private Task pendingReport;
        private bool reportAccepted;

        protected override void OnCreate()
        {
            RequireForUpdate<RECONAdmissionRosterStatus>();
        }

        protected override void OnUpdate()
        {
            if (reportAccepted || !RECONMatchCheckpointRemoteStorage.IsConfigured)
                return;

            if (pendingReport != null)
            {
                if (!pendingReport.IsCompleted)
                    return;
                if (pendingReport.IsFaulted)
                {
                    Exception failure = pendingReport.Exception?.GetBaseException();
                    Debug.LogError("RECON match completion report failed: " + failure?.Message);
                    pendingReport = null;
                    nextAttemptAt = SystemAPI.Time.ElapsedTime + RetrySeconds;
                }
                else
                {
                    reportAccepted = true;
                    return;
                }
            }

            var query = GetEntityQuery(
                ComponentType.ReadOnly<RECONPlayerTag>(),
                ComponentType.ReadOnly<RECONMatchRuntime>());
            using var entities = query.ToEntityArray(Allocator.Temp);
            if (entities.Length == 0)
                return;

            RECONMatchRuntime runtime = EntityManager.GetComponentData<RECONMatchRuntime>(entities[0]);
            for (int i = 1; i < entities.Length; i++)
            {
                var candidate = EntityManager.GetComponentData<RECONMatchRuntime>(entities[i]);
                if (candidate.MatchSequence > runtime.MatchSequence)
                    runtime = candidate;
            }

            if (runtime.State != 3 || runtime.MatchSequence < 0)
                return;
            var rosterStatus = SystemAPI.GetSingleton<RECONAdmissionRosterStatus>();
            bool checkpointDeleted = SystemAPI.TryGetSingleton<RECONMatchCheckpointControl>(out var checkpointControl) &&
                checkpointControl.CompletionCheckpointDeleted;
            if (!checkpointDeleted && rosterStatus.State != 3)
                return; // Normal matches wait for checkpoint deletion; pre-match roster timeout can close directly.
            if (completedAt < 0)
                completedAt = SystemAPI.Time.ElapsedTime;
            if (SystemAPI.Time.ElapsedTime < completedAt + ResultsGraceSeconds ||
                SystemAPI.Time.ElapsedTime < nextAttemptAt)
                return;

            try
            {
                string matchId = Environment.GetEnvironmentVariable("MATCH_ID");
                string environmentId = Environment.GetEnvironmentVariable("UNITY_ENVIRONMENT_ID");
                string instanceId = Environment.GetEnvironmentVariable("RECON_SERVER_INSTANCE_ID");
                if (string.IsNullOrWhiteSpace(instanceId))
                    instanceId = Environment.GetEnvironmentVariable("ARBITRUM_REQUEST_ID");
                string generationText = Environment.GetEnvironmentVariable("RECON_SERVER_GENERATION");
                if (string.IsNullOrWhiteSpace(generationText))
                    generationText = "1";
                if (!int.TryParse(generationText, out int generation))
                    throw new InvalidOperationException("RECON_SERVER_GENERATION must be a valid integer.");

                if (!int.TryParse(generationText, out int generation) || generation < 1)
                    throw new InvalidOperationException("RECON_SERVER_GENERATION must be explicitly configured to a positive integer.");

                RECONServerMatchParticipantBatchPayload participantBatch = null;
                if (runtime.ParticipantsAtStart > 0)
                {
                    if (!SystemAPI.TryGetSingleton<RECONMatchResultSummary>(out var resultSummary) ||
                        !resultSummary.Captured || resultSummary.MatchSequence != runtime.MatchSequence ||
                        !SystemAPI.TryGetSingletonBuffer<RECONMatchParticipantResult>(out var participantBuffer) ||
                        participantBuffer.Length != runtime.ParticipantsAtStart ||
                        resultSummary.ParticipantCount != participantBuffer.Length)
                        return; // Do not close the match until its trusted roster snapshot is complete.

                    var participantRows = new RECONServerMatchParticipantPayload[participantBuffer.Length];
                    for (int i = 0; i < participantBuffer.Length; i++)
                    {
                        var row = participantBuffer[i];
                        participantRows[i] = new RECONServerMatchParticipantPayload
                        {
                            playerId = row.UnityPlayerId.ToString(),
                            squadId = row.SquadId,
                            networkId = row.NetworkIdAtCapture,
                            kills = row.Kills,
                            damageDealt = row.DamageDealt,
                            damageReceived = row.DamageReceived,
                            eliminationSequence = row.EliminationSequence,
                            wasEliminated = row.WasEliminated,
                            wasConnected = row.WasConnectedAtCapture,
                            isWinner = row.IsWinner,
                            placement = row.Placement
                        };
                    }

                    participantBatch = new RECONServerMatchParticipantBatchPayload
                    {
                        matchSequence = resultSummary.MatchSequence,
                        winnerUnityPlayerId = resultSummary.WinnerUnityPlayerId.ToString(),
                        alivePlayers = resultSummary.AlivePlayers,
                        participantsAtStart = resultSummary.ParticipantsAtStart,
                        participants = participantRows
                    };
                }

                pendingReport = ReportFinalMatchAsync(matchId, environmentId, instanceId,
                    generation, runtime, participantBatch);
                nextAttemptAt = SystemAPI.Time.ElapsedTime + RetrySeconds;
            }
            catch (Exception exception)
            {
                Debug.LogError("RECON match completion report could not start: " + exception.Message);
                nextAttemptAt = SystemAPI.Time.ElapsedTime + RetrySeconds;
            }
        }

        private static async Task ReportFinalMatchAsync(string matchId, string environmentId,
            string instanceId, int generation, RECONMatchRuntime runtime,
            RECONServerMatchParticipantBatchPayload participantBatch)
        {
            // Participant rows must be durable before the completion endpoint closes
            // the match and queues its Edgegap deployment for shutdown.
            if (participantBatch != null)
                await RECONMatchRecoveryServiceClient.ReportParticipantResultsAsync(
                    matchId, environmentId, instanceId, generation, participantBatch).ConfigureAwait(false);

            await RECONMatchRecoveryServiceClient.ReportMatchCompletionAsync(
                matchId, environmentId, instanceId, generation, runtime.MatchSequence,
                runtime.WinnerNetworkId, runtime.AlivePlayers, runtime.ParticipantsAtStart).ConfigureAwait(false);
        }

        protected override void OnDestroy()
        {
            pendingReport = null;
        }
    }
}
