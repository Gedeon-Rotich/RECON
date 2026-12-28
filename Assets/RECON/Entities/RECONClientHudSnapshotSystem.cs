using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;
using Unity.Transforms;

namespace RECON
{
    /// <summary>Read-only snapshot of the locally owned, server-replicated player Ghost.</summary>
    public struct RECONClientHudSnapshot
    {
        public int Health;
        public int MaxHealth;
        public int MatchCash;
        public int Armor;
        public int MaxArmor;
        public int MagazineAmmo;
        public int ReserveAmmo;
        public int SelectedWeaponSlot;
        public int Slot0WeaponType;
        public int Slot1WeaponType;
        public int Slot2WeaponType;
        public int SelectedOptic;
        public int SelectedBarrel;
        public int SelectedMagazineAttachment;
        public int SelectedGrip;
        public bool IsReloading;
        public bool IsAiming;
        public float RecoilPitch;
        public float RecoilYaw;
        public bool IsEliminated;
        public int Kills;
        public float DamageDealt;
        public float DamageReceived;
        public int HitConfirmSequence;
        public int EliminationConfirmSequence;
        public int LastHitDamage;
        public int HeadshotConfirmSequence;
        public bool LastHitWasHeadshot;
        public int DamageDirectionSequence;
        public float DamageDirectionX;
        public float DamageDirectionZ;
        public int DamageFeedbackSequence;
        public int LastArmorDamage;
        public int LastHealthDamage;
        public int LastDamageSource;
        public int ArmorBreakSequence;
        public int Bandages;
        public int Medkits;
        public int Grenades;
        public int SmokeGrenades;
        public int Flashbangs;
        public int ProximityMines;
        public int Tripwires;
        public int Barricades;
        public int KeycardMask;
        public int TripwireEventSequence;
        public int LastTripwireDamage;
        public bool LastTripwireElimination;
        public float FlashRemaining;
        public bool IsHealing;
        public float HealProgress;
        public int HealItemKind;
        public int HealSequence;
        public int LastHealAmount;
        public int AlivePlayers;
        public int ConnectedPlayers;
        public int ExpectedPlayers;
        public bool RosterReady;
        public int ParticipantsAtStart;
        public float MatchRemainingTime;
        public float WarmupRemaining;
        public int MatchState;
        public int WinnerNetworkId;
        public bool SafeZoneActive;
        public bool SafeZoneShrinking;
        public int SafeZonePhase;
        public int SafeZoneTotalPhases;
        public float SafeZoneRadius;
        public float SafeZoneTargetRadius;
        public float SafeZoneWaitRemaining;
        public float SafeZoneShrinkRemaining;
        public float SafeZoneCenterX;
        public float SafeZoneCenterY;
        public byte AircraftPhase;
        public byte AircraftPlayerState;
        public byte RedeploymentFlowState;
        public bool HasUsedSponsorRedeployment;
        public int AircraftPassSequence;
        public float AircraftAltitude;
        public float AircraftPassRemaining;
        public float AircraftJumpWindowRemaining;
        public float NextAircraftRemaining;
        public float AircraftWorldX;
        public float AircraftWorldZ;
        public bool NearbyArmedMine;
        public float NearbyMineDistance;
        public float NearbyMineDirectionX;
        public float NearbyMineDirectionZ;
        public bool NearbyTriggeredTripwire;
        public bool SupplyDropVisible;
        public bool SupplyDropLanded;
        public float SupplyDropDistance;
        public float SupplyDropDirectionX;
        public float SupplyDropDirectionZ;
        public float PlayerWorldX;
        public float PlayerWorldZ;
        public float SupplyDropWorldX;
        public float SupplyDropWorldZ;
        public bool SupplyDropCanOpen;
        public bool SupplyDropOpening;
        public bool SupplyDropOpened;
        public bool SupplyDropContested;
        public float SupplyDropOpenProgress;
        public int SupplyDropOpeningPlayerNetworkId;
    }

    /// <summary>
    /// Client-only bridge from replicated Ghost components to ordinary uGUI.
    /// It never writes gameplay components or decides combat outcomes.
    /// </summary>
    public static class RECONClientHudEvents
    {
        public static event Action<RECONClientHudSnapshot> SnapshotUpdated;

