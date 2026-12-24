using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>Server-authoritative interaction for destructible door Ghosts (kind 2).</summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerDestructibleSystem))]
    public partial struct RECONServerDoorInteractionSystem : ISystem
    {
        private const float InteractionDistance = 2.5f;
        private const float DoorSwingRadians = 1.57079632679f;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var doorsQuery = state.EntityManager.CreateEntityQuery(
                ComponentType.ReadWrite<RECONDestructible>(),
                ComponentType.ReadWrite<LocalTransform>());
            var doors = doorsQuery.ToEntityArray(Allocator.Temp);

            foreach (var (input, playerTransform) in
                     SystemAPI.Query<RefRW<RECONPlayerInput>, RefRO<LocalTransform>>()
                         .WithAll<RECONPlayerTag>())
            {
                if (!input.ValueRO.InteractDoor.IsSet)
                    continue;

                float3 playerPosition = playerTransform.ValueRO.Position;
                Entity nearestDoor = Entity.Null;
                float nearestDistance = InteractionDistance;

                for (int i = 0; i < doors.Length; i++)
                {
                    Entity candidate = doors[i];
                    if (!state.EntityManager.Exists(candidate))
                        continue;
                    var door = state.EntityManager.GetComponentData<RECONDestructible>(candidate);
                    if (door.Kind != 2 || door.IsDestroyed)
                        continue;
                    var transform = state.EntityManager.GetComponentData<LocalTransform>(candidate);
                    float distance = math.distance(playerPosition, transform.Position);
                    if (distance < nearestDistance)
                    {
                        nearestDistance = distance;
                        nearestDoor = candidate;
                    }
                }

                if (nearestDoor == Entity.Null)
                    continue;

                var selectedDoor = state.EntityManager.GetComponentData<RECONDestructible>(nearestDoor);
                if (selectedDoor.DoorLocked)
                {
                    int requiredCard = selectedDoor.RequiredKeycard;
                    if (requiredCard < 1 || requiredCard > 3)
                        continue;
                    int requiredBit = 1 << (requiredCard - 1);
                    var playerVitals = SystemAPI.GetComponentRW<RECONPlayerVitals>(
                        SystemAPI.GetEntityQuery(ComponentType.ReadOnly<RECONPlayerTag>()).GetSingletonEntity());
                    if ((playerVitals.ValueRO.KeycardMask & requiredBit) == 0)
                        continue;
                    selectedDoor.DoorLocked = false;
                }

                var doorTransform = state.EntityManager.GetComponentData<LocalTransform>(nearestDoor);
                if (selectedDoor.DoorOpen)
                    doorTransform.Rotation = math.mul(doorTransform.Rotation, quaternion.RotateY(-DoorSwingRadians));
                else
                    doorTransform.Rotation = math.mul(doorTransform.Rotation, quaternion.RotateY(DoorSwingRadians));

                selectedDoor.DoorOpen = !selectedDoor.DoorOpen;
                state.EntityManager.SetComponentData(nearestDoor, selectedDoor);
                state.EntityManager.SetComponentData(nearestDoor, doorTransform);
            }

            doors.Dispose();
            doorsQuery.Dispose();
        }
    }
}