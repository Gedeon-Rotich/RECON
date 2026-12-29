using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class RECONCosmeticGhostPresentationSystem : SystemBase
    {
        private EntityQuery playerQuery;
        private RECONCosmeticGhostPresentationRegistry registry;
        protected override void OnCreate()
        {
            playerQuery=GetEntityQuery(
                ComponentType.ReadOnly<GhostOwner>(),
                ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<RECONPlayerCosmeticState>());
        }
        protected override void OnUpdate()
        {
            if(registry==null)registry=Object.FindFirstObjectByType<RECONCosmeticGhostPresentationRegistry>();
            if(registry==null)return;
            using var entities=playerQuery.ToEntityArray(Allocator.Temp);
            var livePlayers=new HashSet<Entity>();
            foreach(var entity in entities)
            {
                var transform=EntityManager.GetComponentData<LocalTransform>(entity);
                var cosmetics=EntityManager.GetComponentData<RECONPlayerCosmeticState>(entity);
                var movement=EntityManager.HasComponent<RECONPlayerMovementState>(entity)
                    ? EntityManager.GetComponentData<RECONPlayerMovementState>(entity)
                    : default;
                var inventory=EntityManager.HasComponent<RECONWeaponInventory>(entity)
                    ? EntityManager.GetComponentData<RECONWeaponInventory>(entity)
                    : default;
                var weapon=EntityManager.HasComponent<RECONWeaponState>(entity)
                    ? EntityManager.GetComponentData<RECONWeaponState>(entity)
                    : default;
                var aircraft=EntityManager.HasComponent<RECONAircraftPlayerState>(entity)
                    ? EntityManager.GetComponentData<RECONAircraftPlayerState>(entity)
                    : default;
                int weaponType=SelectedWeaponType(inventory);
                int opticId=SelectedAttachment(inventory,inventory.SelectedSlot,1);
                int barrelId=SelectedAttachment(inventory,inventory.SelectedSlot,2);
                int magazineAttachmentId=SelectedAttachment(inventory,inventory.SelectedSlot,3);
                int gripId=SelectedAttachment(inventory,inventory.SelectedSlot,4);
                bool parachuteVisible=aircraft.State==3;
                livePlayers.Add(entity);
                registry.Synchronize(entity,cosmetics.OperatorSkinId,cosmetics.WeaponSkinId,weaponType,
                    opticId,barrelId,magazineAttachmentId,gripId,cosmetics.ParachuteId,parachuteVisible,movement.IsCrouching,movement.IsGrounded,
                    weapon.IsAiming,weapon.IsReloading,weapon.ShotSequence,weapon.ShotWeaponType,
                    movement.VerticalVelocity,movement.IsInCover,movement.CoverTransitionSequence,
                    transform.Position,transform.Rotation,transform.Scale);
            }
            registry.RemoveMissing(livePlayers);
        }
        private static int SelectedAttachment(RECONWeaponInventory inventory,int slot,int category)
        {
            if(slot==0)
                return category==1?inventory.Slot0Optic:category==2?inventory.Slot0Barrel:category==3?inventory.Slot0AttachmentMagazine:inventory.Slot0Grip;
            if(slot==1)
                return category==1?inventory.Slot1Optic:category==2?inventory.Slot1Barrel:category==3?inventory.Slot1AttachmentMagazine:inventory.Slot1Grip;
            if(slot==2)
                return category==1?inventory.Slot2Optic:category==2?inventory.Slot2Barrel:category==3?inventory.Slot2AttachmentMagazine:inventory.Slot2Grip;
            return 0;
        }
        private static int SelectedWeaponType(RECONWeaponInventory inventory)
        {
            switch(inventory.SelectedSlot)
            {case 0:return inventory.Slot0Type;case 1:return inventory.Slot1Type;case 2:return inventory.Slot2Type;default:return 0;}
        }
        protected override void OnDestroy(){if(registry!=null)registry.ClearAll();}
    }
}