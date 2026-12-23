using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Central input state shared by RECON's mobile UI and gameplay scripts.
    ///
    /// Held inputs remain active until their matching Set...Held(false) method
    /// is called. Pressed inputs are one-frame requests and are cleared by
    /// MobileInputUpdater at the end of the frame.
    ///
    /// This class only collects local input. In the future, a client input
    /// system will copy this state into Netcode for Entities input commands.
    /// It must never be treated as proof that a server-authoritative action
    /// (such as dealing damage or collecting loot) has been accepted.
    /// </summary>
    public static class MobileInput
    {
        // Continuous input -------------------------------------------------

        public static Vector2 Move { get; private set; }
        public static Vector2 Look { get; private set; }

        public static bool FireHeld { get; set; }
        public static bool AimHeld { get; set; }
        public static bool SprintHeld { get; private set; }

        // One-frame input requests -----------------------------------------

        public static bool JumpPressed { get; private set; }
        public static bool ReloadPressed { get; private set; }
        public static bool PickupPressed { get; private set; }

        /// <summary>
        /// Requested weapon slot, using zero-based slot indexes.
        /// A value of -1 means no direct slot was requested this frame.
        /// </summary>
        public static int WeaponSlotPressed { get; private set; } = -1;

        /// <summary>
        /// Weapon cycling request: -1 for previous, 1 for next, 0 for none.
        /// </summary>
        public static int WeaponSwitchDelta { get; private set; }

        // Continuous input setters ----------------------------------------

        public static void SetMove(Vector2 value)
        {
            if (!IsFinite(value.x) || !IsFinite(value.y))
            {
                Move = Vector2.zero;
                return;
            }

            Move = Vector2.ClampMagnitude(value, 1f);
        }

        /// <summary>
        /// Adds a look delta from a touch-drag event.
        /// Look is accumulated until ResetFrame is called.
        /// </summary>
        public static void SetLook(Vector2 value)
        {
            if (!IsFinite(value.x) || !IsFinite(value.y))
                return;

            Look += value;

            if (!IsFinite(Look.x) || !IsFinite(Look.y))
                Look = Vector2.zero;
        }

        public static void SetFireHeld(bool held)
        {
            FireHeld = held;
        }

        public static void SetAimHeld(bool held)
        {
            AimHeld = held;
        }

        public static void SetSprintHeld(bool held)
        {
            SprintHeld = held;
        }

        // One-frame input methods -----------------------------------------

        public static void PressJump()
        {
            JumpPressed = true;
        }

        public static void PressReload()
        {
            ReloadPressed = true;
        }

        public static void PressPickup()
        {
            PickupPressed = true;
        }

        /// <summary>
        /// Requests a direct weapon slot. RECON currently uses three slots:
        /// 0, 1 and 2. Invalid indexes are ignored.
        /// </summary>
        public static void PressWeaponSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex > 2)
                return;

            WeaponSlotPressed = slotIndex;
        }

        public static void PressNextWeapon()
        {
            WeaponSwitchDelta = 1;
        }

        public static void PressPreviousWeapon()
        {
            WeaponSwitchDelta = -1;
        }

        // Input lifecycle --------------------------------------------------

        /// <summary>
        /// Clears inputs that represent a single-frame press or look delta.
        /// Call once after gameplay scripts have consumed the current frame.
        /// </summary>
        public static void ResetFrame()
        {
            Look = Vector2.zero;

            JumpPressed = false;
            ReloadPressed = false;
            PickupPressed = false;

            WeaponSlotPressed = -1;
            WeaponSwitchDelta = 0;
        }

        /// <summary>
        /// Clears all input, including held buttons. Use when disabling the
        /// input owner, losing focus, pausing, or disconnecting the local UI.
        /// </summary>
        public static void ResetAll()
        {
            Move = Vector2.zero;
            Look = Vector2.zero;

            FireHeld = false;
            AimHeld = false;
            SprintHeld = false;

            JumpPressed = false;
            ReloadPressed = false;
            PickupPressed = false;

            WeaponSlotPressed = -1;
            WeaponSwitchDelta = 0;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
