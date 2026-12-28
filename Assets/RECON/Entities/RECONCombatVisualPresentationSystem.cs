using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    /// Converts server-authored Ghost event sequences into client-only combat presentation.
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(RECONCosmeticGhostPresentationSystem))]
    public partial class RECONCombatVisualPresentationSystem : SystemBase
    {
        private struct EventState
        {
            public int ShotSequence;
            public int ImpactSequence;
            public int DamageSequence;
            public int ArmorBreakSequence;
            public bool IsReloading;
            public bool Initialized;
        }

        private EntityQuery playerQuery;
        private RECONCombatVisualPresentationRegistry registry;
        private readonly Dictionary<Entity,EventState> eventStates=new Dictionary<Entity,EventState>();

        protected override void OnCreate()
        {
            playerQuery=GetEntityQuery(
                ComponentType.ReadOnly<GhostOwner>(),
                ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<RECONWeaponState>(),
                ComponentType.ReadOnly<RECONPlayerVitals>());
        }

        protected override void OnUpdate()
        {
            if(registry==null)registry=Object.FindFirstObjectByType<RECONCombatVisualPresentationRegistry>();
            if(registry==null)return;

            using var entities=playerQuery.ToEntityArray(Allocator.Temp);
            var livePlayers=new HashSet<Entity>();
            foreach(var entity in entities)
            {
                var weapon=EntityManager.GetComponentData<RECONWeaponState>(entity);
                var vitals=EntityManager.GetComponentData<RECONPlayerVitals>(entity);
                var inventory=EntityManager.HasComponent<RECONWeaponInventory>(entity)
                    ?EntityManager.GetComponentData<RECONWeaponInventory>(entity):default;
                var cosmetics=EntityManager.HasComponent<RECONPlayerCosmeticState>(entity)
                    ?EntityManager.GetComponentData<RECONPlayerCosmeticState>(entity):default;
                bool isLocal=EntityManager.HasComponent<GhostOwnerIsLocal>(entity);
                int weaponType=SelectedWeaponType(inventory);
                if(weaponType==0)weaponType=weapon.ShotWeaponType;

                livePlayers.Add(entity);
                registry.SynchronizePlayer(entity,isLocal,weaponType,cosmetics.WeaponSkinId);

                if(!eventStates.TryGetValue(entity,out var events))
                {
                    eventStates[entity]=new EventState
                    {
                        ShotSequence=weapon.ShotSequence,
                        ImpactSequence=weapon.ImpactSequence,
                        DamageSequence=vitals.DamageFeedbackSequence,
                        ArmorBreakSequence=vitals.ArmorBreakSequence,
                        IsReloading=weapon.IsReloading,
                        Initialized=true
                    };
                    registry.ProcessReload(entity,weapon.IsReloading);
                    continue;
                }

                if(weapon.IsReloading!=events.IsReloading)
                    registry.ProcessReload(entity,weapon.IsReloading);

                if(weapon.ShotSequence!=events.ShotSequence)
                    registry.ProcessShot(entity,isLocal);

                if(weapon.ImpactSequence!=events.ImpactSequence)
                    registry.ProcessImpact(weapon.ImpactKind,new Unity.Mathematics.float3(
                        weapon.ImpactX,weapon.ImpactY,weapon.ImpactZ));

                if(vitals.DamageFeedbackSequence!=events.DamageSequence)
                    registry.ProcessDamage(entity,vitals.ArmorBreakSequence!=events.ArmorBreakSequence);

                eventStates[entity]=new EventState
                {
                    ShotSequence=weapon.ShotSequence,
                    ImpactSequence=weapon.ImpactSequence,
                    DamageSequence=vitals.DamageFeedbackSequence,
                    ArmorBreakSequence=vitals.ArmorBreakSequence,
                    IsReloading=weapon.IsReloading,
                    Initialized=true
                };
            }

            var stale=new List<Entity>();
            foreach(var pair in eventStates)if(!livePlayers.Contains(pair.Key))stale.Add(pair.Key);
            foreach(var entity in stale)eventStates.Remove(entity);
            registry.RemoveMissing(livePlayers);
        }

        private static int SelectedWeaponType(RECONWeaponInventory inventory)
        {
            switch(inventory.SelectedSlot)
            {
                case 0:return inventory.Slot0Type;
                case 1:return inventory.Slot1Type;
                case 2:return inventory.Slot2Type;
                default:return 0;
            }
        }

        protected override void OnDestroy()
        {
            if(registry!=null)registry.ClearAll();
            eventStates.Clear();
        }
    }
}
