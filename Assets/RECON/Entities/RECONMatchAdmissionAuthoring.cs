using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Server-only admission policy for a dedicated match. In production, require the trusted
    /// allocator/backend adapter to populate the roster before accepting player entry RPCs.
    /// </summary>
    public struct RECONMatchAdmissionConfig : IComponentData
    {
        public bool RequireAdmissionRoster;
    }

    /// <summary>
    /// Server-owned mapping from a connected Netcode NetworkId to a validated party squad.
    /// Populate this buffer only after authenticating the connection against the allocation roster.
    /// </summary>
    [InternalBufferCapacity(100)]
    public struct RECONMatchAdmissionEntry : IBufferElementData
    {
        public int NetworkId; // assigned only after Netcode connection approval
        public int SquadId;
        public bool IsAdmitted;
        public bool CredentialConsumed;
        public FixedString64Bytes UnityPlayerId;
        public FixedString512Bytes AdmissionToken;
    }

    [DisallowMultipleComponent]
    public sealed class RECONMatchAdmissionAuthoring : MonoBehaviour
    {
        [Tooltip("Enable for production dedicated servers. A connection without a trusted roster entry will not spawn.")]
        [SerializeField] private bool requireAdmissionRoster = true;

        private sealed class Baker : Baker<RECONMatchAdmissionAuthoring>
        {
            public override void Bake(RECONMatchAdmissionAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new RECONMatchAdmissionConfig
                {
                    RequireAdmissionRoster = authoring.requireAdmissionRoster
                });
                AddBuffer<RECONMatchAdmissionEntry>(entity);
            }
        }
    }
}
