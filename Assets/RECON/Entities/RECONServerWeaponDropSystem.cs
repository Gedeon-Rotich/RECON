using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>Creates replicated world weapon pickups from a server-validated drop request.</summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerWeaponSystem))]
    public partial struct RECONServerWeaponDropSystem : ISystem
    {
        private EntityQuery dropPrefabQuery;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
            dropPrefabQuery = state.GetEntityQuery(ComponentType.ReadOnly<RECONWeaponDropPrefab>());
        }

        public void OnUpdate(ref SystemState state)
        {
            if (dropPrefabQuery.IsEmptyIgnoreFilter)
                return;

            Entity spawner = dropPrefabQuery.GetSingletonEntity();
            var dropPrefabs = state.EntityManager.GetBuffer<RECONWeaponDropPrefab>(spawner, true);
            var ecb = new EntityCommandBuffer(Allocator.Temp);
            bool hasChanges = false;

            foreach (var (input, vitals, weapon, inventory, config, transform, match) in
                     SystemAPI.Query<RefRO<RECONPlayerInput>, RefRW<RECONPlayerVitals>,
                         RefRW<RECONWeaponState>, RefRW<RECONWeaponInventory>,
                         RefRW<RECONWeaponConfig>, RefRO<LocalTransform>, RefRO<RECONMatchRuntime>>()
                         .WithAll<Simulate, RECONPlayerTag>())
            {
                if (!input.ValueRO.DropWeapon.IsSet ||
                    match.ValueRO.State != 2 ||
                    vitals.ValueRO.IsEliminated ||
                    vitals.ValueRO.Health <= 0 ||
                    weapon.ValueRO.IsReloading)
                    continue;

                var inv = inventory.ValueRW;
                int slot = math.clamp(inv.SelectedSlot, 0, 2);
                int weaponClass = GetSlotType(inv, slot);
                if (weaponClass < 1 || weaponClass > 5)
                    continue;

                Entity prefab = Entity.Null;
                for (int i = 0; i < dropPrefabs.Length; i++)
                {
                    if (dropPrefabs[i].WeaponClass == weaponClass &&
                        state.EntityManager.Exists(dropPrefabs[i].Prefab))
                    {
                        prefab = dropPrefabs[i].Prefab;
                        break;
                    }
                }
                if (prefab == Entity.Null)
                    continue;

                RECONServerLootPickupSystem.StoreActiveAmmo(ref inv, weapon.ValueRO);
                int magazine = GetSlotMagazine(inv, slot);
                int reserve = GetSlotReserve(inv, slot);

                float3 forward = math.mul(transform.ValueRO.Rotation, new float3(0f, 0f, 1f));
                float3 dropPosition = transform.ValueRO.Position + forward * 1.25f + new float3(0f, 0.45f, 0f);
                Entity dropped = ecb.Instantiate(prefab);
                ecb.SetComponent(dropped, LocalTransform.FromPositionRotationScale(
                    dropPosition, transform.ValueRO.Rotation, 1f));

                var loot = state.EntityManager.GetComponentData<RECONLootItem>(prefab);
                loot.Kind = 3;
                loot.WeaponClass = weaponClass;
                loot.MagazineAmmo = magazine;
                loot.ReserveAmmo = reserve;
                RECONWeaponAttachmentUtility.CopyToLoot(inv, slot, ref loot);
                ecb.SetComponent(dropped, loot);

                SetSlot(ref inv, slot, 0, 0, 0);
                RECONWeaponAttachmentUtility.Clear(ref inv, slot);

                if (slot == inv.SelectedSlot)
                {
                    int nextSlot = FindNextPopulatedSlot(inv, slot);
                    inv.SelectedSlot = nextSlot;
                    if (nextSlot >= 0)
                    {
                        int nextType = GetSlotType(inv, nextSlot);
                        var nextConfig = GetWeaponProfile(nextType);
                        RECONWeaponAttachmentUtility.Apply(ref nextConfig, inv, nextSlot);
                        config.ValueRW = nextConfig;
                        weapon.ValueRW = new RECONWeaponState
                        {
                            MagazineAmmo = GetSlotMagazine(inv, nextSlot),
                            ReserveAmmo = GetSlotReserve(inv, nextSlot),
                            IsReloading = false,
                            NextAllowedShotTime = 0f,
                            ReloadEndTime = 0f
                        };
                    }
                    else
                    {
                        config.ValueRW = new RECONWeaponConfig
                        {
                            Damage = 0f, Range = 0f, FireRate = 1f,
                            ReloadDuration = 0f, MagazineCapacity = 1, StartingReserveAmmo = 0
                        };
                        weapon.ValueRW = new RECONWeaponState
                        {
                            MagazineAmmo = 0, ReserveAmmo = 0, IsReloading = false,
                            NextAllowedShotTime = 0f, ReloadEndTime = 0f
                        };
                    }
                }

                inventory.ValueRW = inv;
                hasChanges = true;
            }

            if (hasChanges)
                ecb.Playback(state.EntityManager);
            ecb.Dispose();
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

        private static int FindNextPopulatedSlot(RECONWeaponInventory inv, int excluded)
        {
            for (int offset = 1; offset <= 3; offset++)
            {
                int candidate = (excluded + offset) % 3;
                if (GetSlotType(inv, candidate) > 0)
                    return candidate;
            }
            return -1;
        }

        private static RECONWeaponConfig GetWeaponProfile(int weaponType)
        {
            switch (weaponType)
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