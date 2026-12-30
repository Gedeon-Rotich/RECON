using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Server-authoritative vehicle entry and seated transform synchronization.
    /// Exit validation is a separate milestone because the project has no ECS physics
    /// collision-world query with which to guarantee a safe dismount.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    public partial struct RECONServerVehicleSeatSystem : ISystem
    {
        private const float EntryRange = 3.25f;
        private const float ExitRadius = 2.4f;
        private const float ExitClearance = 0.03f;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var manager = state.EntityManager;
            bool hasPhysicsWorld = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physicsWorld);
            var vehiclesQuery = manager.CreateEntityQuery(
                ComponentType.ReadOnly<RECONVehicleTag>(),
                ComponentType.ReadOnly<RECONVehicleReplicatedState>(),
                ComponentType.ReadWrite<RECONVehicleDriverSeat>(),
                ComponentType.ReadWrite<RECONVehicleSeatSlot>(),
                ComponentType.ReadOnly<LocalTransform>());
            using var vehicles = vehiclesQuery.ToEntityArray(Allocator.Temp);
            var ecb = new EntityCommandBuffer(Allocator.Temp);

            foreach (var (input, vitals, match, owner, movement, playerTransform, entity)
                     in SystemAPI.Query<RefRO<RECONPlayerInput>, RefRO<RECONPlayerVitals>,
                         RefRO<RECONMatchRuntime>, RefRO<GhostOwner>, RefRW<RECONPlayerMovementState>,
                         RefRW<LocalTransform>>().WithAll<Simulate, RECONPlayerTag>().WithEntityAccess())
            {
                if (movement.ValueRO.IsInVehicle)
                {
                    if (input.ValueRO.VehicleInteract.IsSet && hasPhysicsWorld &&
                        manager.HasComponent<PhysicsCollider>(entity) &&
                        manager.HasComponent<RECONVehicleOccupantLink>(entity))
                    {
                        var seatedLink = manager.GetComponentData<RECONVehicleOccupantLink>(entity);
                        if (TryFindSafeExit(manager, physicsWorld.CollisionWorld, entity,
                            seatedLink.VehicleEntity, playerTransform.ValueRO, out LocalTransform exitTransform))
                        {
                            ReleaseSeat(manager, ecb, entity, seatedLink, owner.ValueRO.NetworkId);
                            playerTransform.ValueRW = exitTransform;
                            movement.ValueRW.IsInVehicle = false;
                            movement.ValueRW.VehicleSeatIndex = 0;
                            movement.ValueRW.VerticalVelocity = 0f;
                            movement.ValueRW.IsGrounded = true;
                            movement.ValueRW.IsInCover = false;
                            movement.ValueRW.IsCrouching = false;
                            continue;
                        }
                    }

                    if (!manager.HasComponent<RECONVehicleOccupantLink>(entity))
                    {
                        movement.ValueRW.IsInVehicle = false;
                        movement.ValueRW.VehicleSeatIndex = 0;
                        continue;
                    }

                    var link = manager.GetComponentData<RECONVehicleOccupantLink>(entity);
                    if (link.VehicleEntity == Entity.Null || !manager.Exists(link.VehicleEntity) ||
                        !manager.HasBuffer<RECONVehicleSeatSlot>(link.VehicleEntity) ||
                        !manager.HasComponent<RECONVehicleReplicatedState>(link.VehicleEntity) ||
                        manager.GetComponentData<RECONVehicleReplicatedState>(link.VehicleEntity).IsDestroyed)
                    {
                        ReleaseSeat(manager, ecb, entity, link, owner.ValueRO.NetworkId);
                        movement.ValueRW.IsInVehicle = false;
                        movement.ValueRW.VehicleSeatIndex = 0;
                        continue;
                    }

                    var occupiedSeats = manager.GetBuffer<RECONVehicleSeatSlot>(link.VehicleEntity);
                    bool anchorFound = false;
                    for (int i = 0; i < occupiedSeats.Length; i++)
                    {
                        var slot = occupiedSeats[i];
                        if (slot.SeatIndex != link.SeatIndex ||
                            slot.OccupantNetworkId != owner.ValueRO.NetworkId)
                            continue;
                        if (slot.AnchorEntity != Entity.Null && manager.Exists(slot.AnchorEntity) &&
                            manager.HasComponent<LocalToWorld>(slot.AnchorEntity))
                        {
                            var anchor = manager.GetComponentData<LocalToWorld>(slot.AnchorEntity);
                            playerTransform.ValueRW.Position = anchor.Position;
                            playerTransform.ValueRW.Rotation = anchor.Rotation;
                            anchorFound = true;
                        }
                        break;
                    }

                    if (!anchorFound)
                    {
                        ReleaseSeat(manager, ecb, entity, link, owner.ValueRO.NetworkId);
                        movement.ValueRW.IsInVehicle = false;
                        movement.ValueRW.VehicleSeatIndex = 0;
                    }
                    continue;
                }

                if (!input.ValueRO.VehicleInteract.IsSet || match.ValueRO.State != 2 ||
                    vitals.ValueRO.IsEliminated || vitals.ValueRO.Health <= 0 ||
                    manager.HasComponent<RECONVehicleOccupantLink>(entity))
                    continue;

                Entity selectedVehicle = Entity.Null;
                int selectedSeatIndex = -1;
                float nearestDistanceSq = EntryRange * EntryRange;

                for (int v = 0; v < vehicles.Length; v++)
                {
                    Entity vehicle = vehicles[v];
                    if (manager.GetComponentData<RECONVehicleReplicatedState>(vehicle).IsDestroyed)
                        continue;
                    var vehicleTransform = manager.GetComponentData<LocalTransform>(vehicle);
                    float distanceSq = math.distancesq(playerTransform.ValueRO.Position, vehicleTransform.Position);
                    if (distanceSq > nearestDistanceSq)
                        continue;

                    var seats = manager.GetBuffer<RECONVehicleSeatSlot>(vehicle);
                    int freeIndex = FindFreeSeat(seats);
                    if (freeIndex < 0)
                        continue;
                    nearestDistanceSq = distanceSq;
                    selectedVehicle = vehicle;
                    selectedSeatIndex = freeIndex;
                }

                if (selectedVehicle == Entity.Null)
                    continue;

                var selectedSeats = manager.GetBuffer<RECONVehicleSeatSlot>(selectedVehicle);
                var selectedSlot = selectedSeats[selectedSeatIndex];
                if (selectedSlot.AnchorEntity == Entity.Null || !manager.Exists(selectedSlot.AnchorEntity) ||
                    !manager.HasComponent<LocalToWorld>(selectedSlot.AnchorEntity))
                    continue;

                selectedSlot.OccupantNetworkId = owner.ValueRO.NetworkId;
                selectedSeats[selectedSeatIndex] = selectedSlot;
                ecb.AddComponent(entity, new RECONVehicleOccupantLink
                {
                    VehicleEntity = selectedVehicle,
                    SeatIndex = selectedSlot.SeatIndex
                });

                if (selectedSlot.SeatIndex == 0)
                {
                    var driver = manager.GetComponentData<RECONVehicleDriverSeat>(selectedVehicle);
                    driver.DriverNetworkId = owner.ValueRO.NetworkId;
                    manager.SetComponentData(selectedVehicle, driver);
                    if (!manager.HasComponent<RECONVehicleDriverLink>(entity))
                        ecb.AddComponent(entity, new RECONVehicleDriverLink { VehicleEntity = selectedVehicle });
                }

                var anchorTransform = manager.GetComponentData<LocalToWorld>(selectedSlot.AnchorEntity);
                playerTransform.ValueRW.Position = anchorTransform.Position;
                playerTransform.ValueRW.Rotation = anchorTransform.Rotation;
                movement.ValueRW.IsInVehicle = true;
                movement.ValueRW.VehicleSeatIndex = selectedSlot.SeatIndex;
                movement.ValueRW.VerticalVelocity = 0f;
                movement.ValueRW.IsGrounded = false;
                movement.ValueRW.IsCrouching = false;
                movement.ValueRW.IsInCover = false;
            }

            ecb.Playback(manager);
            ecb.Dispose();
            vehiclesQuery.Dispose();
        }

        private static bool TryFindSafeExit(
            EntityManager manager,
            CollisionWorld collisionWorld,
            Entity player,
            Entity vehicle,
            LocalTransform playerTransform,
            out LocalTransform exitTransform)
        {
            exitTransform = playerTransform;
            if (vehicle == Entity.Null || !manager.Exists(vehicle) ||
                !manager.HasComponent<LocalTransform>(vehicle) ||
                !manager.HasComponent<PhysicsCollider>(player))
                return false;

            var vehicleTransform = manager.GetComponentData<LocalTransform>(vehicle);
            var playerCollider = manager.GetComponentData<PhysicsCollider>(player);
            if (!playerCollider.Value.IsCreated)
                return false;

            float3 forward = math.normalizesafe(math.mul(vehicleTransform.Rotation, new float3(0f, 0f, 1f)));
            float3 right = math.normalizesafe(math.mul(vehicleTransform.Rotation, new float3(1f, 0f, 0f)));

            for (int i = 0; i < 4; i++)
            {
                float3 direction = i == 0 ? right : i == 1 ? -right : i == 2 ? forward : -forward;
                float3 candidate = vehicleTransform.Position + direction * ExitRadius;
                candidate.y = playerTransform.Position.y;

                var groundRay = new RaycastInput
                {
                    Start = candidate + new float3(0f, 0.35f, 0f),
                    End = candidate - new float3(0f, 1.25f, 0f),
                    Filter = CollisionFilter.Default
                };

                if (!collisionWorld.CastRay(groundRay, out Unity.Physics.RaycastHit groundHit) ||
                    groundHit.SurfaceNormal.y < 0.65f)
                    continue;

                candidate.y = groundHit.Position.y + 0.04f;
                var candidateTransform = new RigidTransform(playerTransform.Rotation, candidate);
                var overlapInput = new ColliderDistanceInput(playerCollider.Value, ExitClearance, candidateTransform);
                if (collisionWorld.CalculateDistance(overlapInput, out DistanceHit _))
                    continue;
                exitTransform = playerTransform;
                exitTransform.Position = candidate;
                return true;
            }

            return false;
        }

        private static int FindFreeSeat(DynamicBuffer<RECONVehicleSeatSlot> seats)
        {
            // Driver seat first; if occupied, use the first free passenger seat.
            for (int i = 0; i < seats.Length; i++)
                if (seats[i].SeatIndex == 0 && seats[i].OccupantNetworkId == 0)
                    return i;
            for (int i = 0; i < seats.Length; i++)
                if (seats[i].SeatIndex != 0 && seats[i].OccupantNetworkId == 0)
                    return i;
            return -1;
        }

        private static void ReleaseSeat(EntityManager manager, EntityCommandBuffer ecb, Entity player, RECONVehicleOccupantLink link, int networkId)
        {
            if (link.VehicleEntity != Entity.Null && manager.Exists(link.VehicleEntity) &&
                manager.HasBuffer<RECONVehicleSeatSlot>(link.VehicleEntity))
            {
                var seats = manager.GetBuffer<RECONVehicleSeatSlot>(link.VehicleEntity);
                for (int i = 0; i < seats.Length; i++)
                {
                    var slot = seats[i];
                    if (slot.SeatIndex != link.SeatIndex || slot.OccupantNetworkId != networkId)
                        continue;
                    slot.OccupantNetworkId = 0;
                    seats[i] = slot;
                    break;
                }

                if (link.SeatIndex == 0 && manager.HasComponent<RECONVehicleDriverSeat>(link.VehicleEntity))
                {
                    var driver = manager.GetComponentData<RECONVehicleDriverSeat>(link.VehicleEntity);
                    if (driver.DriverNetworkId == networkId)
                    {
                        driver.DriverNetworkId = 0;
                        manager.SetComponentData(link.VehicleEntity, driver);
                    }
                }
            }

            if (manager.Exists(player))
            {
                if (manager.HasComponent<RECONVehicleDriverLink>(player))
                    ecb.RemoveComponent<RECONVehicleDriverLink>(player);
                if (manager.HasComponent<RECONVehicleOccupantLink>(player))
                    ecb.RemoveComponent<RECONVehicleOccupantLink>(player);
            }
        }
    }
}
