using System;
using System.Security.Cryptography;
using System.Text;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

namespace RECON.Entities
{
    /// <summary>
    /// Short-lived HMAC credential issued by RECONAdmissionCredential Cloud Code.
    /// The player ID is checked against the trusted Matchmaker roster before approval.
    /// </summary>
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
    }

    /// <summary>Client-side bridge populated only from the authenticated Cloud Code response.</summary>
    public static class RECONConnectionCredentials
    {
        private static FixedString64Bytes playerId;
        private static FixedString128Bytes credential;
        private static long expiresAtUnixSeconds;

        public static void SetAdmissionCredential(string authenticatedPlayerId, string token, long expiry)
        {
            playerId = string.IsNullOrWhiteSpace(authenticatedPlayerId)
                ? default : new FixedString64Bytes(authenticatedPlayerId);
            credential = string.IsNullOrWhiteSpace(token)
                ? default : new FixedString128Bytes(token);
            expiresAtUnixSeconds = expiry;
        }

        public static void Consume(out FixedString64Bytes authenticatedPlayerId,
            out FixedString128Bytes token, out long expiry)
        {
            authenticatedPlayerId = playerId;
            token = credential;
            expiry = expiresAtUnixSeconds;
            Clear();
        }

        public static void Clear()
        {
            playerId = default;
            credential = default;
            expiresAtUnixSeconds = 0;
        }
    }

    /// <summary>Shared signing contract. Secret is injected only into Cloud Code and server environments.</summary>
    public static class RECONAdmissionCredentialVerifier
    {
        public const string SecretEnvironmentVariable = "RECON_ADMISSION_HMAC_SECRET";
        public const string MatchIdEnvironmentVariable = "MATCH_ID";
        public const long MaximumCredentialLifetimeSeconds = 600;

        public static bool IsValid(string secret, string matchId, string playerId,
            long expiryUnixSeconds, string suppliedCredential)
        {
            if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32 ||
                string.IsNullOrWhiteSpace(matchId) || string.IsNullOrWhiteSpace(playerId) ||
                string.IsNullOrWhiteSpace(suppliedCredential))
                return false;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (expiryUnixSeconds <= now || expiryUnixSeconds > now + MaximumCredentialLifetimeSeconds)
                return false;

            string payload = "recon-admission-v1|" + matchId + "|" + playerId + "|" +
                expiryUnixSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byte[] key = Encoding.UTF8.GetBytes(secret);
            byte[] data = Encoding.UTF8.GetBytes(payload);
            byte[] digest;
            using (var hmac = new HMACSHA256(key))
                digest = hmac.ComputeHash(data);

            string signature = Convert.ToBase64String(digest).TrimEnd('=')
                .Replace('+', '-').Replace('/', '_');
            string expected = "v1." + expiryUnixSeconds.ToString(
                System.Globalization.CultureInfo.InvariantCulture) + "." + signature;

            if (expected.Length != suppliedCredential.Length) return false;
            int difference = 0;
            for (int i = 0; i < expected.Length; i++)
                difference |= expected[i] ^ suppliedCredential[i];
            return difference == 0;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ThinClientSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [CreateAfter(typeof(RpcSystem))]
    public partial struct RECONClientConnectionApprovalSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RpcCollection>();
            state.RequireForUpdate<NetworkStreamDriver>();
        }

        public void OnUpdate(ref SystemState state)
        {
            // Netcode requires approval to be enabled on the client before Connect is called.
            var driverQuery = state.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<NetworkStreamDriver>());
            if (!driverQuery.IsEmptyIgnoreFilter)
                driverQuery.GetSingletonRW<NetworkStreamDriver>().ValueRW.RequireConnectionApproval = true;
            driverQuery.Dispose();

            var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (_, entity) in SystemAPI.Query<RefRO<NetworkStreamConnection>>()
                         .WithNone<NetworkId, RECONApprovalStarted>().WithEntityAccess())
            {
                RECONConnectionCredentials.Consume(out var playerId, out var credential, out var expiry);
                var request = ecb.CreateEntity();
                ecb.AddComponent(request, new RECONConnectionApprovalRequest
                {
                    UnityPlayerId = playerId,
                    AdmissionCredential = credential,
                    ExpiresAtUnixSeconds = expiry
                });
                ecb.AddComponent<SendRpcCommandRequest>(request);
                ecb.AddComponent<RECONApprovalStarted>(entity);
            }
            ecb.Playback(state.EntityManager);
            ecb.Dispose();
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
            if (!SystemAPI.TryGetSingleton<RECONAdmissionRosterStatus>(out var rosterStatus) || rosterStatus.State != 2)
                return;

            var ecb = new EntityCommandBuffer(Allocator.Temp);
            bool requireRoster = SystemAPI.TryGetSingleton<RECONMatchAdmissionConfig>(out var admissionConfig) &&
                admissionConfig.RequireAdmissionRoster;
            DynamicBuffer<RECONMatchAdmissionEntry> roster = default;
            bool hasRoster = requireRoster &&
                SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out roster);

            string secret = Environment.GetEnvironmentVariable(
                RECONAdmissionCredentialVerifier.SecretEnvironmentVariable);
            string matchId = Environment.GetEnvironmentVariable(
                RECONAdmissionCredentialVerifier.MatchIdEnvironmentVariable);

            foreach (var (receive, request, requestEntity) in SystemAPI
                         .Query<RefRO<ReceiveRpcCommandRequest>, RefRO<RECONConnectionApprovalRequest>>()
                         .WithEntityAccess())
            {
                var connection = receive.ValueRO.SourceConnection;
                bool approved = false;
                RECONApprovedConnection identity = default;
                string playerId = request.ValueRO.UnityPlayerId.ToString();
                string suppliedCredential = request.ValueRO.AdmissionCredential.ToString();

                if (hasRoster && state.EntityManager.Exists(connection) &&
                    RECONAdmissionCredentialVerifier.IsValid(secret, matchId, playerId,
                        request.ValueRO.ExpiresAtUnixSeconds, suppliedCredential))
                {
                    for (int i = 0; i < roster.Length; i++)
                    {
                        var entry = roster[i];
                        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                        bool reconnectExpired = entry.ReconnectAttempts > 0 &&
                            (entry.ReconnectExpiresAtUnixSeconds <= 0 ||
                             now > entry.ReconnectExpiresAtUnixSeconds);
                        if (entry.CredentialConsumed || entry.NetworkId != 0 || !entry.IsAdmitted ||
                            entry.SquadId <= 0 || entry.ReconnectAttempts > 2 || reconnectExpired ||
                            !entry.UnityPlayerId.Equals(request.ValueRO.UnityPlayerId))
                            continue;

                        identity = new RECONApprovedConnection
                        {
                            UnityPlayerId = entry.UnityPlayerId,
                            SquadId = entry.SquadId
                        };
                        entry.CredentialConsumed = true;
                        roster[i] = entry;
                        approved = true;
                        break;
                    }
                }

                if (approved)
                {
                    ecb.AddComponent(connection, new ConnectionApproved());
                    ecb.AddComponent(connection, identity);
                }
                else if (state.EntityManager.Exists(connection))
                {
                    ecb.AddComponent<NetworkStreamRequestDisconnect>(connection);
                }

                ecb.DestroyEntity(requestEntity);
            }

            ecb.Playback(state.EntityManager);
            ecb.Dispose();
        }
    }
}
