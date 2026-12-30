using Unity.Entities;
using Unity.Netcode;
using Unity.Mathematics;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Identifies an ECS player entity spawned by the dedicated server.
    /// </summary>
    public struct RECONPlayerTag : IComponentData
    {
    }

    /// <summary>Server-only metadata attached to a separately baked player hitbox collider entity.</summary>
    public struct RECONPlayerHitbox : IComponentData
    {
        public Entity PlayerEntity;
        public int Region; // 1 = head
        public float DamageMultiplier;
    }

    [System.Serializable]
    public struct RECONPlayerCosmeticState : IComponentData
    {
        [GhostField] public int OperatorSkinId;
        [GhostField] public int WeaponSkinId;
        [GhostField] public int ParachuteId;
        [GhostField] public int BannerId;
        [GhostField] public int EmblemId;
    }
    public static class RECONCosmeticId
    {
        public static int Hash(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return 0;
            unchecked { uint hash=2166136261; for(int i=0;i<value.Length;i++){hash^=char.ToLowerInvariant(value[i]);hash*=16777619;}
                int result=(int)(hash&0x7fffffff);return result==0?1:result; }
        }
    }

    /// <summary>
    /// Replicated vitals. Only server gameplay systems should modify these values.
    /// </summary>
    [System.Serializable]
    public struct RECONPlayerVitals : IComponentData
    {
        [GhostField] public int Health;
        [GhostField] public int MaxHealth;
        [GhostField] public int MatchCash; // Per-match gameplay currency only; never sourced from lobby/account balances.
        [GhostField] public int Armor;
        [GhostField] public int MaxArmor;
        [GhostField] public bool IsEliminated;
        [GhostField] public float DamageReceived;
        [GhostField] public int LastKillerNetworkId;
        [GhostField] public int EliminationSequence;
        [GhostField] public int MatchEliminationOrder; // Server-assigned latest elimination order; zero while alive.
        [GhostField] public int DamageDirectionSequence;
        [GhostField] public float DamageDirectionX;
        [GhostField] public float DamageDirectionZ;
        [GhostField] public int DamageFeedbackSequence;
        [GhostField] public int LastArmorDamage;
        [GhostField] public int LastHealthDamage;
        [GhostField] public int LastDamageSource; // 1 = player weapon, 2 = safe zone/environment, 3 = grenade pressure blast, 4 = grenade shrapnel, 5 = proximity mine, 6 = tripwire
        [GhostField] public int ArmorBreakSequence;
        [GhostField] public int Bandages;
        [GhostField] public int Medkits;
        [GhostField] public int Grenades;
        [GhostField] public int SmokeGrenades;
        [GhostField] public int Flashbangs;
        [GhostField] public int ProximityMines;
        [GhostField] public int Tripwires;
        [GhostField] public int Barricades;
        [GhostField] public int KeycardMask; // bit 0 = blue, bit 1 = red, bit 2 = gold
        [GhostField] public int TripwireEventSequence;
        [GhostField] public int LastTripwireDamage;
        [GhostField] public bool LastTripwireElimination;
        [GhostField] public float FlashRemaining;
        [GhostField] public bool IsHealing;
        [GhostField] public float HealProgress;
        [GhostField] public int HealItemKind; // 1 bandage, 2 medkit
        [GhostField] public int HealSequence;
        [GhostField] public int LastHealAmount;
        public float HealEndTime;
        public int HealStartDamageSequence;
    }

    /// <summary>
    /// Predicted input collected locally and synchronized through Netcode's command stream.
    /// Keep this payload compact because it is sent every simulation tick.
    /// </summary>
    [GhostComponent(PrefabType = GhostPrefabType.AllPredicted)]
    public struct RECONPlayerInput : IInputComponentData
    {
        public float2 Move;
        public float LookYaw;
        public InputEvent Jump;
        public bool Sprint;
        public sbyte LeanDirection;
        public bool FireHeld;
        public bool AimHeld;
        public float AimPitchDegrees;
        public InputEvent Reload;
        public InputEvent Pickup;
        public InputEvent DropWeapon;
        public InputEvent UseHeal;
        public InputEvent ThrowGrenade;
        public InputEvent DisarmMine;
        public InputEvent DeployTripwire;
        public InputEvent DeployBarricade;
        public InputEvent InteractDoor;
        public InputEvent OpenSupplyDrop;
        public bool GrenadeHeld;
        public bool SmokeGrenadeHeld;
        public bool FlashbangHeld;
        public bool ProximityMineHeld;
        public int WeaponSlotRequest; // -1 none, 0-2 selects a slot
        public InputEvent AircraftJump;
        public InputEvent SponsorRedeploy;
        public int SponsorRedeployTargetNetworkId;
        public InputEvent StanceToggle;
        public InputEvent VehicleHorn;
        public InputEvent VehicleInteract;
    }

    /// <summary>Replicated aircraft insertion state. 0 ground, 1 aboard, 2 freefall, 3 parachute, 4 landed.</summary>
    [System.Serializable]
    public struct RECONAircraftPlayerState : IComponentData
    {
        [GhostField] public byte State;
        [GhostField] public int DeploymentSequence;
        [GhostField] public float LandedRemaining;
        public float3 OriginalGravity;
        public float OriginalAirMaxSpeed;
        public float OriginalAirAcceleration;
        public float OriginalAirDrag;
        public bool HasOriginalMovementSettings;
    }

    /// <summary>Server-owned weapon tuning baked onto each player Ghost.</summary>
    public struct RECONWeaponConfig : IComponentData
    {
        public float Damage;
        public float Range;
        public float FireRate;
        public float ReloadDuration;
        public int MagazineCapacity;
        public int StartingReserveAmmo;
        public float SpreadDegrees;
        public float AimSpreadMultiplier;
        public float RecoilPerShot;
        public float RecoilRecoveryPerSecond;
    }

    /// <summary>Three replicated weapon slots. Weapon types: 0 empty, 1 rifle, 2 SMG, 3 shotgun, 4 sniper, 5 pistol.</summary>
    [System.Serializable]
    public struct RECONWeaponInventory : IComponentData
    {
        [GhostField] public int SelectedSlot;
        [GhostField] public int Slot0Type; [GhostField] public int Slot0Magazine; [GhostField] public int Slot0Reserve;
        [GhostField] public int Slot1Type; [GhostField] public int Slot1Magazine; [GhostField] public int Slot1Reserve;
        [GhostField] public int Slot2Type; [GhostField] public int Slot2Magazine; [GhostField] public int Slot2Reserve;
        // Four attachment categories per weapon slot: optic, barrel, magazine, grip.
        [GhostField] public int Slot0Optic; [GhostField] public int Slot0Barrel; [GhostField] public int Slot0AttachmentMagazine; [GhostField] public int Slot0Grip;
        [GhostField] public int Slot1Optic; [GhostField] public int Slot1Barrel; [GhostField] public int Slot1AttachmentMagazine; [GhostField] public int Slot1Grip;
        [GhostField] public int Slot2Optic; [GhostField] public int Slot2Barrel; [GhostField] public int Slot2AttachmentMagazine; [GhostField] public int Slot2Grip;
    }

    /// <summary>Server-assigned squad identity. Party backend must assign the same ID to party members.</summary>
    public struct RECONSquadMembership : IComponentData
    {
        [GhostField] public int SquadId;
    }

    /// <summary>Replicated match lifecycle snapshot, copied to each player Ghost by the server.</summary>
    [System.Serializable]
    public struct RECONMatchRuntime : IComponentData
    {
        [GhostField] public int State; // 0 Waiting, 1 Warmup, 2 InProgress, 3 Completed
        [GhostField] public int AlivePlayers;
        [GhostField] public float RemainingTime;
        [GhostField] public float WarmupRemaining;
        [GhostField] public int WinnerNetworkId;
        [GhostField] public int MatchSequence;
        [GhostField] public int ConnectedPlayers;
        [GhostField] public int ExpectedPlayers;
        [GhostField] public bool RosterReady;
        [GhostField] public int ParticipantsAtStart;
        [GhostField] public int TotalEliminations;
        [GhostField] public bool SafeZoneActive;
        [GhostField] public bool SafeZoneShrinking;
        [GhostField] public int SafeZonePhase;
        [GhostField] public int SafeZoneTotalPhases;
        [GhostField] public float SafeZoneRadius;
        [GhostField] public float SafeZoneTargetRadius;
        [GhostField] public float SafeZoneWaitRemaining;
        [GhostField] public float SafeZoneShrinkRemaining;
        [GhostField] public float2 SafeZoneCenter;
        [GhostField] public byte AircraftPhase; // 0 waiting, 1 initial pass, 2 scheduled, 3 redeployment pass, 4 closed
        [GhostField] public int AircraftPassSequence;
        [GhostField] public int AircraftDirection;
        [GhostField] public float3 AircraftPosition;
        [GhostField] public float AircraftAltitude;
        [GhostField] public float AircraftPassDuration;
        [GhostField] public float AircraftPassRemaining;
        [GhostField] public float AircraftJumpWindowRemaining;
        [GhostField] public float NextAircraftRemaining;
        public float SafeZoneDamageTimer;
    }

    /// <summary>Server-side match rules baked onto player Ghosts.</summary>
    public struct RECONMatchConfig : IComponentData
    {
        public int MaximumPlayers;
        public int MinimumPlayers;
        public float WarmupDuration;
        public float MatchDuration;
    }

    /// <summary>Replicated combat totals maintained only by the server.</summary>
    [System.Serializable]
    public struct RECONCombatStats : IComponentData
    {
        [GhostField] public int Kills;
        [GhostField] public float DamageDealt;
        [GhostField] public int HitConfirmSequence;
        [GhostField] public int EliminationConfirmSequence;
        [GhostField] public int LastHitDamage;
        [GhostField] public int HeadshotConfirmSequence;
        [GhostField] public bool LastHitWasHeadshot;
    }

    /// <summary>Ammo and reload state replicated from the authoritative server.</summary>
    [System.Serializable]
    public struct RECONWeaponState : IComponentData
    {
        [GhostField] public int MagazineAmmo;
        [GhostField] public int ReserveAmmo;
        [GhostField] public bool IsReloading;
        [GhostField] public bool IsAiming;
        [GhostField] public float RecoilPitch;
        [GhostField] public float RecoilYaw;
        [GhostField] public int ShotSequence;
        [GhostField] public int ShotWeaponType;
        [GhostField] public int ImpactSequence;
        [GhostField] public int ImpactKind; // 1 player/flesh, 2 world surface
        [GhostField] public float ImpactX;
        [GhostField] public float ImpactY;
        [GhostField] public float ImpactZ;
        public float LastShotTime;
        public float NextAllowedShotTime;
        public float ReloadEndTime;
    }

    /// <summary>
    /// Replicated movement state. Transform position/rotation are synchronized by Ghost authoring.
    /// </summary>
    [System.Serializable]
    public struct RECONPlayerMovementState : IComponentData
    {
        [GhostField] public float VerticalVelocity;
        [GhostField] public bool IsGrounded;
        [GhostField] public bool IsCrouching;
        [GhostField] public sbyte LeanDirection;
        [GhostField] public bool IsInCover;
        [GhostField] public float3 CoverNormal;
        [GhostField] public int CoverTransitionSequence;
        [GhostField] public bool IsInVehicle;
        [GhostField] public byte VehicleSeatIndex;
    }

    /// <summary>
    /// Shared movement tuning baked onto the player Ghost.
    /// </summary>
    public struct RECONPlayerMovementConfig : IComponentData
    {
        public float WalkSpeed;
        public float SprintSpeed;
        public float CrouchSpeed;
        public float JumpHeight;
        public float Gravity;
        public float GroundHeight;
        public float LookSensitivity;
    }

    /// <summary>Server-owned safe-zone tuning shared by all player Ghosts.</summary>
    public struct RECONSafeZoneConfig : IComponentData
    {
        public float InitialRadius;
        public float FirstTargetRadius;
        public float FinalRadius;
        public float InitialDelay;
        public float InterPhaseWait;
        public float ShrinkDuration;
        public float CountdownDuration;
        public float DamagePerTick;
        public float DamageInterval;
        public int TotalPhases;
        public float2 Center;
    }

    /// <summary>Server-local deployable placement cooldown.</summary>
    public struct RECONDeployablePlacementState : IComponentData { public float NextAllowedTime; }

    /// <summary>Server-local cooldown state for throwable requests.</summary>
    public struct RECONGrenadeThrowState : IComponentData
    {
        public float NextAllowedThrowTime;
        public float CookStartTime;
        public bool IsCooking;
        public int CookingType; // 1 fragmentation, 2 smoke, 3 flashbang, 4 proximity mine, 3 flashbang, 4 proximity mine
    }

    /// <summary>Replicated grenade projectile state; velocity and lifetime are server-owned.</summary>
    public struct RECONGrenade : IComponentData
    {
        [GhostField] public int OwnerNetworkId;
        [GhostField] public float FuseRemaining;
        [GhostField] public bool Exploded;
        [GhostField] public int ExplosionSequence;
        [GhostField] public int GrenadeType; // 1 fragmentation, 2 smoke, 3 flashbang, 4 proximity mine
        [GhostField] public float SmokeDuration;
        [GhostField] public bool MineArmed;
        [GhostField] public bool MineTriggered;
        public float TriggerRadius;
        public int FragmentCount;
        public float FragmentRange;
        public int FragmentDamage;
        public float FlashRadius;
        public float FlashDuration;
        public float MineTriggerRadius;
        public float MineDamage;
        public float3 Velocity;
        public float Gravity;
        public float BlastRadius;
        public float MaximumDamage;
        public float LifetimeRemaining;
    }

    /// <summary>Server-only grenade rules and prefab reference baked from the shared SubScene.</summary>
    public struct RECONGrenadeConfig : IComponentData
    {
        public Entity Prefab;
        public float LaunchSpeed;
        public float FuseSeconds;
        public float Gravity;
        public float BlastRadius;
        public float MaximumDamage;
        public float ThrowCooldown;
        public float BounceDamping;
        public float PostExplosionLifetime;
        public int MaximumInventory;
        public float SmokeCloudDuration;
        public float SmokeCloudRadius;
        public int MaximumSmokeInventory;
        public int FragmentCount;
        public float FragmentRange;
        public int FragmentDamage;
        public float FlashRadius;
        public float FlashDuration;
        public float MineTriggerRadius;
        public float MineDamage;
    }

    /// <summary>Replicated tripwire or barricade state.</summary>
    public struct RECONDeployable : IComponentData
    {
        [GhostField] public int OwnerNetworkId;
        [GhostField] public int Kind;
        [GhostField] public bool Triggered;
        [GhostField] public int TriggerSequence;
        [GhostField] public int Health;
        [GhostField] public int MaxHealth;
        [GhostField] public int DamageSequence;
        [GhostField] public byte DamageStage;
        [GhostField] public bool IsDestroyed;
        [GhostField] public float DespawnRemaining;
        [GhostField] public float WireHalfLength;
        public int ClientPresentedDamageSequence;
        public bool ClientHasPresentedDamage;
    }
    public struct RECONDeployableConfig : IComponentData
    {
        public Entity TripwirePrefab;
        public Entity BarricadePrefab;
        public int MaximumTripwires;
        public int MaximumBarricades;
        public float PlacementDistance;
        public float PlacementCooldown;
        public float TripwireHalfLength;
        public int BarricadeHealth;
        public int TripwireDamage;
    }

    [DisallowMultipleComponent]
    public sealed class RECONPlayerAuthoring : MonoBehaviour
    {
        [Header("Vitals")]
        [SerializeField, Min(1)] private int startingHealth = 200;
        [SerializeField, Min(0)] private int startingArmor = 0;
        [SerializeField, Min(0)] private int maximumArmor = 100;

        [Header("Starter Weapon")]
        [SerializeField, Min(0f)] private float weaponDamage = 25f;
        [SerializeField, Min(0.1f)] private float weaponRange = 200f;
        [SerializeField, Min(0.1f)] private float weaponFireRate = 8f;
        [SerializeField, Min(0f)] private float weaponReloadDuration = 2f;
        [SerializeField, Min(1)] private int weaponMagazineCapacity = 30;
        [SerializeField, Min(0)] private int weaponStartingReserveAmmo = 120;

        [Header("Movement")]
        [SerializeField, Min(0f)] private float walkSpeed = 4f;
        [SerializeField, Min(0f)] private float sprintSpeed = 7f;
        [SerializeField, Min(0f)] private float crouchSpeed = 2.2f;
        [SerializeField, Min(0f)] private float jumpHeight = 1.5f;
        [SerializeField, Min(0f)] private float gravity = 20f;
        [SerializeField] private float groundHeight = 1f;
        [SerializeField, Min(0f)] private float lookSensitivity = 1f;

        [Header("Battle Royale Match")]
        [SerializeField, Range(2, 100)] private int maximumPlayers = 100;
        [SerializeField, Range(2, 100)] private int minimumPlayers = 2;
        [SerializeField, Min(0f)] private float matchWarmupDuration = 30f;
        [SerializeField, Min(1f)] private float matchDuration = 900f;

        [Header("Battle Royale Safe Zone")]
        [SerializeField, Min(1f)] private float safeZoneInitialRadius = 1500f;
        [SerializeField, Min(1f)] private float safeZoneFirstTargetRadius = 1100f;
        [SerializeField, Min(1f)] private float safeZoneFinalRadius = 50f;
        [SerializeField, Min(0f)] private float safeZoneInitialDelay = 90f;
        [SerializeField, Min(0f)] private float safeZoneInterPhaseWait = 60f;
        [SerializeField, Min(1f)] private float safeZoneShrinkDuration = 120f;
        [SerializeField, Min(0f)] private float safeZoneCountdownDuration = 10f;
        [SerializeField, Min(0f)] private float safeZoneDamagePerTick = 5f;
        [SerializeField, Min(0.1f)] private float safeZoneDamageInterval = 1f;
        [SerializeField, Range(1, 8)] private int safeZoneTotalPhases = 5;
        [SerializeField] private Vector2 safeZoneCenter = Vector2.zero;

        private sealed class Baker : Unity.Entities.Baker<RECONPlayerAuthoring>
        {
            public override void Bake(RECONPlayerAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);

                AddComponent<RECONPlayerTag>(entity);
                AddComponent(entity, new RECONPlayerVitals
                {
                    Health = Mathf.Max(1, authoring.startingHealth),
                    MaxHealth = Mathf.Max(1, authoring.startingHealth),
                    MatchCash = 0,
                    Armor = Mathf.Clamp(authoring.startingArmor, 0, Mathf.Max(0, authoring.maximumArmor)),
                    MaxArmor = Mathf.Max(0, authoring.maximumArmor),
                    IsEliminated = false
                });
                AddComponent<RECONMatchRuntime>(entity);
                AddComponent(entity, new RECONMatchConfig
                {
                    MaximumPlayers = Mathf.Clamp(authoring.maximumPlayers, 2, 100),
                    MinimumPlayers = Mathf.Clamp(authoring.minimumPlayers, 2, Mathf.Clamp(authoring.maximumPlayers, 2, 100)),
                    WarmupDuration = Mathf.Max(0f, authoring.matchWarmupDuration),
                    MatchDuration = Mathf.Max(1f, authoring.matchDuration)
                });
                AddComponent(entity, new RECONSafeZoneConfig
                {
                    InitialRadius = Mathf.Max(1f, authoring.safeZoneInitialRadius),
                    FirstTargetRadius = Mathf.Clamp(authoring.safeZoneFirstTargetRadius, 1f, authoring.safeZoneInitialRadius),
                    FinalRadius = Mathf.Clamp(authoring.safeZoneFinalRadius, 1f, authoring.safeZoneFirstTargetRadius),
                    InitialDelay = Mathf.Max(0f, authoring.safeZoneInitialDelay),
                    InterPhaseWait = Mathf.Max(0f, authoring.safeZoneInterPhaseWait),
                    ShrinkDuration = Mathf.Max(1f, authoring.safeZoneShrinkDuration),
                    CountdownDuration = Mathf.Clamp(authoring.safeZoneCountdownDuration, 0f, authoring.safeZoneInitialDelay),
                    DamagePerTick = Mathf.Max(0f, authoring.safeZoneDamagePerTick),
                    DamageInterval = Mathf.Max(0.1f, authoring.safeZoneDamageInterval),
                    TotalPhases = Mathf.Max(1, authoring.safeZoneTotalPhases),
                    Center = authoring.safeZoneCenter
                });
                AddComponent<RECONPlayerInput>(entity);
                AddComponent<RECONGrenadeThrowState>(entity);
                AddComponent<RECONDeployablePlacementState>(entity);
                AddComponent<RECONCombatStats>(entity);
                AddComponent(entity, new RECONWeaponInventory
                {
                    SelectedSlot = 0,
                    Slot0Type = 1,
                    Slot0Magazine = Mathf.Max(1, authoring.weaponMagazineCapacity),
                    Slot0Reserve = Mathf.Max(0, authoring.weaponStartingReserveAmmo)
                });
                AddComponent(entity, new RECONWeaponConfig
                {
                    Damage = Mathf.Max(0f, authoring.weaponDamage),
                    Range = Mathf.Max(0.1f, authoring.weaponRange),
                    FireRate = Mathf.Max(0.1f, authoring.weaponFireRate),
                    ReloadDuration = Mathf.Max(0f, authoring.weaponReloadDuration),
                    MagazineCapacity = Mathf.Max(1, authoring.weaponMagazineCapacity),
                    StartingReserveAmmo = Mathf.Max(0, authoring.weaponStartingReserveAmmo),
                    SpreadDegrees = 1.25f,
                    AimSpreadMultiplier = 0.45f,
                    RecoilPerShot = 0.65f,
                    RecoilRecoveryPerSecond = 2.2f
                });
                AddComponent(entity, new RECONWeaponState
                {
                    MagazineAmmo = Mathf.Max(1, authoring.weaponMagazineCapacity),
                    ReserveAmmo = Mathf.Max(0, authoring.weaponStartingReserveAmmo),
                    IsReloading = false,
                    IsAiming = false,
                    ShotSequence = 0,
                    RecoilPitch = 0f,
                    RecoilYaw = 0f,
                    LastShotTime = 0f,
                    NextAllowedShotTime = 0f,
                    ReloadEndTime = 0f
                });
                AddComponent(entity, new RECONPlayerMovementState
                {
                    VerticalVelocity = 0f,
                    IsGrounded = true,
                    IsCrouching = false
                });
                AddComponent(entity, new RECONPlayerMovementConfig
                {
                    WalkSpeed = Mathf.Max(0f, authoring.walkSpeed),
                    SprintSpeed = Mathf.Max(0f, authoring.sprintSpeed),
                    CrouchSpeed = Mathf.Max(0f, authoring.crouchSpeed),
                    JumpHeight = Mathf.Max(0f, authoring.jumpHeight),
                    Gravity = Mathf.Max(0f, authoring.gravity),
                    GroundHeight = authoring.groundHeight,
                    LookSensitivity = Mathf.Max(0f, authoring.lookSensitivity)
                });
            }
        }
    }
}
