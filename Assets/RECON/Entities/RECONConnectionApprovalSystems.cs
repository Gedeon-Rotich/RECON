using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

namespace RECON.Entities
{
    /// <summary>
    /// Opaque, short-lived, match-bound admission credential supplied by the authenticated
    /// matchmaking flow. Never put a long-lived account token or service secret here.
    /// </summary>
    public struct RECONConnectionApprovalRequest : IApprovalRpcCommand
    {
        public FixedString512Bytes AdmissionToken;
    }

    /// <summary>Prevents a client from sending duplicate approval RPCs for one transport connection.</summary>
    public struct RECONApprovalStarted : IComponentData { }

    /// <summary>
    /// Server-local identity attached only after a valid credential is matched against the
    /// trusted, server-loaded roster. NetworkId is assigned by Netcode after approval.
    /// </summary>
    public struct RECONApprovedConnection : IComponentData
    {
        public FixedString64Bytes UnityPlayerId;
        public int SquadId;
    }

    /// <summary>
    /// Runtime bridge populated by the authenticated client login/matchmaking flow.
    /// Set the short-lived admission token before connecting to the dedicated server.
    /// </summary>
    public static class RECONConnectionCredentials
    {
        private static FixedString512Bytes admissionToken;
        public static FixedString512Bytes AdmissionToken => admissionToken;
        public static bool HasToken => admissionToken.Length > 0;

        public static void SetAdmissionToken(string token)
        {
            admissionToken = string.IsNullOrWhiteSpace(token)
                ? default
                : new FixedString512Bytes(token);
        }

        public static void Clear()
        {
            admissionToken = default;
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
        }

        public void OnUpdate(ref SystemState state)
        {
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (connection, entity) in SystemAPI.Query<RefRO<NetworkStreamConnection>>()
                         .WithNone<NetworkId, RECONApprovalStarted>().WithEntityAccess())
            {
                var request = ecb.CreateEntity();
                ecb.AddComponent(request, new RECONConnectionApprovalRequest
                {
                    AdmissionToken = RECONConnectionCredentials.AdmissionToken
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
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RpcCollection>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            bool requireRoster = SystemAPI.TryGetSingleton<RECONMatchAdmissionConfig>(out var admissionConfig) && admissionConfig.RequireAdmissionRoster;
            DynamicBuffer<RECONMatchAdmissionEntry> roster = default;
            bool hasRoster = requireRoster && SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out roster);
            foreach (var (receive, request, requestEntity) in SystemAPI
                         .Query<RefRO<ReceiveRpcCommandRequest>, RefRO<RECONConnectionApprovalRequest>>()
                         .WithEntityAccess())
            {
                var connection = receive.ValueRO.SourceConnection;
                bool approved = false;
                RECONApprovedConnection identity = default;

                if (hasRoster && request.ValueRO.AdmissionToken.Length > 0 &&
                    state.EntityManager.Exists(connection))
                {
                    for (int i = 0; i < roster.Length; i++)
                    {
                        var entry = roster[i];
                        if (entry.CredentialConsumed ||
                            entry.AdmissionToken.Length == 0 ||
                            !entry.AdmissionToken.Equals(request.ValueRO.AdmissionToken) ||
                            !entry.IsAdmitted ||
                            entry.SquadId <= 0 ||
                            entry.UnityPlayerId.Length == 0)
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
