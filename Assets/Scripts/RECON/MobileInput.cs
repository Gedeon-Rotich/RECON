using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Central input state shared by RECON's mobile UI and gameplay scripts.
    /// Held inputs remain active until released. Pressed inputs are one-frame
    /// requests cleared by MobileInputUpdater.
    ///
    /// This is local prototype input, not proof that a server-authoritative
    /// action has been accepted.
    /// </summary>
    public static class MobileInput
    {
        public static Vector2 Move { get; set; }
        public static Vector2 Look { get; set; }

        public static bool FireHeld { get; set; }
        public static bool AimHeld { get; set; }
        public static bool SprintHeld { get; private set; }
        public static bool LeanLeftHeld { get; private set; }
        public static bool LeanRightHeld { get; private set; }
        public static float LeanDirection => (LeanRightHeld ? 1f : 0f) - (LeanLeftHeld ? 1f : 0f);

        public static bool JumpPressed { get; set; }
        public static bool StanceTogglePressed { get; private set; }
        public static bool AircraftJumpPressed { get; private set; }
        public static bool SponsorRedeployPressed { get; private set; }
        public static int SponsorRedeployTargetNetworkId { get; private set; }
        public static bool ReloadPressed { get; private set; }
        public static bool PickupPressed { get; private set; }
        public static bool DropWeaponPressed { get; private set; }
        public static bool UseHealPressed { get; private set; }
        public static bool ThrowGrenadePressed { get; private set; }
        public static bool GrenadeHeld { get; private set; }
        public static bool SmokeGrenadeHeld { get; private set; }
        public static bool FlashbangHeld { get; private set; }
        public static bool ProximityMineHeld { get; private set; }
        public static bool DisarmMinePressed { get; private set; }
        public static bool DeployTripwirePressed { get; private set; }
        public static bool DeployBarricadePressed { get; private set; }
        public static bool DoorInteractPressed { get; private set; }
        public static bool OpenSupplyDropPressed { get; private set; }
        public static bool VehicleInteractPressed { get; private set; }

        /// <summary>Zero-based weapon slot request; -1 means none this frame.</summary>
        public static int WeaponSlotPressed { get; private set; } = -1;

        /// <summary>-1 previous, 1 next, 0 no weapon-cycle request.</summary>
        public static int WeaponSwitchDelta { get; private set; }

        public static void SetMove(Vector2 value)
        {
            if (!IsFinite(value.x) || !IsFinite(value.y))
            {
                Move = Vector2.zero;
                return;
            }

            Move = Vector2.ClampMagnitude(value, 1f);
        }

        public static void SetLook(Vector2 value)
        {
            if (!IsFinite(value.x) || !IsFinite(value.y))
                return;

            Look += value;

            if (!IsFinite(Look.x) || !IsFinite(Look.y))
                Look = Vector2.zero;
        }

        public static void SetFireHeld(bool held) => FireHeld = held;
        public static void SetAimHeld(bool held) => AimHeld = held;
        public static void SetSprintHeld(bool held) => SprintHeld = held;
        public static void SetLeanLeftHeld(bool held) => LeanLeftHeld = held;
        public static void SetLeanRightHeld(bool held) => LeanRightHeld = held;

        public static void PressJump() => JumpPressed = true;
        public static void PressStanceToggle() => StanceTogglePressed = true;
        public static void PressAircraftJump() => AircraftJumpPressed = true;
        public static void SelectSponsorRedeployTarget(int networkId) => SponsorRedeployTargetNetworkId = networkId > 0 ? networkId : 0;
        public static void PressSponsorRedeploy() => SponsorRedeployPressed = true;
        public static void PressReload() => ReloadPressed = true;
        public static void PressPickup() => PickupPressed = true;
        public static void PressDropWeapon() => DropWeaponPressed = true;
        public static void PressUseHeal() => UseHealPressed = true;
        public static void PressDisarmMine() => DisarmMinePressed = true;
        public static void PressDeployTripwire() => DeployTripwirePressed = true;
        public static void PressDeployBarricade() => DeployBarricadePressed = true;
        public static void PressDoorInteract() => DoorInteractPressed = true;
        public static void PressOpenSupplyDrop() => OpenSupplyDropPressed = true;
        public static void PressVehicleInteract() => VehicleInteractPressed = true;
        public static void PressThrowGrenade() => ThrowGrenadePressed = true;
        public static void SetGrenadeHeld(bool held) => GrenadeHeld = held;
        public static void SetSmokeGrenadeHeld(bool held) => SmokeGrenadeHeld = held;
        public static void SetFlashbangHeld(bool held) => FlashbangHeld = held;
        public static void SetProximityMineHeld(bool held) => ProximityMineHeld = held;

        public static void PressWeaponSlot(int slotIndex)
        {
            if (slotIndex >= 0 && slotIndex <= 2)
                WeaponSlotPressed = slotIndex;
        }

        public static void PressNextWeapon() => WeaponSwitchDelta = 1;
        public static void PressPreviousWeapon() => WeaponSwitchDelta = -1;

        public static void ResetFrame()
        {
            Look = Vector2.zero;
            JumpPressed = false;
            StanceTogglePressed = false;
            AircraftJumpPressed = false;
            SponsorRedeployPressed = false;
            ReloadPressed = false;
            PickupPressed = false;
            DropWeaponPressed = false;
            UseHealPressed = false;
            DisarmMinePressed = false;
            DeployTripwirePressed = false;
            DeployBarricadePressed = false;
            DoorInteractPressed = false;
            OpenSupplyDropPressed = false;
            VehicleInteractPressed = false;
            ThrowGrenadePressed = false;
            WeaponSlotPressed = -1;
            WeaponSwitchDelta = 0;
        }

        public static void ResetAll()
        {
            Move = Vector2.zero;
            Look = Vector2.zero;
            FireHeld = false;
            AimHeld = false;
            SprintHeld = false;
            StanceTogglePressed = false;
            LeanLeftHeld = false;
            LeanRightHeld = false;
            JumpPressed = false;
            AircraftJumpPressed = false;
            SponsorRedeployPressed = false;
            SponsorRedeployTargetNetworkId = 0;
            ReloadPressed = false;
            PickupPressed = false;
            DropWeaponPressed = false;
            UseHealPressed = false;
            DisarmMinePressed = false;
            DeployTripwirePressed = false;
            DeployBarricadePressed = false;
            GrenadeHeld = false;
            SmokeGrenadeHeld = false;
            FlashbangHeld = false;
            ProximityMineHeld = false;
            ThrowGrenadePressed = false;
            OpenSupplyDropPressed = false;
            WeaponSlotPressed = -1;
            WeaponSwitchDelta = 0;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
