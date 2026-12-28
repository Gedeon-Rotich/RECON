using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    public struct RECONMatchAdmissionConfig : IComponentData { public bool RequireAdmissionRoster; }
    public struct RECONAdmissionRosterStatus : IComponentData
    {
        public byte State; // 0 waiting, 1 loading, 2 ready/listening, 3 failed
        public int PlayerCount;
    }

    /// <summary>Server-only last-known gameplay state; never populated from client data.</summary>
    [System.Serializable]
    public struct RECONPlayerRecoverySnapshot
    {
        public RECONPlayerVitals Vitals;
        public RECONWeaponInventory Inventory;
        public RECONCombatStats CombatStats;
        public RECONWeaponState WeaponState;
        public RECONPlayerMovementState Movement;
        public LocalTransform Transform;
    }

    /// <summary>Server-only control and restored lifecycle state for durable checkpoints.</summary>
    public struct RECONMatchCheckpointControl : IComponentData
    {
        public bool RestorePending;
        public bool RestoreBarrierActive;
        public bool CompletionCheckpointDeleted;
        public long RestoreBarrierDeadlineUnixSeconds;
        public int Sequence;
        public double LastSaveElapsed;
        public RECONMatchRuntime RestoredRuntime;
    }

    [InternalBufferCapacity(0)]
    public struct RECONMatchAdmissionEntry : IBufferElementData
    {
        public int NetworkId;
        public int SquadId;
        public int OperatorSkinId;
        public int WeaponSkinId;
        public int ParachuteId;
        public int BannerId;
        public int EmblemId;
        public bool IsAdmitted;
        public bool CredentialConsumed;
        public Entity PendingConnectionEntity;
        public byte InitialAdmissionFailures;
        public byte ReconnectAttempts;
        public long ReconnectExpiresAtUnixSeconds;
        public long ApprovalStartedAtUnixSeconds;
        public bool HasEverSpawned;
        public FixedString64Bytes UnityPlayerId;
        public bool HasRecoverySnapshot;
        public bool RecoveryWasEliminated;
        public RECONPlayerRecoverySnapshot RecoverySnapshot;
    }

    /// <summary>Server-only immutable result identity and winner mapping for this match.</summary>
    public struct RECONMatchResultSummary : IComponentData
    {
        public bool Captured;
        public int MatchSequence;
        public int WinnerNetworkId;
        public FixedString64Bytes WinnerUnityPlayerId;
        public int AlivePlayers;
        public int ParticipantsAtStart;
        public int ParticipantCount;
        public long CapturedAtUnixSeconds;
    }

    /// <summary>One authoritative per-player match record; placement is calculated from server survival and squad results.</summary>
    [InternalBufferCapacity(0)]
    public struct RECONMatchParticipantResult : IBufferElementData
    {
        public FixedString64Bytes UnityPlayerId;
        public int SquadId;
        public int NetworkIdAtCapture;
        public int Kills;
        public float DamageDealt;
        public float DamageReceived;
        public int EliminationSequence;
        public bool WasEliminated;
        public bool WasConnectedAtCapture;
        public bool IsWinner;
        public int Placement;
    }

    [DisallowMultipleComponent]
    public sealed class RECONMatchAdmissionAuthoring : MonoBehaviour
    {
        [SerializeField] private bool requireAdmissionRoster = true;
        private sealed class Baker : Baker<RECONMatchAdmissionAuthoring>
        {
            public override void Bake(RECONMatchAdmissionAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new RECONMatchAdmissionConfig { RequireAdmissionRoster = authoring.requireAdmissionRoster });
                AddBuffer<RECONMatchAdmissionEntry>(entity);
                AddComponent<RECONAdmissionRosterStatus>(entity);
                AddComponent<RECONMatchCheckpointControl>(entity);
                AddComponent<RECONMatchResultSummary>(entity);
                AddBuffer<RECONMatchParticipantResult>(entity);
            }
        }
    }
}