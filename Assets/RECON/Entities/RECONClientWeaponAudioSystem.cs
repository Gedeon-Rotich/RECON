using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Turns replicated weapon state changes from every player Ghost into local 3D audio.
    /// The server remains authoritative; this client-only system never writes Ghost state.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct RECONClientWeaponAudioSystem : ISystem
    {
        private struct PlaybackState
        {
            public int ShotSequence;
            public bool IsReloading;
        }

        private NativeParallelHashMap<Entity, PlaybackState> playbackByGhost;

        public void OnCreate(ref SystemState state)
        {
            playbackByGhost = new NativeParallelHashMap<Entity, PlaybackState>(128, Allocator.Persistent);
        }

        public void OnDestroy(ref SystemState state)
        {
            if (playbackByGhost.IsCreated) playbackByGhost.Dispose();
        }

        public void OnUpdate(ref SystemState state)
        {
            // Reclaim state for despawned Ghosts so repeated matches cannot grow this map forever.
            var trackedEntities = playbackByGhost.GetKeyArray(Allocator.Temp);
            for (int i = 0; i < trackedEntities.Length; i++)
            {
                if (!state.EntityManager.Exists(trackedEntities[i]))
                    playbackByGhost.Remove(trackedEntities[i]);
            }
            trackedEntities.Dispose();

            foreach (var (weapon, transform, entity) in
                     SystemAPI.Query<RefRO<RECONWeaponState>, RefRO<LocalTransform>>()
                         .WithAll<RECONPlayerTag>()
                         .WithEntityAccess())
            {
                var current = weapon.ValueRO;
                var position = transform.ValueRO.Position;

                if (!playbackByGhost.TryGetValue(entity, out var previous))
                {
                    // Establish a baseline on first observation; do not replay historical events.
                    playbackByGhost.TryAdd(entity, new PlaybackState
                    {
                        ShotSequence = current.ShotSequence,
                        IsReloading = current.IsReloading
                    });
                    continue;
                }

                if (current.ShotSequence != previous.ShotSequence)
                    RECONWorldAudioEmitter.PlayWeaponFireAt(new Vector3(position.x, position.y, position.z));

                if (current.IsReloading && !previous.IsReloading)
                    RECONWorldAudioEmitter.PlayReloadAt(new Vector3(position.x, position.y, position.z));

                playbackByGhost[entity] = new PlaybackState
                {
                    ShotSequence = current.ShotSequence,
                    IsReloading = current.IsReloading
                };
            }
        }
    }
}