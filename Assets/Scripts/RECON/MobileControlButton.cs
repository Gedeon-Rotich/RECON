using UnityEngine;
using UnityEngine.EventSystems;

namespace RECON
{
    public enum MobileControlAction
    {
        Fire,
        Aim,
        Sprint,
        Jump,
        Reload,
        Pickup,
        NextWeapon,
        PreviousWeapon,
        WeaponSlot
    }

    /// <summary>
    /// Reusable UI button handler. Use Hold actions for Fire/Aim/Sprint and
    /// Tap actions for Jump/Reload/Pickup/weapon selection.
    /// </summary>
    public class MobileControlButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] private MobileControlAction action;
        [SerializeField, Range(0, 2)] private int weaponSlotIndex;

        private int activePointerId = int.MinValue;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (activePointerId != int.MinValue)
                return;

            activePointerId = eventData.pointerId;
            ApplyPressedState();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != activePointerId)
                return;

            Release();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (eventData.pointerId != activePointerId)
                return;

            // A held action must stop if the finger slides off its button.
            Release();
        }

        private void ApplyPressedState()
        {
            switch (action)
            {
                case MobileControlAction.Fire:
                    MobileInput.SetFireHeld(true);
                    break;
                case MobileControlAction.Aim:
                    MobileInput.SetAimHeld(true);
                    break;
                case MobileControlAction.Sprint:
                    MobileInput.SetSprintHeld(true);
                    break;
                case MobileControlAction.Jump:
                    MobileInput.PressJump();
                    break;
                case MobileControlAction.Reload:
                    MobileInput.PressReload();
                    break;
                case MobileControlAction.Pickup:
                    MobileInput.PressPickup();
                    break;
                case MobileControlAction.NextWeapon:
                    MobileInput.PressNextWeapon();
                    break;
                case MobileControlAction.PreviousWeapon:
                    MobileInput.PressPreviousWeapon();
                    break;
                case MobileControlAction.WeaponSlot:
                    MobileInput.PressWeaponSlot(weaponSlotIndex);
                    break;
            }
        }

        private void Release()
        {
            switch (action)
            {
                case MobileControlAction.Fire:
                    MobileInput.SetFireHeld(false);
                    break;
                case MobileControlAction.Aim:
                    MobileInput.SetAimHeld(false);
                    break;
                case MobileControlAction.Sprint:
                    MobileInput.SetSprintHeld(false);
                    break;
            }

            activePointerId = int.MinValue;
        }

        private void OnDisable()
        {
            Release();
        }
    }
}