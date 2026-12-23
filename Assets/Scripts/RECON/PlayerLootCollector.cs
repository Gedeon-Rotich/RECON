using UnityEngine;

namespace RECON
{
    public class PlayerLootCollector : MonoBehaviour
    {
        [Header("Pickup Settings")]
        [SerializeField] private float pickupRadius = 3f;
        [SerializeField] private KeyCode pickupKey = KeyCode.E;
        [SerializeField] private LayerMask lootLayer = ~0;

        private PlayerHealth playerHealth;
        private WeaponInventory weaponInventory;

        private void Awake()
        {
            playerHealth = GetComponent<PlayerHealth>();
            weaponInventory = GetComponent<WeaponInventory>();

            if (playerHealth == null)
                Debug.LogError("PlayerLootCollector requires PlayerHealth!", this);

            pickupRadius = Mathf.Max(0.1f, pickupRadius);
        }

        private void Update()
        {
            if (Input.GetKeyDown(pickupKey) || MobileInput.PickupPressed)
                TryPickupNearest();
        }

        /// <summary>
        /// Attempts to collect the closest eligible loot item.
        /// Can be called by desktop input, mobile UI, or other local systems.
        /// Multiplayer collection must later be validated by the server.
        /// </summary>
        public void TryPickupNearest()
        {
            if (playerHealth == null || playerHealth.IsEliminated)
                return;

            Collider[] nearbyObjects = Physics.OverlapSphere(
                transform.position,
                pickupRadius,
                lootLayer
            );

            LootItem nearestLoot = null;
            float nearestDistance = float.MaxValue;

            foreach (Collider nearbyObject in nearbyObjects)
            {
                if (nearbyObject == null)
                    continue;

                LootItem loot = nearbyObject.GetComponentInParent<LootItem>();

                if (loot == null || loot.IsCollected ||
                    !loot.CanBeCollected(transform))
                    continue;

                float distance = (transform.position - loot.transform.position).sqrMagnitude;

                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearestLoot = loot;
                }
            }

            if (nearestLoot != null)
                CollectLoot(nearestLoot);
        }

        private void CollectLoot(LootItem loot)
        {
            if (loot == null || loot.IsCollected)
                return;

            bool collected = false;

            switch (loot.Type)
            {
                case LootType.Health:
                    float healthBefore = playerHealth.CurrentHealth;
                    playerHealth.AddHealth(loot.Amount);
                    collected = playerHealth.CurrentHealth > healthBefore;
                    break;

                case LootType.Armor:
                    float armorBefore = playerHealth.CurrentArmor;
                    playerHealth.AddArmor(loot.Amount);
                    collected = playerHealth.CurrentArmor > armorBefore;
                    break;

                case LootType.Ammunition:
                    WeaponController activeWeapon = GetActiveWeapon();

                    if (activeWeapon == null)
                    {
                        Debug.Log("No active weapon found for ammunition pickup.", this);
                        return;
                    }

                    int reserveBefore = activeWeapon.ReserveAmmo;
                    activeWeapon.AddAmmo(loot.Amount);
                    collected = activeWeapon.ReserveAmmo > reserveBefore;
                    break;

                case LootType.Weapon:
                    // LootItem currently has no weapon prefab or weapon-data
                    // reference, so replacing/adding a weapon is not safe to
                    // implement until that data model is added.
                    Debug.Log("Weapon pickup data is not configured yet.", this);
                    return;

                default:
                    Debug.LogWarning("Unknown loot type: " + loot.Type, loot);
                    return;
            }

            // Do not destroy useful loot when the player is already full,
            // the amount is invalid, or the pickup had no effect.
            if (!collected)
                return;

            Debug.Log("Collected: " + loot.ItemName);
            loot.Collect();
        }

        private WeaponController GetActiveWeapon()
        {
            if (weaponInventory != null && weaponInventory.CurrentWeapon != null)
                return weaponInventory.CurrentWeapon;

            // Fallback for player setups that do not use WeaponInventory.
            return GetComponentInChildren<WeaponController>();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, pickupRadius);
        }
    }
}