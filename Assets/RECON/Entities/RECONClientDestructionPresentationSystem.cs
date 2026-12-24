using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>Plays one local destruction effect per replicated structure destruction event.</summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct RECONClientDestructionPresentationSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            foreach (var (propRef, transform) in
                     SystemAPI.Query<RefRW<RECONDestructible>, RefRO<LocalTransform>>())
            {
                var prop = propRef.ValueRW;
                if (!prop.IsDestroyed || prop.Kind == 4 ||
                    prop.ClientPresentedSequence == prop.DestructionSequence)
                    continue;

                prop.ClientPresentedSequence = prop.DestructionSequence;
                propRef.ValueRW = prop;
                var p = transform.ValueRO.Position;
                RECONWorldAudioEmitter.PlayDestructionAt(
                    prop.Kind, new Vector3(p.x, p.y, p.z));
            }
        }
    }
}