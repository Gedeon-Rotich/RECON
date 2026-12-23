
using UnityEngine;

namespace RECON
{
    public class LootItem : MonoBehaviour
    {
        [Header("Item Information")]
        [SerializeField] private LootType lootType;
        [SerializeField] private LootRarity rarity = LootRarity.Common;
        [SerializeField] private string itemName;
        [SerializeField] private int amount = 1;

        [Header("Pickup Settings")]
        [SerializeField] private float pickupDistance = 3f;

        public LootType Type => lootType;
        public LootRarity Rarity => rarity;
        public string ItemName => itemName;
        public int Amount => amount;
        public bool IsCollected { get; private set; }

        public bool CanBeCollected(Transform player)
        {
            if (player == null || IsCollected)
                return false;

            return Vector3.Distance(
                player.position,
                transform.position
            ) <= pickupDistance;
        }

        public void Collect()
        {
            if (IsCollected)
                return;

            IsCollected = true;
            gameObject.SetActive(false);
        }

        public void ResetLoot()
        {
            IsCollected = false;
            gameObject.SetActive(true);
        }
    }
}
