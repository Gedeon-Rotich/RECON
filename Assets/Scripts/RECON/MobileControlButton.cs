using UnityEngine;
using UnityEngine.EventSystems;

namespace RECON
{
    public enum MobileControlAction
    {
        Fire,
        Aim,
        Sprint,
        Crouch,
        CoverToggle,
        LeanLeft,
        LeanRight,
        Jump,
        Reload,
        Pickup,
        NextWeapon,
        PreviousWeapon,
        WeaponSlot,
        DropWeapon,
        Grenade,
        SmokeGrenade,
        Flashbang,
        ProximityMine,
        DisarmMine,
        DeployTripwire,
        DeployBarricade,
        DoorInteract,
        SupplyDropInteract
    }

    /// <summary>
    /// Reusable UI button handler. Fire/Aim/Sprint/Crouch are held while
    /// pressed; Jump/Reload/Pickup/weapon selection are tap requests.
    /// </summary>
    public class MobileControlButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] private MobileControlAction action;
        [SerializeField, Range(0, 2)] private int weaponSlotIndex;

        private int activePointerId = int.MinValue;

        public void Configure(MobileControlAction configuredAction) => action = configuredAction;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (activePointerId != int.MinValue)
                return;

            activePointerId = eventData.pointerId;
            ApplyPressedState();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == activePointerId)
                Release();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (eventData.pointerId == activePointerId)
                Release();
        }

        private void ApplyPressedState()
        {
            switch (action)
            {
                case MobileControlAction.Fire: MobileInput.SetFireHeld(true); break;
                case MobileControlAction.Aim: MobileInput.SetAimHeld(true); break;
                case MobileControlAction.Sprint: MobileInput.SetSprintHeld(true); break;
                case MobileControlAction.Crouch: MobileInput.SetCrouchHeld(true); break;
                case MobileControlAction.CoverToggle: MobileInput.PressCoverToggle(); break;
                case MobileControlAction.LeanLeft: MobileInput.SetLeanLeftHeld(true); break;
                case MobileControlAction.LeanRight: MobileInput.SetLeanRightHeld(true); break;
                case MobileControlAction.Jump: MobileInput.PressJump(); break;
                case MobileControlAction.Reload: MobileInput.PressReload(); break;
                case MobileControlAction.Pickup: MobileInput.PressPickup(); break;
                case MobileControlAction.DropWeapon: MobileInput.PressDropWeapon(); break;
                case MobileControlAction.NextWeapon: MobileInput.PressNextWeapon(); break;
                case MobileControlAction.PreviousWeapon: MobileInput.PressPreviousWeapon(); break;
                case MobileControlAction.WeaponSlot: MobileInput.PressWeaponSlot(weaponSlotIndex); break;
                case MobileControlAction.Grenade: MobileInput.SetGrenadeHeld(true); break;
                case MobileControlAction.SmokeGrenade: MobileInput.SetSmokeGrenadeHeld(true); break;
                case MobileControlAction.Flashbang: MobileInput.SetFlashbangHeld(true); break;
                case MobileControlAction.ProximityMine: MobileInput.SetProximityMineHeld(true); break;
                case MobileControlAction.DisarmMine: MobileInput.PressDisarmMine(); break;
                case MobileControlAction.DeployTripwire: MobileInput.PressDeployTripwire(); break;
                case MobileControlAction.DeployBarricade: MobileInput.PressDeployBarricade(); break;
                case MobileControlAction.DoorInteract: MobileInput.PressDoorInteract(); break;
                case MobileControlAction.SupplyDropInteract: MobileInput.PressOpenSupplyDrop(); break;
            }
        }

        private void Release()
        {
            switch (action)
            {
                case MobileControlAction.Fire: MobileInput.SetFireHeld(false); break;
                case MobileControlAction.Aim: MobileInput.SetAimHeld(false); break;
                case MobileControlAction.Sprint: MobileInput.SetSprintHeld(false); break;
                case MobileControlAction.Crouch: MobileInput.SetCrouchHeld(false); break;
                case MobileControlAction.LeanLeft: MobileInput.SetLeanLeftHeld(false); break;
                case MobileControlAction.LeanRight: MobileInput.SetLeanRightHeld(false); break;
                case MobileControlAction.Grenade: MobileInput.SetGrenadeHeld(false); break;
                case MobileControlAction.SmokeGrenade: MobileInput.SetSmokeGrenadeHeld(false); break;
                case MobileControlAction.Flashbang: MobileInput.SetFlashbangHeld(false); break;
                case MobileControlAction.ProximityMine: MobileInput.SetProximityMineHeld(false); break;
            }

            activePointerId = int.MinValue;
        }

        private void OnDisable()
        {
            Release();
        }
    }
}
