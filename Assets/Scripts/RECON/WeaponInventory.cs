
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
                if (currentWeaponIndex < 0 ||
                    currentWeaponIndex >= weapons.Length)
                    return null;

                return weapons[currentWeaponIndex];
            }
        }

        private void Awake()
        {
            for (int i = 0; i < weapons.Length; i++)
            {
                if (weapons[i] != null)
                    weapons[i].gameObject.SetActive(false);
            }

            EquipWeapon(startingWeapon);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1))
                EquipWeapon(0);

            if (Input.GetKeyDown(KeyCode.Alpha2))
                EquipWeapon(1);

            if (Input.GetKeyDown(KeyCode.Alpha3))
                EquipWeapon(2);

            if (Input.GetKeyDown(KeyCode.Q))
                NextWeapon();
        }

        public void EquipWeapon(int index)
        {
            if (index < 0 || index >= weapons.Length)
                return;

            if (weapons[index] == null)
                return;

            if (currentWeaponIndex == index)
                return;

            if (currentWeaponIndex >= 0 &&
                currentWeaponIndex < weapons.Length &&
                weapons[currentWeaponIndex] != null)
            {
                weapons[currentWeaponIndex]
                    .gameObject.SetActive(false);
            }

            currentWeaponIndex = index;

            weapons[currentWeaponIndex]
                .gameObject.SetActive(true);
        }

        public void NextWeapon()
        {
            if (weapons.Length == 0)
                return;

            for (int i = 1; i <= weapons.Length; i++)
            {
                int nextIndex =
                    (currentWeaponIndex + i) % weapons.Length;

                if (weapons[nextIndex] != null)
                {
                    EquipWeapon(nextIndex);
                    return;
                }
            }
        }

        public void PreviousWeapon()
        {
            if (weapons.Length == 0)
                return;

            for (int i = 1; i <= weapons.Length; i++)
            {
                int previousIndex =
                    (currentWeaponIndex - i + weapons.Length)
                    % weapons.Length;

                if (weapons[previousIndex] != null)
                {
                    EquipWeapon(previousIndex);
                    return;
                }
            }
        }
    }
}
