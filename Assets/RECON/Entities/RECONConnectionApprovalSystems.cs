using System;
using System.Security.Cryptography;
using System.Text;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

namespace RECON.Entities
{
    public struct RECONConnectionApprovalRequest : IApprovalRpcCommand
    {
        public FixedString64Bytes UnityPlayerId;
        public long ExpiresAtUnixSeconds;
        public FixedString128Bytes AdmissionCredential;
    }
    public struct RECONApprovalStarted : IComponentData { }
    public struct RECONApprovedConnection : IComponentData
    {
        public FixedString64Bytes UnityPlayerId;
        public int SquadId;
        public bool RestoreRecovery;
        public RECONPlayerRecoverySnapshot RecoverySnapshot;
        public RECONPlayerCosmeticState Cosmetics;
    }

    public static class RECONConnectionCredentials
    {
        private static FixedString64Bytes playerId;
        private static FixedString128Bytes credential;
        private static long expiresAtUnixSeconds;
        public static void SetAdmissionCredential(string authenticatedPlayerId, string token, long expiry)
        {
            playerId = string.IsNullOrWhiteSpace(authenticatedPlayerId) ? default : new FixedString64Bytes(authenticatedPlayerId);
            credential = string.IsNullOrWhiteSpace(token) ? default : new FixedString128Bytes(token);
            expiresAtUnixSeconds = expiry;
        }
        public static void Consume(out FixedString64Bytes authenticatedPlayerId, out FixedString128Bytes token, out long expiry)
        {
            authenticatedPlayerId = playerId; token = credential; expiry = expiresAtUnixSeconds; Clear();
        }
        public static void Clear() { playerId = default; credential = default; expiresAtUnixSeconds = 0; }
    }

