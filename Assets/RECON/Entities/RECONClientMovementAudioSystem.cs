using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Client-only movement audio driven by observed replicated Ghost movement.
    /// All sounds are presentation-only and never influence movement or combat.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct RECONClientMovementAudioSystem : ISystem
    {
        private struct MovementPlaybackState
        {
            public float3 LastPosition;
            public float StepDistance;
            public bool WasGrounded;
            public bool Initialized;
        }

        private NativeParallelHashMap<Entity, MovementPlaybackState> playback;

        public void OnCreate(ref SystemState state)
        {
            playback = new NativeParallelHashMap<Entity, MovementPlaybackState>(128, Allocator.Persistent);
        }

        public void OnDestroy(ref SystemState state)
        {
            if (playback.IsCreated) playback.Dispose();
        }

        public void OnUpdate(ref SystemState state)
        {
            var tracked = playback.GetKeyArray(Allocator.Temp);
            for (int i = 0; i < tracked.Length; i++)
                if (!state.EntityManager.Exists(tracked[i])) playback.Remove(tracked[i]);
            tracked.Dispose();

            foreach (var (transform, movement, entity) in
                SystemAPI.Query<RefRO<LocalTransform>, RefRO<RECONPlayerMovementState>>()
                    .WithAll<RECONPlayerTag>().WithEntityAccess())
            {
                float3 position = transform.ValueRO.Position;
                bool grounded = movement.ValueRO.IsGrounded;
                bool crouching = movement.ValueRO.IsCrouching;
                if (!playback.TryGetValue(entity, out var previous) || !previous.Initialized)
                {
                    playback[entity] = new MovementPlaybackState
                    {
                        LastPosition = position,
                        StepDistance = 0f,
                        WasGrounded = grounded,
                        Initialized = true
                    };
                    continue;
                }

                float3 delta = position - previous.LastPosition;
                delta.y = 0f;
                float distance = math.length(delta);
                previous.StepDistance += distance;

                if (previous.WasGrounded && !grounded &&
                    movement.ValueRO.VerticalVelocity > 0.5f)
                    RECONWorldAudioEmitter.PlayJumpAt(ToVector3(position));

                if (!previous.WasGrounded && grounded)
                    RECONWorldAudioEmitter.PlayLandingAt(ToVector3(position));

                if (grounded && distance > 0.001f)
                {
                    float stepThreshold = crouching ? 1.05f : 1.55f;
                    float observedSpeed = distance / math.max(0.0001f, SystemAPI.Time.DeltaTime);
                    bool sprinting = !crouching && observedSpeed > 5.4f;
                    if (previous.StepDistance >= stepThreshold)
                    {
                        RECONWorldAudioEmitter.PlayMovementStepAt(ToVector3(position), sprinting, crouching);
                        previous.StepDistance = 0f;
                    }
                }
                else if (!grounded)
                {
                    previous.StepDistance = 0f;
                }

                previous.LastPosition = position;
                previous.WasGrounded = grounded;
                playback[entity] = previous;
            }
        }

        private static Vector3 ToVector3(float3 value) => new Vector3(value.x, value.y, value.z);
    }
}