using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>Validates pickup requests and applies rewards only on the dedicated server.</summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerWeaponSystem))]
    public partial struct RECONServerLootPickupSystem : ISystem
    {
        private EntityQuery lootQuery;
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
            lootQuery = state.GetEntityQuery(ComponentType.ReadOnly<RECONLootItem>(), ComponentType.ReadOnly<LocalTransform>());
        }
        public void OnUpdate(ref SystemState state)
        {
            if (lootQuery.IsEmptyIgnoreFilter) return;
            using var lootEntities = lootQuery.ToEntityArray(Allocator.Temp);
            foreach (var (input, vitals, weapon, inventory, playerTransform, match) in
                     SystemAPI.Query<RefRO<RECONPlayerInput>, RefRW<RECONPlayerVitals>, RefRW<RECONWeaponState>, RefRW<RECONWeaponInventory>, RefRO<LocalTransform>, RefRO<RECONMatchRuntime>>()
                         .WithAll<Simulate, RECONPlayerTag>())
            {
                if (!input.ValueRO.Pickup.IsSet || match.ValueRO.State != 2 || vitals.ValueRO.IsEliminated || vitals.ValueRO.Health <= 0) continue;
                Entity nearest = Entity.Null;
                float nearestDistanceSq = float.MaxValue;
                for (int i = 0; i < lootEntities.Length; i++)
                {
                    Entity candidate = lootEntities[i];
                    if (!state.EntityManager.Exists(candidate)) continue;
                    var item = state.EntityManager.GetComponentData<RECONLootItem>(candidate);
                    var itemTransform = state.EntityManager.GetComponentData<LocalTransform>(candidate);
                    float distanceSq = math.distancesq(playerTransform.ValueRO.Position, itemTransform.Position);
                    float allowedDistance = math.max(0.5f, item.PickupRadius);
                    if (distanceSq <= allowedDistance * allowedDistance && distanceSq < nearestDistanceSq) { nearest = candidate; nearestDistanceSq = distanceSq; }
                }
                if (nearest == Entity.Null || !state.EntityManager.Exists(nearest)) continue;
                var loot = state.EntityManager.GetComponentData<RECONLootItem>(nearest);
                bool accepted = false;
                var playerVitals = vitals.ValueRW;
                switch (loot.Kind)
                {
                    case 0: { int before = playerVitals.Health; playerVitals.Health = math.min(playerVitals.MaxHealth, playerVitals.Health + loot.Amount); accepted = playerVitals.Health > before; break; }
                    case 1: { int before = playerVitals.Armor; playerVitals.Armor = math.min(playerVitals.MaxArmor, playerVitals.Armor + loot.Amount); accepted = playerVitals.Armor > before; break; }
                    case 2: { var ws = weapon.ValueRW; int before = ws.ReserveAmmo; ws.ReserveAmmo = math.min(300, ws.ReserveAmmo + loot.Amount); accepted = ws.ReserveAmmo > before; weapon.ValueRW = ws; if (accepted) { var activeInventory = inventory.ValueRW; StoreActiveAmmo(ref activeInventory, ws); inventory.ValueRW = activeInventory; } break; }
                    case 3:
                    {
                        int slot = inventory.ValueRO.Slot0Type == 0 ? 0 : inventory.ValueRO.Slot1Type == 0 ? 1 : inventory.ValueRO.Slot2Type == 0 ? 2 : -1;
                        if (slot < 0 || loot.WeaponClass < 1 || loot.WeaponClass > 5) break;
                        var inv = inventory.ValueRW;
                        int capacity = loot.WeaponClass == 2 ? 35 : loot.WeaponClass == 3 ? 8 : loot.WeaponClass == 4 ? 5 : loot.WeaponClass == 5 ? 15 : 30;
                        int defaultReserve = loot.WeaponClass == 1 ? 120 : loot.WeaponClass == 2 ? 90 : loot.WeaponClass == 3 ? 40 : loot.WeaponClass == 4 ? 25 : 60;
                        int magazine = loot.MagazineAmmo >= 0 ? math.clamp(loot.MagazineAmmo, 0, capacity) : capacity;
                        int reserve = loot.ReserveAmmo >= 0 ? math.clamp(loot.ReserveAmmo, 0, 300) : defaultReserve;
                        if (slot == 0) { inv.Slot0Type = loot.WeaponClass; inv.Slot0Magazine = magazine; inv.Slot0Reserve = reserve; }
                        else if (slot == 1) { inv.Slot1Type = loot.WeaponClass; inv.Slot1Magazine = magazine; inv.Slot1Reserve = reserve; }
                        else { inv.Slot2Type = loot.WeaponClass; inv.Slot2Magazine = magazine; inv.Slot2Reserve = reserve; }
                        inventory.ValueRW = inv;
                        accepted = true;
                        break;
                    }
                }
                if (!accepted) continue;
                vitals.ValueRW = playerVitals;
                state.EntityManager.DestroyEntity(nearest); // server despawn replicates through Netcode
            }
        }
    }

    internal static void StoreActiveAmmo(ref RECONWeaponInventory inventory, RECONWeaponState weapon)
    {
        switch (inventory.SelectedSlot)
        {
            case 0: inventory.Slot0Magazine = weapon.MagazineAmmo; inventory.Slot0Reserve = weapon.ReserveAmmo; break;
            case 1: inventory.Slot1Magazine = weapon.MagazineAmmo; inventory.Slot1Reserve = weapon.ReserveAmmo; break;
            case 2: inventory.Slot2Magazine = weapon.MagazineAmmo; inventory.Slot2Reserve = weapon.ReserveAmmo; break;
        }
    }
}
