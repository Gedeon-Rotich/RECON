
using UnityEngine;

namespace RECON
{
    public enum LootType
    {
        Weapon,
        Ammunition,
        Health,
        Armor
    }

    public class LootItem : MonoBehaviour
    {
        [Header("Loot Information")]
        [SerializeField] private LootType lootType;
        [SerializeField] private string itemName;

        [Header("Item Value")]
        [SerializeField] private int amount = 1;

        [Header("Pickup Settings")]
        [SerializeField] private float pickupDistance = 3f;

        private bool collected;

        public LootType Type => lootType;
        public string ItemName => itemName;
        public int Amount => amount;
        public bool IsCollected => collected;

        public bool CanBeCollected(Transform player)
        {
            if (collected || player == null)
                return false;

            float distance = Vector3.Distance(
                transform.position,
                player.position
            );

            return distance <= pickupDistance;
        }

        public bool Collect()
        {
            if (collected)
                return false;

            collected = true;

            Debug.Log("Loot collected: " + itemName);

            gameObject.SetActive(false);

            return true;
        }

        public void ResetLoot()
        {
            collected = false;
            gameObject.SetActive(true);
        }
    }
}
