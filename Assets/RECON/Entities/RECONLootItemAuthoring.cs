using Unity.Entities;
using Unity.Netcode;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>Bakes a networked world pickup. Add Ghost Authoring Component to the prefab root.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONLootItemAuthoring : MonoBehaviour
    {
        public enum PickupKind { Health = 0, Armor = 1, Ammunition = 2, Weapon = 3, Attachment = 4, Bandage = 5, Medkit = 6, Grenade = 7, SmokeGrenade = 8, Flashbang = 9, ProximityMine = 10, Tripwire = 11, Barricade = 12, Keycard = 13, MatchCash = 14 }
        public enum AttachmentCategory { Optic = 1, Barrel = 2, Magazine = 3, Grip = 4 }
        public enum WeaponClass { Rifle = 1, SMG = 2, Shotgun = 3, Sniper = 4, Pistol = 5 }
        [SerializeField] private PickupKind kind = PickupKind.Ammunition;
        [SerializeField, Min(1)] private int amount = 30;
        [SerializeField, Min(0.5f)] private float pickupRadius = 3f;
        [SerializeField] private WeaponClass weaponClass = WeaponClass.Rifle;
        [SerializeField] private AttachmentCategory attachmentCategory = AttachmentCategory.Optic;
        [SerializeField, Range(1, 2)] private int attachmentId = 1;
        [SerializeField, Range(1, 3)] private int keycardType = 1;
        [SerializeField] private LootRarity rarity = LootRarity.Common;
        private sealed class Baker : Baker<RECONLootItemAuthoring>
        {
            public override void Bake(RECONLootItemAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new RECONLootItem {
                    Kind = (int)authoring.kind,
                    Amount = Mathf.Max(1, authoring.amount),
                    PickupRadius = Mathf.Max(0.5f, authoring.pickupRadius),
                    WeaponClass = (int)authoring.weaponClass,
                    MagazineAmmo = -1,
                    ReserveAmmo = -1,
                    AttachmentCategory = (int)authoring.attachmentCategory,
                    AttachmentId = Mathf.Clamp(authoring.attachmentId, 1, 2),
                    KeycardType = Mathf.Clamp(authoring.keycardType, 1, 3),
                    Rarity = (int)authoring.rarity
                });
            }
        }
    }
    /// <summary>Replicated pickup definition; the server destroys the Ghost after collection.</summary>
    public struct RECONLootItem : IComponentData
    {
        [GhostField] public int Kind; // 0 Health, 1 Armor, 2 Ammo, 3 Weapon, 4 Attachment, 5 Bandage, 6 Medkit, 7 Frag, 8 Smoke, 9 Flash, 10 Mine, 11 Tripwire, 12 Barricade, 13 Keycard, 14 Match Cash
        [GhostField] public int Amount;
        [GhostField] public float PickupRadius;
        [GhostField] public int WeaponClass;
        [GhostField] public int MagazineAmmo;
        [GhostField] public int ReserveAmmo;
        [GhostField] public int AttachmentCategory;
        [GhostField] public int AttachmentId;
        [GhostField] public int OpticAttachment;
        [GhostField] public int BarrelAttachment;
        [GhostField] public int MagazineAttachment;
        [GhostField] public int GripAttachment;
        [GhostField] public int KeycardType; // 1 blue, 2 red, 3 gold
        [GhostField] public int Rarity; // LootRarity: 0 common, 1 uncommon, 2 rare, 3 epic, 4 legendary
        [GhostField] public int ExclusiveSquadId;
        [GhostField] public float ExclusiveUntil;
    }
}
