using UnityEngine;

namespace RECON
{
    public class WeaponInventory : MonoBehaviour
    {
        [Header("Weapon Slots")]
        [SerializeField]
        private WeaponController[] weapons = new WeaponController[3];

        [Header("Inventory Settings")]
        [SerializeField] private int startingWeapon = 0;

        private int currentWeaponIndex = -1;

        public int CurrentWeaponIndex => currentWeaponIndex;

        public WeaponController CurrentWeapon
        {
            get
            {
                if (weapons == null ||
                    currentWeaponIndex < 0 ||
                    currentWeaponIndex >= weapons.Length)
                    return null;

                return weapons[currentWeaponIndex];
            }
        }

        private void Awake()
        {
            if (weapons == null)
                weapons = new WeaponController[3];

            for (int i = 0; i < weapons.Length; i++)
            {
                if (weapons[i] != null)
                    weapons[i].gameObject.SetActive(false);
            }

            EquipWeapon(startingWeapon);
        }

        private void Update()
        {
            // Direct slot selection: mobile UI and desktop number keys.
            int requestedSlot = MobileInput.WeaponSlotPressed;

            if (requestedSlot >= 0)
            {
                EquipWeapon(requestedSlot);
            }
            else
            {
                if (Input.GetKeyDown(KeyCode.Alpha1))
                    EquipWeapon(0);
                else if (Input.GetKeyDown(KeyCode.Alpha2))
                    EquipWeapon(1);
                else if (Input.GetKeyDown(KeyCode.Alpha3))
                    EquipWeapon(2);

                // Mobile cycle buttons and desktop Q share the same methods.
                int switchDelta = MobileInput.WeaponSwitchDelta;

                if (switchDelta > 0)
                    NextWeapon();
                else if (switchDelta < 0)
                    PreviousWeapon();
                else if (Input.GetKeyDown(KeyCode.Q))
                    NextWeapon();
            }
        }

        public void EquipWeapon(int index)
        {
            if (weapons == null ||
                index < 0 ||
                index >= weapons.Length ||
                weapons[index] == null)
                return;

            if (currentWeaponIndex == index)
                return;

            if (currentWeaponIndex >= 0 &&
                currentWeaponIndex < weapons.Length &&
                weapons[currentWeaponIndex] != null)
            {
                weapons[currentWeaponIndex].gameObject.SetActive(false);
            }

            currentWeaponIndex = index;
            weapons[currentWeaponIndex].gameObject.SetActive(true);
        }

        public void NextWeapon()
        {
            CycleWeapon(1);
        }

        public void PreviousWeapon()
        {
            CycleWeapon(-1);
        }

        private void CycleWeapon(int direction)
        {
            if (weapons == null || weapons.Length == 0)
                return;

            // Start after the current slot and skip empty slots.
            for (int step = 1; step <= weapons.Length; step++)
            {
                int candidate = currentWeaponIndex + direction * step;
                candidate = (candidate % weapons.Length + weapons.Length)
                    % weapons.Length;

                if (weapons[candidate] != null)
                {
                    EquipWeapon(candidate);
                    return;
                }
            }
        }
    }
}