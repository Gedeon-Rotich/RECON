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
        private EntityQuery dropPrefabQuery;
        private EntityQuery grenadeConfigQuery;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
            lootQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<RECONLootItem>(),
                ComponentType.ReadOnly<LocalTransform>());
            dropPrefabQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<RECONWeaponDropPrefab>());
            grenadeConfigQuery = state.GetEntityQuery(
                ComponentType.ReadOnly<RECONGrenadeConfig>());
        }

        public void OnUpdate(ref SystemState state)
        {
            if (lootQuery.IsEmptyIgnoreFilter) return;

            using var lootEntities = lootQuery.ToEntityArray(Allocator.Temp);
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            bool hasDrop = false;

            foreach (var (input, vitals, weapon, inventory, config, playerTransform, match, squad) in
                     SystemAPI.Query<RefRO<RECONPlayerInput>, RefRW<RECONPlayerVitals>,
                         RefRW<RECONWeaponState>, RefRW<RECONWeaponInventory>,
                         RefRW<RECONWeaponConfig>, RefRO<LocalTransform>, RefRO<RECONMatchRuntime>, RefRO<RECONSquadMembership>>()
                         .WithAll<Simulate, RECONPlayerTag>())
            {
                if (!input.ValueRO.Pickup.IsSet || match.ValueRO.State != 2 ||
                    vitals.ValueRO.IsEliminated || vitals.ValueRO.Health <= 0)
                    continue;

                Entity nearest = Entity.Null;
                float nearestDistanceSq = float.MaxValue;
                for (int i = 0; i < lootEntities.Length; i++)
                {
                    Entity candidate = lootEntities[i];
                    if (!state.EntityManager.Exists(candidate)) continue;
                    var item = state.EntityManager.GetComponentData<RECONLootItem>(candidate);
                    if (item.ExclusiveSquadId != 0 && SystemAPI.Time.ElapsedTime < item.ExclusiveUntil &&
                        squad.ValueRO.SquadId != item.ExclusiveSquadId)
                        continue;
                    var itemTransform = state.EntityManager.GetComponentData<LocalTransform>(candidate);
                    float distanceSq = math.distancesq(playerTransform.ValueRO.Position, itemTransform.Position);
                    float allowedDistance = math.max(0.5f, item.PickupRadius);
                    if (distanceSq <= allowedDistance * allowedDistance && distanceSq < nearestDistanceSq)
                    {
                        nearest = candidate;
                        nearestDistanceSq = distanceSq;
                    }
                }

                if (nearest == Entity.Null || !state.EntityManager.Exists(nearest)) continue;
                var loot = state.EntityManager.GetComponentData<RECONLootItem>(nearest);
                if (loot.ExclusiveSquadId != 0 && SystemAPI.Time.ElapsedTime < loot.ExclusiveUntil &&
                    squad.ValueRO.SquadId != loot.ExclusiveSquadId)
                    continue;
                bool accepted = false;
                var playerVitals = vitals.ValueRW;

                switch (loot.Kind)
                {
                    case 0:
                    {
                        int before = playerVitals.Health;
                        playerVitals.Health = math.min(playerVitals.MaxHealth, playerVitals.Health + loot.Amount);
                        accepted = playerVitals.Health > before;
                        break;
                    }
                    case 1:
                    {
                        int before = playerVitals.Armor;
                        playerVitals.Armor = math.min(playerVitals.MaxArmor, playerVitals.Armor + loot.Amount);
                        accepted = playerVitals.Armor > before;
                        break;
                    }
                    case 2:
                    {
                        var ws = weapon.ValueRW;
                        int before = ws.ReserveAmmo;
                        ws.ReserveAmmo = math.min(300, ws.ReserveAmmo + loot.Amount);
                        accepted = ws.ReserveAmmo > before;
                        weapon.ValueRW = ws;
                        if (accepted)
                        {
                            var activeInventory = inventory.ValueRW;
                            StoreActiveAmmo(ref activeInventory, ws);
                            inventory.ValueRW = activeInventory;
                        }
                        break;
                    }
                    case 3:
                        accepted = TryApplyWeaponPickup(
                            ref state, ref ecb, ref hasDrop, loot, playerTransform.ValueRO,
                            ref inventory.ValueRW, ref weapon.ValueRW, ref config.ValueRW);
                        break;
                    case 4:
                        accepted = TryApplyAttachment(
                            loot, ref inventory.ValueRW, ref weapon.ValueRW, ref config.ValueRW);
                        break;
                    case 5:
                        if (playerVitals.Bandages < 5) { playerVitals.Bandages++; accepted = true; }
                        break;
                    case 6:
                        if (playerVitals.Medkits < 3) { playerVitals.Medkits++; accepted = true; }
                        break;
                    case 7:
                    {
                        int grenadeCap = grenadeConfigQuery.IsEmptyIgnoreFilter
                            ? 4 : grenadeConfigQuery.GetSingleton<RECONGrenadeConfig>().MaximumInventory;
                        if (playerVitals.Grenades < grenadeCap)
                        {
                            playerVitals.Grenades = math.min(grenadeCap, playerVitals.Grenades + loot.Amount);
                            accepted = true;
                        }
                        break;
                    }
                    case 8:
                    {
                        int smokeCap = grenadeConfigQuery.IsEmptyIgnoreFilter
                            ? 3 : grenadeConfigQuery.GetSingleton<RECONGrenadeConfig>().MaximumSmokeInventory;
                        if (playerVitals.SmokeGrenades < smokeCap)
                        {
                            playerVitals.SmokeGrenades = math.min(smokeCap, playerVitals.SmokeGrenades + loot.Amount);
                            accepted = true;
                        }
                        break;
                    }
                    case 9:
                        if (playerVitals.Flashbangs < 3) { playerVitals.Flashbangs = math.min(3, playerVitals.Flashbangs + loot.Amount); accepted = true; }
                        break;
                    case 10:
                        if (playerVitals.ProximityMines < 2) { playerVitals.ProximityMines = math.min(2, playerVitals.ProximityMines + loot.Amount); accepted = true; }
                        break;
                    case 11:
                        if (playerVitals.Tripwires < 3) { playerVitals.Tripwires = math.min(3, playerVitals.Tripwires + loot.Amount); accepted = true; }
                        break;
                    case 12:
                        if (playerVitals.Barricades < 2) { playerVitals.Barricades = math.min(2, playerVitals.Barricades + loot.Amount); accepted = true; }
                        break;
                    case 14:
                    {
                        // Cash is earned only inside this live match. It is stored on the
                        // authoritative player Ghost and never reads lobby/account currency.
                        const int maximumMatchCash = 999999;
                        int before = math.clamp(playerVitals.MatchCash, 0, maximumMatchCash);
                        int credit = math.clamp(loot.Amount, 1, maximumMatchCash);
                        playerVitals.MatchCash = math.min(maximumMatchCash, before + credit);
                        accepted = playerVitals.MatchCash > before;
                        break;
                    }
                    case 13:
                    {
                        int cardType = loot.KeycardType;
                        if (cardType >= 1 && cardType <= 3)
                        {
                            int cardBit = 1 << (cardType - 1);
                            if ((playerVitals.KeycardMask & cardBit) == 0)
                            {
                                playerVitals.KeycardMask |= cardBit;
                                accepted = true;
                            }
                        }
                        break;
                    }
                }

                if (!accepted) continue;
                vitals.ValueRW = playerVitals;
                state.EntityManager.DestroyEntity(nearest);
            }

            if (hasDrop) ecb.Playback(state.EntityManager);
            ecb.Dispose();
        }

        private bool TryApplyWeaponPickup(
            ref SystemState state, ref EntityCommandBuffer ecb, ref bool hasDrop,
            RECONLootItem loot, LocalTransform playerTransform,
            ref RECONWeaponInventory inventory, ref RECONWeaponState weapon,
            ref RECONWeaponConfig config)
        {
            if (loot.WeaponClass < 1 || loot.WeaponClass > 5) return false;

            int slot = inventory.Slot0Type == 0 ? 0 :
                       inventory.Slot1Type == 0 ? 1 :
                       inventory.Slot2Type == 0 ? 2 : -1;

            int capacity = GetMagazineCapacity(loot.WeaponClass);
            int defaultReserve = GetDefaultReserve(loot.WeaponClass);
            int magazine = loot.MagazineAmmo >= 0 ? math.clamp(loot.MagazineAmmo, 0, capacity) : capacity;
            int reserve = loot.ReserveAmmo >= 0 ? math.clamp(loot.ReserveAmmo, 0, 300) : defaultReserve;

            if (slot < 0)
            {
                // With a full inventory, the currently selected slot is the explicit swap target.
                // Selecting slot 1/2/3 before tapping PICKUP chooses which weapon is replaced.
                slot = math.clamp(inventory.SelectedSlot, 0, 2);
                int oldClass = GetSlotType(inventory, slot);
                if (oldClass < 1 || oldClass > 5 || dropPrefabQuery.IsEmptyIgnoreFilter)
                    return false;

                Entity spawner = dropPrefabQuery.GetSingletonEntity();
                var prefabs = state.EntityManager.GetBuffer<RECONWeaponDropPrefab>(spawner, true);
                Entity oldPrefab = Entity.Null;
                for (int i = 0; i < prefabs.Length; i++)
                {
                    if (prefabs[i].WeaponClass == oldClass && state.EntityManager.Exists(prefabs[i].Prefab))
                    {
                        oldPrefab = prefabs[i].Prefab;
                        break;
                    }
                }
                if (oldPrefab == Entity.Null ||
                    !state.EntityManager.HasComponent<RECONLootItem>(oldPrefab))
                    return false;

                // Preserve the live magazine/reserve values when replacing the active slot.
                if (slot == inventory.SelectedSlot)
                    StoreActiveAmmo(ref inventory, weapon);

                float3 forward = math.mul(playerTransform.Rotation, new float3(0f, 0f, 1f));
                float3 dropPosition = playerTransform.Position + forward * 1.25f + new float3(0f, 0.45f, 0f);
                Entity dropped = ecb.Instantiate(oldPrefab);
                ecb.SetComponent(dropped, LocalTransform.FromPositionRotationScale(
                    dropPosition, playerTransform.Rotation, 1f));

                var droppedLoot = state.EntityManager.GetComponentData<RECONLootItem>(oldPrefab);
                droppedLoot.Kind = 3;
                droppedLoot.WeaponClass = oldClass;
                droppedLoot.MagazineAmmo = GetSlotMagazine(inventory, slot);
                droppedLoot.ReserveAmmo = GetSlotReserve(inventory, slot);
                RECONWeaponAttachmentUtility.CopyToLoot(inventory, slot, ref droppedLoot);
                ecb.SetComponent(dropped, droppedLoot);
                hasDrop = true;
            }

            SetSlot(ref inventory, slot, loot.WeaponClass, magazine, reserve);
            RECONWeaponAttachmentUtility.CopyFromLoot(ref inventory, slot, loot);

            if (slot == inventory.SelectedSlot)
            {
                config = GetWeaponProfile(loot.WeaponClass);
                RECONWeaponAttachmentUtility.Apply(ref config, inventory, slot);
                weapon = new RECONWeaponState
                {
                    MagazineAmmo = magazine,
                    ReserveAmmo = reserve,
                    IsReloading = false,
                    NextAllowedShotTime = 0f,
                    ReloadEndTime = 0f
                };
            }

            return true;
        }

        private static bool TryApplyAttachment(
            RECONLootItem loot, ref RECONWeaponInventory inventory,
            ref RECONWeaponState weapon, ref RECONWeaponConfig config)
        {
            if (weapon.IsReloading) return false;
            int slot = math.clamp(inventory.SelectedSlot, 0, 2);
            if (GetSlotType(inventory, slot) < 1 || GetSlotType(inventory, slot) > 5 ||
                loot.AttachmentCategory < 1 || loot.AttachmentCategory > 4 ||
                loot.AttachmentId < 1 || loot.AttachmentId > 2)
                return false;

            StoreActiveAmmo(ref inventory, weapon);
            RECONWeaponAttachmentUtility.Set(
                ref inventory, slot, loot.AttachmentCategory, loot.AttachmentId);
            config = GetWeaponProfile(GetSlotType(inventory, slot));
            RECONWeaponAttachmentUtility.Apply(ref config, inventory, slot);

            // Existing rounds remain loaded; an extended magazine only changes the next reload capacity.
            weapon.MagazineAmmo = math.clamp(weapon.MagazineAmmo, 0, config.MagazineCapacity);
            return true;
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

        private static int GetSlotType(RECONWeaponInventory inv, int slot) =>
            slot == 0 ? inv.Slot0Type : slot == 1 ? inv.Slot1Type : inv.Slot2Type;
        private static int GetSlotMagazine(RECONWeaponInventory inv, int slot) =>
            slot == 0 ? inv.Slot0Magazine : slot == 1 ? inv.Slot1Magazine : inv.Slot2Magazine;
        private static int GetSlotReserve(RECONWeaponInventory inv, int slot) =>
            slot == 0 ? inv.Slot0Reserve : slot == 1 ? inv.Slot1Reserve : inv.Slot2Reserve;

        private static void SetSlot(ref RECONWeaponInventory inv, int slot, int type, int magazine, int reserve)
        {
            if (slot == 0) { inv.Slot0Type = type; inv.Slot0Magazine = magazine; inv.Slot0Reserve = reserve; }
            else if (slot == 1) { inv.Slot1Type = type; inv.Slot1Magazine = magazine; inv.Slot1Reserve = reserve; }
            else { inv.Slot2Type = type; inv.Slot2Magazine = magazine; inv.Slot2Reserve = reserve; }
        }

        private static int GetMagazineCapacity(int type) =>
            type == 2 ? 35 : type == 3 ? 8 : type == 4 ? 5 : type == 5 ? 15 : 30;
        private static int GetDefaultReserve(int type) =>
            type == 1 ? 120 : type == 2 ? 90 : type == 3 ? 40 : type == 4 ? 25 : 60;

        private static RECONWeaponConfig GetWeaponProfile(int type)
        {
            switch (type)
            {
                case 2: return new RECONWeaponConfig { Damage = 18f, Range = 120f, FireRate = 12f, ReloadDuration = 1.7f, MagazineCapacity = 35, StartingReserveAmmo = 90 };
                case 3: return new RECONWeaponConfig { Damage = 12f, Range = 35f, FireRate = 1.1f, ReloadDuration = 2.8f, MagazineCapacity = 8, StartingReserveAmmo = 40 };
                case 4: return new RECONWeaponConfig { Damage = 90f, Range = 400f, FireRate = 0.8f, ReloadDuration = 2.6f, MagazineCapacity = 5, StartingReserveAmmo = 25 };
                case 5: return new RECONWeaponConfig { Damage = 22f, Range = 80f, FireRate = 4f, ReloadDuration = 1.4f, MagazineCapacity = 15, StartingReserveAmmo = 60 };
                default: return new RECONWeaponConfig { Damage = 25f, Range = 200f, FireRate = 8f, ReloadDuration = 2f, MagazineCapacity = 30, StartingReserveAmmo = 120 };
            }
        }
    }
}