
using UnityEngine;

namespace RECON
{
    public static class MobileInput
    {
        // Movement joystick
        public static Vector2 Move;

        // Camera look joystick
        public static Vector2 Look;

        // Shooting button
        public static bool FireHeld;

        // Aim button
        public static bool AimHeld;

        // Jump button
        public static bool JumpPressed;

        // Reset temporary input values
        public static void ResetFrame()
        {
            Look = Vector2.zero;
            JumpPressed = false;
        }

        // Reset all controls when leaving a match
        public static void ResetAll()
        {
            Move = Vector2.zero;
            Look = Vector2.zero;
            FireHeld = false;
            AimHeld = false;
            JumpPressed = false;
        }
    }
}
