using UnityEngine;

namespace RECON
{
    public class PlayerLootCollector : MonoBehaviour
    {
        [Header("Pickup Settings")]
        [Min(0.1f)] [SerializeField] private float pickupRadius = 3f;
        [SerializeField] private KeyCode pickupKey = KeyCode.E;
        [SerializeField] private LayerMask lootLayer = ~0;

        private const int InitialColliderBufferSize = 32;
        private Collider[] nearbyColliderBuffer =
            new Collider[InitialColliderBufferSize];

        private PlayerHealth playerHealth;
        private WeaponInventory weaponInventory;

        private void Awake()
        {
            playerHealth = GetComponent<PlayerHealth>();
            weaponInventory = GetComponent<WeaponInventory>();

            if (playerHealth == null)
                Debug.LogError("PlayerLootCollector requires PlayerHealth!", this);
        }

        private void OnValidate()
        {
            pickupRadius = Mathf.Max(0.1f, pickupRadius);
        }

        private void Update()
        {
            if (Input.GetKeyDown(pickupKey) || MobileInput.PickupPressed)
                TryPickupNearest();
        }

        /// <summary>
        /// Attempts to collect the closest eligible loot item.
        /// Multiplayer collection must be validated by the server.
        /// </summary>
        public void TryPickupNearest()
        {
            if (playerHealth == null || playerHealth.IsEliminated)
                return;

            int hitCount = Physics.OverlapSphereNonAlloc(
                transform.position,
                pickupRadius,
                nearbyColliderBuffer,
                lootLayer,
                QueryTriggerInteraction.Collide
            );

            // Grow and retry only in unusually crowded pickup areas.
            if (hitCount == nearbyColliderBuffer.Length)
            {
                System.Array.Resize(
                    ref nearbyColliderBuffer,
                    nearbyColliderBuffer.Length * 2
                );

                hitCount = Physics.OverlapSphereNonAlloc(
                    transform.position,
                    pickupRadius,
                    nearbyColliderBuffer,
                    lootLayer,
                    QueryTriggerInteraction.Collide
                );
            }

            LootItem nearestLoot = null;
            float nearestDistance = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                Collider nearbyObject = nearbyColliderBuffer[i];

                if (nearbyObject == null)
                    continue;

                LootItem loot = nearbyObject.GetComponentInParent<LootItem>();

                if (loot == null || loot.IsCollected ||
                    !loot.CanBeCollected(transform))
                    continue;

                float distance =
                    (transform.position - loot.transform.position).sqrMagnitude;

                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearestLoot = loot;
                }
            }

            // Clear references so the reusable buffer does not retain objects.
            for (int i = 0; i < hitCount; i++)
                nearbyColliderBuffer[i] = null;

            if (nearestLoot != null)
                CollectLoot(nearestLoot);
        }

        private void CollectLoot(LootItem loot)
        {
            if (loot == null || loot.IsCollected ||
                playerHealth == null || playerHealth.IsEliminated)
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
                    // Weapon pickup data is not yet represented by LootItem.
                    Debug.Log("Weapon pickup data is not configured yet.", this);
                    return;

                default:
                    Debug.LogWarning("Unknown loot type: " + loot.Type, loot);
                    return;
            }

            // Keep the item in the world if the pickup had no effect.
            if (!collected)
                return;

            if (!loot.TryCollect())
                return;

            Debug.Log("Collected: " + loot.ItemName);
        }

        private WeaponController GetActiveWeapon()
        {
            if (weaponInventory != null &&
                weaponInventory.CurrentWeapon != null)
                return weaponInventory.CurrentWeapon;

            return GetComponentInChildren<WeaponController>();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, pickupRadius);
        }

        // This component is local prototype logic. The authoritative server
        // must verify distance, player state, item availability and rewards.
    }
}