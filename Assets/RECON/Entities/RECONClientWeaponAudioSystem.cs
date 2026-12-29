using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Converts replicated shot, reload and impact events from all player Ghosts
    /// into local 3D audio. This presentation system never changes gameplay state.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct RECONClientWeaponAudioSystem : ISystem
    {
        private struct PlaybackState
        {
            public int ShotSequence;
            public int ImpactSequence;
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
                var currentPosition = new Vector3(position.x, position.y, position.z);

                if (!playbackByGhost.TryGetValue(entity, out var previous))
                {
                    // Baseline prevents old combat sounds from replaying on join or Ghost relevancy entry.
                    playbackByGhost.TryAdd(entity, new PlaybackState
                    {
                        ShotSequence = current.ShotSequence,
                        ImpactSequence = current.ImpactSequence,
                        IsReloading = current.IsReloading
                    });
                    continue;
                }

                if (current.ShotSequence != previous.ShotSequence)
                    RECONWorldAudioEmitter.PlayWeaponFireAt(current.ShotWeaponType, currentPosition);

                if (current.IsReloading && !previous.IsReloading)
                    RECONWorldAudioEmitter.PlayReloadAt(current.ShotWeaponType, currentPosition);
                else if (!current.IsReloading && previous.IsReloading)
                    RECONWorldAudioEmitter.PlayReloadCompleteAt(current.ShotWeaponType, currentPosition);

                if (current.ImpactSequence != previous.ImpactSequence)
                {
                    var impactPosition = new Vector3(current.ImpactX, current.ImpactY, current.ImpactZ);
                    RECONWorldAudioEmitter.PlayImpactAt(current.ImpactKind, impactPosition);
                }

                playbackByGhost[entity] = new PlaybackState
                {
                    ShotSequence = current.ShotSequence,
                    ImpactSequence = current.ImpactSequence,
                    IsReloading = current.IsReloading
                };
            }
        }
    }
}