        internal static void Publish(RECONClientHudSnapshot snapshot)
        {
            SnapshotUpdated?.Invoke(snapshot);
        }
    }
}

namespace RECON.Entities
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct RECONClientHudSnapshotSystem : ISystem
    {
        private EntityQuery mineQuery;
        private EntityQuery deployableQuery;
        private EntityQuery supplyDropQuery;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RECONPlayerTag>();
            mineQuery = state.GetEntityQuery(ComponentType.ReadOnly<RECONGrenade>(), ComponentType.ReadOnly<LocalTransform>());
            deployableQuery = state.GetEntityQuery(ComponentType.ReadOnly<RECONDeployable>(), ComponentType.ReadOnly<LocalTransform>());
            supplyDropQuery = state.GetEntityQuery(ComponentType.ReadOnly<RECONSupplyDrop>(), ComponentType.ReadOnly<LocalTransform>());
        }

        public void OnUpdate(ref SystemState state)
        {
            foreach (var (vitals, weapon, inventory, combat, match, deployment, redeployment, transform) in
                     SystemAPI.Query<
                         RefRO<RECONPlayerVitals>,
                         RefRO<RECONWeaponState>,
                         RefRO<RECONWeaponInventory>,
                         RefRO<RECONCombatStats>,
                         RefRO<RECONMatchRuntime>,
                         RefRO<RECONAircraftPlayerState>,
                         RefRO<RECONPlayerRedeploymentState>,
                         RefRO<LocalTransform>>()
                         .WithAll<RECONPlayerTag, GhostOwnerIsLocal>())
            {
                var health = vitals.ValueRO;
                var ammo = weapon.ValueRO;
                var loadout = inventory.ValueRO;
                var stats = combat.ValueRO;
                var matchState = match.ValueRO;
                bool nearbyArmedMine = false;
                float nearestMineDistance = 12f;
                float mineDirectionX = 0f;
                float mineDirectionZ = 0f;
                float3 playerPosition = transform.ValueRO.Position;
                bool nearbyTriggeredTripwire = false;
                bool supplyDropVisible = false;
                bool supplyDropLanded = false;
                float supplyDropDistance = float.MaxValue;
                float supplyDropDirectionX = 0f;
                float supplyDropDirectionZ = 0f;
                float supplyDropWorldX = 0f;
                float supplyDropWorldZ = 0f;
                bool supplyDropCanOpen = false;
                bool supplyDropOpening = false;
                bool supplyDropOpened = false;
                bool supplyDropContested = false;
                float supplyDropOpenProgress = 0f;
                int supplyDropOpeningPlayerNetworkId = 0;
                using (var deployables = deployableQuery.ToEntityArray(Allocator.Temp))
                {
                    for (int i = 0; i < deployables.Length; i++)
                    {
                        Entity deployableEntity = deployables[i];
                        var deployable = state.EntityManager.GetComponentData<RECONDeployable>(deployableEntity);
                        if (deployable.Kind != 1 || !deployable.Triggered)
                            continue;
                        float distanceSq = math.distancesq(playerPosition,
                            state.EntityManager.GetComponentData<LocalTransform>(deployableEntity).Position);
                        if (distanceSq <= 25f * 25f)
                        {
                            nearbyTriggeredTripwire = true;
                            break;
                        }
                    }
                }
                using (var mines = mineQuery.ToEntityArray(Allocator.Temp))
                {
                    for (int i = 0; i < mines.Length; i++)
                    {
                        Entity mineEntity = mines[i];
                        var mine = state.EntityManager.GetComponentData<RECONGrenade>(mineEntity);
                        if (mine.GrenadeType != 4 || !mine.MineArmed || mine.Exploded)
                            continue;
                        float3 delta = state.EntityManager.GetComponentData<LocalTransform>(mineEntity).Position - playerPosition;
                        float distance = math.length(delta);
                        if (distance >= nearestMineDistance)
                            continue;
                        float3 localDirection = math.mul(math.inverse(transform.ValueRO.Rotation), new float3(delta.x, 0f, delta.z));
                        nearbyArmedMine = true;
                        nearestMineDistance = distance;
                        mineDirectionX = localDirection.x;
                        mineDirectionZ = localDirection.z;
                    }
                }

                using (var drops = supplyDropQuery.ToEntityArray(Allocator.Temp))
                {
                    for (int i = 0; i < drops.Length; i++)
                    {
                        Entity dropEntity = drops[i];
                        var drop = state.EntityManager.GetComponentData<RECONSupplyDrop>(dropEntity);
                        float3 delta = state.EntityManager.GetComponentData<LocalTransform>(dropEntity).Position - playerPosition;
                        float distance = math.length(delta);
                        if (distance >= supplyDropDistance)
                            continue;
                        float3 localDirection = math.mul(math.inverse(transform.ValueRO.Rotation), new float3(delta.x, 0f, delta.z));
                        supplyDropVisible = true;
                        supplyDropLanded = drop.IsLanded;
                        supplyDropDistance = distance;
                        supplyDropDirectionX = localDirection.x;
                        supplyDropDirectionZ = localDirection.z;
                        supplyDropWorldX = state.EntityManager.GetComponentData<LocalTransform>(dropEntity).Position.x;
                        supplyDropWorldZ = state.EntityManager.GetComponentData<LocalTransform>(dropEntity).Position.z;
                        supplyDropCanOpen = drop.IsLanded && !drop.IsOpened && distance <= 3.5f;
                        supplyDropOpening = drop.IsOpening;
                        supplyDropOpened = drop.IsOpened;
                        supplyDropContested = drop.IsContested;
                        supplyDropOpenProgress = drop.OpenProgress;
                        supplyDropOpeningPlayerNetworkId = drop.OpeningPlayerNetworkId;
                    }
                }

                RECONClientHudEvents.Publish(new RECONClientHudSnapshot
                {
                    Health = health.Health,
                    MaxHealth = health.MaxHealth,
                    MatchCash = health.MatchCash,
                    Armor = health.Armor,
                    MaxArmor = health.MaxArmor,
                    MagazineAmmo = ammo.MagazineAmmo,
                    ReserveAmmo = ammo.ReserveAmmo,
                    SelectedWeaponSlot = loadout.SelectedSlot,
                    Slot0WeaponType = loadout.Slot0Type,
                    Slot1WeaponType = loadout.Slot1Type,
                    Slot2WeaponType = loadout.Slot2Type,
                    SelectedOptic = RECONWeaponAttachmentUtility.Get(loadout, loadout.SelectedSlot, 1),
                    SelectedBarrel = RECONWeaponAttachmentUtility.Get(loadout, loadout.SelectedSlot, 2),
                    SelectedMagazineAttachment = RECONWeaponAttachmentUtility.Get(loadout, loadout.SelectedSlot, 3),
                    SelectedGrip = RECONWeaponAttachmentUtility.Get(loadout, loadout.SelectedSlot, 4),
                    IsReloading = ammo.IsReloading,
                    IsAiming = ammo.IsAiming,
                    RecoilPitch = ammo.RecoilPitch,
                    RecoilYaw = ammo.RecoilYaw,
                    IsEliminated = health.IsEliminated,
                    Kills = stats.Kills,
                    DamageDealt = stats.DamageDealt,
                    DamageReceived = health.DamageReceived,
                    HitConfirmSequence = stats.HitConfirmSequence,
                    EliminationConfirmSequence = stats.EliminationConfirmSequence,
                    LastHitDamage = stats.LastHitDamage,
                    HeadshotConfirmSequence = stats.HeadshotConfirmSequence,
                    LastHitWasHeadshot = stats.LastHitWasHeadshot,
                    DamageDirectionSequence = health.DamageDirectionSequence,
                    DamageDirectionX = health.DamageDirectionX,
                    DamageDirectionZ = health.DamageDirectionZ,
                    DamageFeedbackSequence = health.DamageFeedbackSequence,
                    LastArmorDamage = health.LastArmorDamage,
                    LastHealthDamage = health.LastHealthDamage,
                    LastDamageSource = health.LastDamageSource,
                    ArmorBreakSequence = health.ArmorBreakSequence,
                    Bandages = health.Bandages,
                    Medkits = health.Medkits,
                    Grenades = health.Grenades,
                    SmokeGrenades = health.SmokeGrenades,
                    Flashbangs = health.Flashbangs,
                    ProximityMines = health.ProximityMines,
                    Tripwires = health.Tripwires,
                    Barricades = health.Barricades,
                    KeycardMask = health.KeycardMask,
                    TripwireEventSequence = health.TripwireEventSequence,
                    LastTripwireDamage = health.LastTripwireDamage,
                    LastTripwireElimination = health.LastTripwireElimination,
                    FlashRemaining = health.FlashRemaining,
                    IsHealing = health.IsHealing,
                    HealProgress = health.HealProgress,
                    HealItemKind = health.HealItemKind,
                    HealSequence = health.HealSequence,
                    LastHealAmount = health.LastHealAmount,
                    AlivePlayers = matchState.AlivePlayers,
                    ConnectedPlayers = matchState.ConnectedPlayers,
                    ExpectedPlayers = matchState.ExpectedPlayers,
                    RosterReady = matchState.RosterReady,
                    ParticipantsAtStart = matchState.ParticipantsAtStart,
                    MatchRemainingTime = matchState.RemainingTime,
                    WarmupRemaining = matchState.WarmupRemaining,
                    MatchState = matchState.State,
                    WinnerNetworkId = matchState.WinnerNetworkId,
                    SafeZoneActive = matchState.SafeZoneActive,
                    SafeZoneShrinking = matchState.SafeZoneShrinking,
                    SafeZonePhase = matchState.SafeZonePhase,
                    SafeZoneTotalPhases = matchState.SafeZoneTotalPhases,
                    SafeZoneRadius = matchState.SafeZoneRadius,
                    SafeZoneTargetRadius = matchState.SafeZoneTargetRadius,
                    SafeZoneWaitRemaining = matchState.SafeZoneWaitRemaining,
                    SafeZoneShrinkRemaining = matchState.SafeZoneShrinkRemaining,
                    SafeZoneCenterX = matchState.SafeZoneCenter.x,
                    SafeZoneCenterY = matchState.SafeZoneCenter.y,
                    AircraftPhase = matchState.AircraftPhase,
                    AircraftPlayerState = deployment.ValueRO.State,
                    RedeploymentFlowState = redeployment.ValueRO.FlowState,
                    HasUsedSponsorRedeployment = redeployment.ValueRO.HasUsedSponsorRedeployment,
                    AircraftPassSequence = matchState.AircraftPassSequence,
                    AircraftAltitude = matchState.AircraftAltitude,
                    AircraftPassRemaining = matchState.AircraftPassRemaining,
                    AircraftJumpWindowRemaining = matchState.AircraftJumpWindowRemaining,
                    NextAircraftRemaining = matchState.NextAircraftRemaining,
                    AircraftWorldX = matchState.AircraftPosition.x,
                    AircraftWorldZ = matchState.AircraftPosition.z,
                    NearbyArmedMine = nearbyArmedMine,
                    NearbyMineDistance = nearbyArmedMine ? nearestMineDistance : 0f,
                    NearbyMineDirectionX = mineDirectionX,
                    NearbyMineDirectionZ = mineDirectionZ,
                    NearbyTriggeredTripwire = nearbyTriggeredTripwire,
                    SupplyDropVisible = supplyDropVisible,
                    SupplyDropLanded = supplyDropLanded,
                    SupplyDropDistance = supplyDropVisible ? supplyDropDistance : 0f,
                    SupplyDropDirectionX = supplyDropDirectionX,
                    SupplyDropDirectionZ = supplyDropDirectionZ,
                    PlayerWorldX = playerPosition.x,
                    PlayerWorldZ = playerPosition.z,
                    SupplyDropWorldX = supplyDropWorldX,
                    SupplyDropWorldZ = supplyDropWorldZ,
                    SupplyDropCanOpen = supplyDropCanOpen,
                    SupplyDropOpening = supplyDropOpening,
                    SupplyDropOpened = supplyDropOpened,
                    SupplyDropContested = supplyDropContested,
                    SupplyDropOpenProgress = supplyDropOpenProgress,
                    SupplyDropOpeningPlayerNetworkId = supplyDropOpeningPlayerNetworkId
                });

                // There should be exactly one locally owned player Ghost.
                break;
            }
        }
    }
}
