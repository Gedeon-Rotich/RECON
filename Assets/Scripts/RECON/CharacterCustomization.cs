using UnityEngine;

namespace RECON
{
    public class CharacterCustomization : MonoBehaviour
    {
        [System.Serializable]
        public class CustomizationSlot
        {
            public string slotName;
            public GameObject[] availableItems;
            public int selectedIndex;
        }

        [Header("Character Customization")]
        [SerializeField] private CustomizationSlot[] customizationSlots;

        private void Awake()
        {
            if (customizationSlots == null)
                return;

            for (int i = 0; i < customizationSlots.Length; i++)
            {
                CustomizationSlot slot = customizationSlots[i];

                if (slot == null || slot.availableItems == null ||
                    slot.availableItems.Length == 0)
                    continue;

                int selected = Mathf.Clamp(
                    slot.selectedIndex, 0, slot.availableItems.Length - 1);

                SelectItem(i, selected);
            }
        }

        public void SelectItem(int slotIndex, int itemIndex)
        {
            if (!TryGetSlot(slotIndex, out CustomizationSlot slot))
                return;

            if (itemIndex < 0 || itemIndex >= slot.availableItems.Length)
                return;

            for (int i = 0; i < slot.availableItems.Length; i++)
            {
                GameObject item = slot.availableItems[i];

                if (item != null)
                    item.SetActive(i == itemIndex);
            }

            slot.selectedIndex = itemIndex;
        }

        public void NextItem(int slotIndex)
        {
            if (!TryGetSlot(slotIndex, out CustomizationSlot slot))
                return;

            int next = (Mathf.Clamp(slot.selectedIndex, 0,
                slot.availableItems.Length - 1) + 1) %
                slot.availableItems.Length;

            SelectItem(slotIndex, next);
        }

        public void PreviousItem(int slotIndex)
        {
            if (!TryGetSlot(slotIndex, out CustomizationSlot slot))
                return;

            int current = Mathf.Clamp(
                slot.selectedIndex, 0, slot.availableItems.Length - 1);

            int previous = (current - 1 + slot.availableItems.Length) %
                slot.availableItems.Length;

            SelectItem(slotIndex, previous);
        }

        private bool TryGetSlot(int slotIndex, out CustomizationSlot slot)
        {
            slot = null;

            if (customizationSlots == null ||
                slotIndex < 0 || slotIndex >= customizationSlots.Length)
                return false;

            slot = customizationSlots[slotIndex];

            return slot != null && slot.availableItems != null &&
                slot.availableItems.Length > 0;
        }
    }
}