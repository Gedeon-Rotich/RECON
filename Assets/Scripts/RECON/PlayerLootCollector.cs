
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

        private void Awake()
        {
            playerHealth = GetComponent<PlayerHealth>();

            if (playerHealth == null)
                Debug.LogError("PlayerLootCollector requires PlayerHealth!");
        }

        private void Update()
        {
            if (Input.GetKeyDown(pickupKey))
                TryPickupNearest();
        }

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
                LootItem loot = nearbyObject.GetComponentInParent<LootItem>();

                if (loot == null || loot.IsCollected)
                    continue;

                if (!loot.CanBeCollected(transform))
                    continue;

                float distance = Vector3.Distance(
                    transform.position,
                    loot.transform.position
                );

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
            switch (loot.Type)
            {
                case LootType.Health:
                    playerHealth.AddHealth(loot.Amount);
                    break;

                case LootType.Armor:
                    playerHealth.AddArmor(loot.Amount);
                    break;

                case LootType.Ammunition:
                    WeaponController activeWeapon =
                        GetComponentInChildren<WeaponController>();

                    if (activeWeapon == null)
                    {
                        Debug.Log("No active weapon found for ammunition pickup.");
                        return;
                    }

                    activeWeapon.AddAmmo(loot.Amount);
                    break;

                case LootType.Weapon:
                    Debug.Log("Weapon pickups will be connected later.");
                    return;
            }

            Debug.Log("Collected: " + loot.ItemName);
            loot.Collect();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, pickupRadius);
        }
    }
}
