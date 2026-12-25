using System;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

namespace RECON.Entities
{
    /// <summary>
    /// Opens a short, bounded reconnect window when an admitted player's transport connection
    /// disappears. The player must obtain a fresh match-bound HMAC credential to re-enter.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [UpdateAfter(typeof(RECONGoInGameServerSystem))]
    [UpdateBefore(typeof(RECONServerConnectionApprovalSystem))]
    public partial struct RECONServerReconnectLeaseSystem : ISystem
    {
        public const int ReconnectGraceSeconds = 60;
        public const byte MaximumReconnectAttempts = 2;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RECONAdmissionRosterStatus>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<RECONAdmissionRosterStatus>(out var status) || status.State != 2)
                return;
            if (!SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out var roster))
                return;

            var connectionQuery = SystemAPI.QueryBuilder()
                .WithAll<NetworkId>()
                .Build();
            using var activeNetworkIds = connectionQuery.ToComponentDataArray<NetworkId>(Allocator.Temp);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            for (int i = 0; i < roster.Length; i++)
            {
                var entry = roster[i];
                if (!entry.IsAdmitted)
                    continue;

                // A positive NetworkId means this roster member was connected and spawned.
                // If Netcode no longer has that connection entity, start the reconnect lease.
                if (entry.NetworkId > 0)
                {
                    bool connectionStillExists = false;
                    for (int n = 0; n < activeNetworkIds.Length; n++)
                    {
                        if (activeNetworkIds[n].Value != entry.NetworkId)
                            continue;
                        connectionStillExists = true;
                        break;
                    }

                    if (!connectionStillExists)
                    {
                        entry.NetworkId = 0;
                        entry.ReconnectAttempts++;
                        entry.CredentialConsumed = false;
                        if (entry.ReconnectAttempts > MaximumReconnectAttempts)
                        {
                            entry.IsAdmitted = false;
                            entry.ReconnectExpiresAtUnixSeconds = 0;
                        }
                        else
                        {
                            entry.ReconnectExpiresAtUnixSeconds = now + ReconnectGraceSeconds;
                        }
                        roster[i] = entry;
                        continue;
                    }
                }

                if (entry.ReconnectAttempts > 0 && entry.ReconnectExpiresAtUnixSeconds > 0 &&
                    now > entry.ReconnectExpiresAtUnixSeconds)
                {
                    // Expired leases are revoked, not left available for a later replay.
                    entry.IsAdmitted = false;
                    entry.CredentialConsumed = true;
                    entry.ReconnectExpiresAtUnixSeconds = 0;
                    roster[i] = entry;
                }
            }
        }
    }
}
