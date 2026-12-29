using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Presents spatial audio for replicated door transitions and collected loot.
    /// It does not change server-authoritative interaction or pickup behavior.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct RECONClientWorldInteractionAudioSystem : ISystem
    {
        private NativeParallelHashMap<Entity, bool> doorStates;
        private NativeParallelHashMap<Entity, float3> lootPositions;

        public void OnCreate(ref SystemState state)
        {
            doorStates = new NativeParallelHashMap<Entity, bool>(2048, Allocator.Persistent);
            lootPositions = new NativeParallelHashMap<Entity, float3>(8192, Allocator.Persistent);
        }

        public void OnDestroy(ref SystemState state)
        {
            if (doorStates.IsCreated) doorStates.Dispose();
            if (lootPositions.IsCreated) lootPositions.Dispose();
        }

        public void OnUpdate(ref SystemState state)
        {
            var seenDoors = new NativeParallelHashSet<Entity>(2048, Allocator.Temp);
            foreach (var (door, transform, entity) in
                SystemAPI.Query<RefRO<RECONDestructible>, RefRO<LocalTransform>>()
                    .WithEntityAccess())
            {
                if (door.ValueRO.Kind != 2 || door.ValueRO.IsDestroyed) continue;
                seenDoors.Add(entity);
                if (!doorStates.TryGetValue(entity, out bool previousOpen))
                {
                    doorStates.TryAdd(entity, door.ValueRO.DoorOpen);
                    continue;
                }

                if (previousOpen != door.ValueRO.DoorOpen)
                {
                    float3 p = transform.ValueRO.Position;
                    RECONWorldAudioEmitter.PlayDoorStateAt(door.ValueRO.DoorOpen,
                        new Vector3(p.x, p.y, p.z));
                    doorStates[entity] = door.ValueRO.DoorOpen;
                }
            }

            var doorKeys = doorStates.GetKeyArray(Allocator.Temp);
            for (int i = 0; i < doorKeys.Length; i++)
                if (!seenDoors.Contains(doorKeys[i])) doorStates.Remove(doorKeys[i]);
            doorKeys.Dispose();
            seenDoors.Dispose();

            var seenLoot = new NativeParallelHashSet<Entity>(8192, Allocator.Temp);
            foreach (var (transform, entity) in
                SystemAPI.Query<RefRO<LocalTransform>>().WithAll<RECONLootItem>().WithEntityAccess())
            {
                seenLoot.Add(entity);
                float3 p = transform.ValueRO.Position;
                lootPositions[entity] = p;
            }

            var lootKeys = lootPositions.GetKeyArray(Allocator.Temp);
            for (int i = 0; i < lootKeys.Length; i++)
            {
                Entity entity = lootKeys[i];
                if (seenLoot.Contains(entity)) continue;
                float3 p = lootPositions[entity];
                RECONWorldAudioEmitter.PlayLootPickupAt(new Vector3(p.x, p.y, p.z));
                lootPositions.Remove(entity);
            }
            lootKeys.Dispose();
            seenLoot.Dispose();
        }
    }
}