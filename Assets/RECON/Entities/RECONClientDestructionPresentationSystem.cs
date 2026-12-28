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
            RECONDestructibleVisualRegistry.BeginFrame();
            foreach (var (propRef, transform, entity) in
                     SystemAPI.Query<RefRW<RECONDestructible>, RefRO<LocalTransform>>()
                         .WithEntityAccess())
            {
                var prop = propRef.ValueRW;
                var p = transform.ValueRO.Position;
                var position = new Vector3(p.x, p.y, p.z);
                var q = transform.ValueRO.Rotation.value;
                var rotation = new Quaternion(q.x, q.y, q.z, q.w);
                RECONDestructibleVisualRegistry.MarkSeen(entity);
                RECONDestructibleVisualRegistry.PresentInitial(entity, prop.Kind,
                    prop.DamageStage, prop.IsDestroyed, position, rotation, transform.ValueRO.Scale);

                // Baseline on first observation so late joiners do not replay old damage.
                if (!prop.ClientHasPresentedDamage)
                {
                    prop.ClientHasPresentedDamage = true;
                    prop.ClientPresentedDamageSequence = prop.DamageSequence;
                    prop.ClientPresentedSequence = prop.DestructionSequence;
                    propRef.ValueRW = prop;
                    continue;
                }

                if (prop.DamageSequence != prop.ClientPresentedDamageSequence)
                {
                    prop.ClientPresentedDamageSequence = prop.DamageSequence;
                    RECONWorldAudioEmitter.PlayPropDamageAt(
                        prop.SurfaceMaterial, prop.DamageStage, position);
                    RECONDestructibleVisualRegistry.PresentDamage(entity, prop.Kind,
                        prop.DamageStage, position, rotation, transform.ValueRO.Scale);
                }

                if (prop.IsDestroyed && prop.Kind != 4 &&
                    prop.ClientPresentedSequence != prop.DestructionSequence)
                {
                    prop.ClientPresentedSequence = prop.DestructionSequence;
                    if (prop.SurfaceMaterial == 2 || prop.Kind == 3)
                        RECONWorldAudioEmitter.PlayGlassShatterAt(position);
                    else if (prop.Kind == 2)
                        RECONWorldAudioEmitter.PlayDoorHingeBreakAt(position);
                    else
                        RECONWorldAudioEmitter.PlayStructuralCollapseAt(prop.Kind, position);
                    RECONDestructibleVisualRegistry.PresentDestroyed(entity, prop.Kind,
                        position, rotation, transform.ValueRO.Scale);
                }
                propRef.ValueRW = prop;
            }
            foreach (var (deployableRef, transform) in
                     SystemAPI.Query<RefRW<RECONDeployable>, RefRO<LocalTransform>>())
            {
                var deployable = deployableRef.ValueRW;
                if (deployable.Kind != 2)
                    continue;
                if (!deployable.ClientHasPresentedDamage)
                {
                    deployable.ClientHasPresentedDamage = true;
                    deployable.ClientPresentedDamageSequence = deployable.DamageSequence;
                    deployableRef.ValueRW = deployable;
                    continue;
                }
                if (deployable.DamageSequence == deployable.ClientPresentedDamageSequence)
                    continue;
                deployable.ClientPresentedDamageSequence = deployable.DamageSequence;
                var position = transform.ValueRO.Position;
                RECONWorldAudioEmitter.PlayPropDamageAt(1, deployable.DamageStage,
                    new Vector3(position.x, position.y, position.z));
                deployableRef.ValueRW = deployable;
            }
            RECONDestructibleVisualRegistry.EndFrame();
        }
    }
}