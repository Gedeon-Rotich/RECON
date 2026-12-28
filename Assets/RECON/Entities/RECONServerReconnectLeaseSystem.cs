using System;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

namespace RECON.Entities
{
    /// <summary>
    /// Opens bounded reconnect windows when a spawned player's transport disappears and
    /// releases approvals that never reach player spawn.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [UpdateAfter(typeof(RECONGoInGameServerSystem))]
    [UpdateBefore(typeof(RECONServerConnectionApprovalSystem))]
    public partial struct RECONServerReconnectLeaseSystem : ISystem
    {
        public const int ReconnectGraceSeconds = 60;
        public const int ApprovedSpawnTimeoutSeconds = 15;
        public const byte MaximumReconnectAttempts = 2;
        public const byte MaximumInitialAdmissionFailures = RECONAdmissionCredentialVerifier.MaximumInitialAdmissionFailures;

        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RECONAdmissionRosterStatus>();

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<RECONAdmissionRosterStatus>(out var status) || status.State != 2 ||
                !SystemAPI.TryGetSingletonBuffer<RECONMatchAdmissionEntry>(out var roster)) return;

            var connectionQuery = SystemAPI.QueryBuilder().WithAll<NetworkId>().Build();
            using var activeNetworkIds = connectionQuery.ToComponentDataArray<NetworkId>(Allocator.Temp);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            for (int i = 0; i < roster.Length; i++)
            {
                var entry = roster[i];
                if (!entry.IsAdmitted) continue;

                // Approval happens before NetworkId assignment and before the GoInGame RPC.
                // If that connection vanishes or never spawns, release the consumed credential.
                if (entry.NetworkId == 0 && entry.CredentialConsumed &&
                    entry.ApprovalStartedAtUnixSeconds > 0 &&
                    now - entry.ApprovalStartedAtUnixSeconds > ApprovedSpawnTimeoutSeconds)
                {
                    entry.ApprovalStartedAtUnixSeconds = 0;
                    entry.CredentialConsumed = false;
                    entry.PendingConnectionEntity = Entity.Null;
                    if (entry.HasEverSpawned)
                    {
                        entry.ReconnectAttempts++;
                        if (entry.ReconnectAttempts > MaximumReconnectAttempts)
                        {
                            entry.IsAdmitted = false;
                            entry.RecoveryWasEliminated = true;
                            entry.ReconnectExpiresAtUnixSeconds = 0;
                        }
                        else
                        {
                            entry.ReconnectExpiresAtUnixSeconds = now + ReconnectGraceSeconds;
                        }
                    }
                    else
                    {
                        // Bound pre-spawn admission failures too; otherwise a client could
                        // repeatedly consume fresh credentials without ever completing GoInGame.
                        entry.InitialAdmissionFailures++;
                        if (entry.InitialAdmissionFailures > MaximumInitialAdmissionFailures)
                            entry.IsAdmitted = false;
                    }
                    roster[i] = entry;
                    continue;
                }

                if (entry.NetworkId > 0)
                {
                    bool connectionStillExists = false;
                    for (int n = 0; n < activeNetworkIds.Length; n++)
                    {
                        if (activeNetworkIds[n].Value != entry.NetworkId) continue;
                        connectionStillExists = true;
                        break;
                    }

                    if (!connectionStillExists)
                    {
                        entry.NetworkId = 0;
                        entry.PendingConnectionEntity = Entity.Null;
                        entry.ReconnectAttempts++;
                        entry.CredentialConsumed = false;
                        entry.ApprovalStartedAtUnixSeconds = 0;
                        if (entry.ReconnectAttempts > MaximumReconnectAttempts)
                        {
                            entry.IsAdmitted = false;
                            entry.RecoveryWasEliminated = true;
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
                    entry.IsAdmitted = false;
                    entry.RecoveryWasEliminated = true;
                    entry.CredentialConsumed = true;
                    entry.PendingConnectionEntity = Entity.Null;
                    entry.ApprovalStartedAtUnixSeconds = 0;
                    entry.ReconnectExpiresAtUnixSeconds = 0;
                    roster[i] = entry;
                }
            }
        }
    }
}