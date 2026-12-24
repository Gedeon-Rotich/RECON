using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>Plays local 3D explosion audio when a replicated grenade enters its exploded state.</summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct RECONClientGrenadeAudioSystem : ISystem
    {
        private NativeParallelHashMap<Entity, int> observedSequences;

        public void OnCreate(ref SystemState state)
        {
            observedSequences = new NativeParallelHashMap<Entity, int>(64, Allocator.Persistent);
        }

        public void OnDestroy(ref SystemState state)
        {
            if (observedSequences.IsCreated) observedSequences.Dispose();
        }

        public void OnUpdate(ref SystemState state)
        {
            var tracked = observedSequences.GetKeyArray(Allocator.Temp);
            for (int i = 0; i < tracked.Length; i++)
                if (!state.EntityManager.Exists(tracked[i]))
                    observedSequences.Remove(tracked[i]);
            tracked.Dispose();

            foreach (var (grenade, transform, entity) in
                     SystemAPI.Query<RefRO<RECONGrenade>, RefRO<LocalTransform>>()
                         .WithEntityAccess())
            {
                int sequence = grenade.ValueRO.ExplosionSequence;
                if (!observedSequences.TryGetValue(entity, out int previous))
                {
                    // Establish a baseline so relevancy entry never replays an old explosion.
                    observedSequences.TryAdd(entity, sequence);
                    continue;
                }

                if (grenade.ValueRO.Exploded && sequence != previous)
                {
                    var p = transform.ValueRO.Position;
                    if (grenade.ValueRO.GrenadeType == 2)
                        RECONWorldAudioEmitter.PlaySmokeAt(new Vector3(p.x, p.y, p.z), grenade.ValueRO.BlastRadius, grenade.ValueRO.SmokeDuration);
                    else if (grenade.ValueRO.GrenadeType == 3)
                        RECONWorldAudioEmitter.PlayFlashbangAt(new Vector3(p.x, p.y, p.z));
                    else
                        RECONWorldAudioEmitter.PlayExplosionAt(new Vector3(p.x, p.y, p.z));
                }
                observedSequences[entity] = sequence;
            }
        }
    }
}