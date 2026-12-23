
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
        [SerializeField]
        private CustomizationSlot[] customizationSlots;

        public void SelectItem(int slotIndex, int itemIndex)
        {
            if (slotIndex < 0 ||
                slotIndex >= customizationSlots.Length)
                return;

            CustomizationSlot slot =
                customizationSlots[slotIndex];

            if (itemIndex < 0 ||
                itemIndex >= slot.availableItems.Length)
                return;

            for (int i = 0;
                 i < slot.availableItems.Length;
                 i++)
            {
                if (slot.availableItems[i] != null)
                {
                    slot.availableItems[i].SetActive(
                        i == itemIndex
                    );
                }
            }

            slot.selectedIndex = itemIndex;
        }

        public void NextItem(int slotIndex)
        {
            if (slotIndex < 0 ||
                slotIndex >= customizationSlots.Length)
                return;

            CustomizationSlot slot =
                customizationSlots[slotIndex];

            int next =
                (slot.selectedIndex + 1) %
                slot.availableItems.Length;

            SelectItem(slotIndex, next);
        }

        public void PreviousItem(int slotIndex)
        {
            if (slotIndex < 0 ||
                slotIndex >= customizationSlots.Length)
                return;

            CustomizationSlot slot =
                customizationSlots[slotIndex];

            int previous =
                (slot.selectedIndex - 1 +
                slot.availableItems.Length) %
                slot.availableItems.Length;

            SelectItem(slotIndex, previous);
        }
    }
}