    public static class RECONAdmissionCredentialVerifier
    {
        public const string SecretEnvironmentVariable = "RECON_ADMISSION_HMAC_SECRET";
        public const string MatchIdEnvironmentVariable = "MATCH_ID";
        public const long MaximumCredentialLifetimeSeconds = 600;
        public const byte MaximumInitialAdmissionFailures = 2;
        public static bool IsValid(string secret, string matchId, int serverGeneration,
            string playerId, long expiryUnixSeconds, string suppliedCredential)
        {
            if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32 ||
                string.IsNullOrWhiteSpace(matchId) || serverGeneration < 1 ||
                string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(suppliedCredential)) return false;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (expiryUnixSeconds <= now || expiryUnixSeconds > now + MaximumCredentialLifetimeSeconds) return false;
            string payload = "recon-admission-v2|" + matchId + "|" +
                serverGeneration.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
                playerId + "|" + expiryUnixSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byte[] digest;
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret)))
                digest = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
            string signature = Convert.ToBase64String(digest).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            string expected = "v2." + expiryUnixSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture) + "." + signature;
            if (expected.Length != suppliedCredential.Length) return false;
            int difference = 0;
            for (int i = 0; i < expected.Length; i++) difference |= expected[i] ^ suppliedCredential[i];
            return difference == 0;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ThinClientSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [CreateAfter(typeof(RpcSystem))]
    public partial struct RECONClientConnectionApprovalSystem : ISystem
    {
        public void OnCreate(ref SystemState state) { state.RequireForUpdate<RpcCollection>(); state.RequireForUpdate<NetworkStreamDriver>(); }
        public void OnUpdate(ref SystemState state)
        {
            var driverQuery = state.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<NetworkStreamDriver>());
            if (!driverQuery.IsEmptyIgnoreFilter) driverQuery.GetSingletonRW<NetworkStreamDriver>().ValueRW.RequireConnectionApproval = true;
            driverQuery.Dispose();
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (_, entity) in SystemAPI.Query<RefRO<NetworkStreamConnection>>().WithNone<NetworkId, RECONApprovalStarted>().WithEntityAccess())
            {
                RECONConnectionCredentials.Consume(out var playerId, out var credential, out var expiry);
                var request = ecb.CreateEntity();
                ecb.AddComponent(request, new RECONConnectionApprovalRequest { UnityPlayerId = playerId, AdmissionCredential = credential, ExpiresAtUnixSeconds = expiry });
                ecb.AddComponent<SendRpcCommandRequest>(request);
                ecb.AddComponent<RECONApprovalStarted>(entity);
            }
            ecb.Playback(state.EntityManager); ecb.Dispose();
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [CreateAfter(typeof(RpcSystem))]
    public partial struct RECONServerConnectionApprovalSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RpcCollection>();
        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<RECONAdmissionRosterStatus>(out var status) || status.State != 2) return;
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            bool requireRoster = SystemAPI.TryGetSingleton<RECONMatchAdmissionConfig>(out var config) && config.RequireAdmissionRoster;
            DynamicBuffer<RECONMatchAdmissionEntry> roster = default;
            bool hasRoster = requireRoster && SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out roster);
            string secret = Environment.GetEnvironmentVariable(RECONAdmissionCredentialVerifier.SecretEnvironmentVariable);
            string matchId = Environment.GetEnvironmentVariable(RECONAdmissionCredentialVerifier.MatchIdEnvironmentVariable);
            string generationText = Environment.GetEnvironmentVariable("RECON_SERVER_GENERATION");
            bool hasServerGeneration = int.TryParse(generationText, out int serverGeneration) && serverGeneration > 0;
            foreach (var (receive, request, requestEntity) in SystemAPI.Query<RefRO<ReceiveRpcCommandRequest>, RefRO<RECONConnectionApprovalRequest>>().WithEntityAccess())
            {
                var connection = receive.ValueRO.SourceConnection;
                bool approved = false;
                RECONApprovedConnection identity = default;
                string playerId = request.ValueRO.UnityPlayerId.ToString();
                string token = request.ValueRO.AdmissionCredential.ToString();
                if (hasRoster && hasServerGeneration && state.EntityManager.Exists(connection) &&
                    RECONAdmissionCredentialVerifier.IsValid(secret, matchId, serverGeneration,
                        playerId, request.ValueRO.ExpiresAtUnixSeconds, token))
                {
                    for (int i = 0; i < roster.Length; i++)
                    {
                        var entry = roster[i];
                        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                        bool reconnect = entry.HasEverSpawned && entry.ReconnectAttempts > 0;
                        bool expired = reconnect && (entry.ReconnectExpiresAtUnixSeconds <= 0 || now > entry.ReconnectExpiresAtUnixSeconds);
                        bool pendingConnectionAlive = entry.PendingConnectionEntity != Entity.Null &&
                            state.EntityManager.Exists(entry.PendingConnectionEntity);
                        if (entry.PendingConnectionEntity != Entity.Null && !pendingConnectionAlive)
                        {
                            entry.PendingConnectionEntity = Entity.Null;
                            entry.CredentialConsumed = false;
                            entry.ApprovalStartedAtUnixSeconds = 0;
                            roster[i] = entry;
                        }
                        bool recoveryUnavailable = reconnect && (!entry.HasRecoverySnapshot || entry.RecoveryWasEliminated);
                        if (entry.CredentialConsumed || pendingConnectionAlive || entry.NetworkId != 0 ||
                            !entry.IsAdmitted || entry.SquadId <= 0 ||
                            (!entry.HasEverSpawned && entry.InitialAdmissionFailures > MaximumInitialAdmissionFailures) ||
                            entry.ReconnectAttempts > 2 || expired || recoveryUnavailable ||
                            !entry.UnityPlayerId.Equals(request.ValueRO.UnityPlayerId)) continue;
                        identity = new RECONApprovedConnection
                        {
                            UnityPlayerId = entry.UnityPlayerId, SquadId = entry.SquadId,
                            RestoreRecovery = reconnect, RecoverySnapshot = entry.RecoverySnapshot,
                            Cosmetics = new RECONPlayerCosmeticState { OperatorSkinId=entry.OperatorSkinId, WeaponSkinId=entry.WeaponSkinId, ParachuteId=entry.ParachuteId, BannerId=entry.BannerId, EmblemId=entry.EmblemId }
                        };
                        entry.CredentialConsumed = true;
                        entry.PendingConnectionEntity = connection;
                        entry.ApprovalStartedAtUnixSeconds = now;
                        roster[i] = entry; approved = true; break;
                    }
                }
                if (approved)
                {
                    ecb.AddComponent(connection, new ConnectionApproved());
                    ecb.AddComponent(connection, identity);
                }
                else if (state.EntityManager.Exists(connection)) ecb.AddComponent<NetworkStreamRequestDisconnect>(connection);
                ecb.DestroyEntity(requestEntity);
            }
            ecb.Playback(state.EntityManager); ecb.Dispose();
        }
    }
}