using Unity.Entities;
using Unity.Netcode;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>Bakes a networked world pickup. Add Ghost Authoring Component to the prefab root.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONLootItemAuthoring : MonoBehaviour
    {
        public enum PickupKind { Health = 0, Armor = 1, Ammunition = 2, Weapon = 3 }
        public enum WeaponClass { Rifle = 1, SMG = 2, Shotgun = 3, Sniper = 4, Pistol = 5 }
        [SerializeField] private PickupKind kind = PickupKind.Ammunition;
        [SerializeField, Min(1)] private int amount = 30;
        [SerializeField, Min(0.5f)] private float pickupRadius = 3f;
        [SerializeField] private WeaponClass weaponClass = WeaponClass.Rifle;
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
                    ReserveAmmo = -1
                });
            }
        }
    }
    /// <summary>Replicated pickup definition; the server destroys the Ghost after collection.</summary>
    public struct RECONLootItem : IComponentData
    {
        [GhostField] public int Kind; // 0 Health, 1 Armor, 2 Ammunition
        [GhostField] public int Amount;
        [GhostField] public float PickupRadius;
        [GhostField] public int WeaponClass;
        [GhostField] public int MagazineAmmo;
        [GhostField] public int ReserveAmmo;
    }
}
