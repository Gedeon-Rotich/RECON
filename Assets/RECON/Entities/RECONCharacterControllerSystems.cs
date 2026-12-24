namespace RECON.Entities
{
using Unity.Burst;
using Unity.Entities;
using Unity.Physics;
using Unity.Transforms;
using Unity.CharacterController;
using Unity.Burst.Intrinsics;

[UpdateInGroup(typeof(KinematicCharacterPhysicsUpdateGroup))]
[BurstCompile]
public partial struct RECONCharacterPhysicsUpdateSystem : ISystem
{
    EntityQuery m_CharacterQuery;
    RECONCharacterUpdateContext m_Context;
    KinematicCharacterUpdateContext m_BaseContext;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        m_CharacterQuery = KinematicCharacterUtilities.GetBaseCharacterQueryBuilder()
            .WithAll<RECONCharacterControllerSettings, RECONCharacterControllerControl>()
            .Build(ref state);

        m_Context = new RECONCharacterUpdateContext();
        m_Context.OnSystemCreate(ref state);
        m_BaseContext = new KinematicCharacterUpdateContext();
        m_BaseContext.OnSystemCreate(ref state);

        state.RequireForUpdate(m_CharacterQuery);
        state.RequireForUpdate<PhysicsWorldSingleton>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        m_Context.OnSystemUpdate(ref state);
        m_BaseContext.OnSystemUpdate(ref state, SystemAPI.Time, SystemAPI.GetSingleton<PhysicsWorldSingleton>());

        RECONCharacterPhysicsUpdateJob job = new RECONCharacterPhysicsUpdateJob
        {
            Context = m_Context,
            BaseContext = m_BaseContext,
        };
        job.ScheduleParallel();
    }

    [BurstCompile]
    [WithAll(typeof(Simulate))]
    public partial struct RECONCharacterPhysicsUpdateJob : IJobEntity, IJobEntityChunkBeginEnd
    {
        public RECONCharacterUpdateContext Context;
        public KinematicCharacterUpdateContext BaseContext;

        public void Execute(
            Entity entity,
            RefRW<LocalTransform> localTransform,
            RefRW<KinematicCharacterProperties> characterProperties,
            RefRW<KinematicCharacterBody> characterBody,
            RefRW<PhysicsCollider> physicsCollider,
            RefRW<RECONCharacterControllerSettings> characterComponent,
            RefRW<RECONCharacterControllerControl> characterControl,
            DynamicBuffer<KinematicCharacterHit> characterHitsBuffer,
            DynamicBuffer<StatefulKinematicCharacterHit> statefulHitsBuffer,
            DynamicBuffer<KinematicCharacterDeferredImpulse> deferredImpulsesBuffer,
            DynamicBuffer<KinematicVelocityProjectionHit> velocityProjectionHits)
        {
            var characterProcessor = new RECONCharacterControllerProcessor()
            {
                CharacterDataAccess = new KinematicCharacterDataAccess(

                    entity,
                    localTransform,
                    characterProperties,
                    characterBody,
                    physicsCollider,
                    characterHitsBuffer,
                    statefulHitsBuffer,
                    deferredImpulsesBuffer,
                    velocityProjectionHits
                ),
                CharacterComponent = characterComponent,
                CharacterControl = characterControl
            };

            characterProcessor.PhysicsUpdate(ref Context, ref BaseContext);
        }

        public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            BaseContext.EnsureCreationOfTmpCollections();
            return true;
        }

        public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
        { }
    }
}

[UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
[UpdateAfter(typeof(PredictedFixedStepSimulationSystemGroup))]
[UpdateAfter(typeof(RECONCharacterControllerInputSystem))]
[UpdateBefore(typeof(TransformSystemGroup))]
[BurstCompile]
public partial struct RECONCharacterVariableUpdateSystem : ISystem
{
    EntityQuery m_CharacterQuery;
    RECONCharacterUpdateContext m_Context;
    KinematicCharacterUpdateContext m_BaseContext;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<PhysicsWorldSingleton>();
        m_CharacterQuery = KinematicCharacterUtilities.GetBaseCharacterQueryBuilder()
            .WithAll<
                RECONCharacterControllerSettings,
                RECONCharacterControllerControl>()
            .Build(ref state);

        m_Context = new RECONCharacterUpdateContext();
        m_Context.OnSystemCreate(ref state);
        m_BaseContext = new KinematicCharacterUpdateContext();
        m_BaseContext.OnSystemCreate(ref state);

        state.RequireForUpdate(m_CharacterQuery);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        m_Context.OnSystemUpdate(ref state);
        m_BaseContext.OnSystemUpdate(ref state, SystemAPI.Time, SystemAPI.GetSingleton<PhysicsWorldSingleton>());

        RECONCharacterVariableUpdateJob job = new RECONCharacterVariableUpdateJob
        {
            Context = m_Context,
            BaseContext = m_BaseContext,
        };
        job.ScheduleParallel();
    }

    [BurstCompile]
    [WithAll(typeof(Simulate))]
    public partial struct RECONCharacterVariableUpdateJob : IJobEntity, IJobEntityChunkBeginEnd
    {
        public RECONCharacterUpdateContext Context;
        public KinematicCharacterUpdateContext BaseContext;

        public void Execute(
            Entity entity,
            RefRW<LocalTransform> localTransform,
            RefRW<KinematicCharacterProperties> characterProperties,
            RefRW<KinematicCharacterBody> characterBody,
            RefRW<PhysicsCollider> physicsCollider,
            RefRW<RECONCharacterControllerSettings> characterComponent,
            RefRW<RECONCharacterControllerControl> characterControl,
            DynamicBuffer<KinematicCharacterHit> characterHitsBuffer,
            DynamicBuffer<StatefulKinematicCharacterHit> statefulHitsBuffer,
            DynamicBuffer<KinematicCharacterDeferredImpulse> deferredImpulsesBuffer,
            DynamicBuffer<KinematicVelocityProjectionHit> velocityProjectionHits)
        {
            var characterProcessor = new RECONCharacterControllerProcessor()
            {
                CharacterDataAccess = new KinematicCharacterDataAccess(

                    entity,
                    localTransform,
                    characterProperties,
                    characterBody,
                    physicsCollider,
                    characterHitsBuffer,
                    statefulHitsBuffer,
                    deferredImpulsesBuffer,
                    velocityProjectionHits
                ),
                CharacterComponent = characterComponent,
                CharacterControl = characterControl
            };

            characterProcessor.VariableUpdate(ref Context, ref BaseContext);
        }

        public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            BaseContext.EnsureCreationOfTmpCollections();
            return true;
        }

        public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
        { }
    }
}

}
