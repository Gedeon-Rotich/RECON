using UnityEngine;

namespace RECON
{
    public class LootItem : MonoBehaviour
    {
        [Header("Item Information")]
        [SerializeField] private LootType lootType;
        [SerializeField] private LootRarity rarity = LootRarity.Common;
        [SerializeField] private string itemName;
        [Min(1)] [SerializeField] private int amount = 1;

        [Header("Pickup Settings")]
        [Min(0f)] [SerializeField] private float pickupDistance = 3f;

        public LootType Type => lootType;
        public LootRarity Rarity => rarity;
        public string ItemName => itemName;
        public int Amount => amount;
        public bool IsCollected { get; private set; }

        private void OnValidate()
        {
            amount = Mathf.Max(1, amount);
            pickupDistance = Mathf.Max(0f, pickupDistance);
        }

        public bool CanBeCollected(Transform player)
        {
            if (player == null || IsCollected || !gameObject.activeInHierarchy)
                return false;

            float allowedDistance = pickupDistance;
            return (player.position - transform.position).sqrMagnitude <=
                allowedDistance * allowedDistance;
        }

        // Returns true only for the first successful collection attempt.
        // The server must validate this operation in multiplayer.
        public bool TryCollect()
        {
            if (IsCollected || !gameObject.activeInHierarchy)
                return false;

            IsCollected = true;
            gameObject.SetActive(false);
            return true;
        }

        // Retained for compatibility with existing prototype callers.
        public void Collect()
        {
            TryCollect();
        }

        public void ResetLoot()
        {
            IsCollected = false;
            gameObject.SetActive(true);
        }
    }
}