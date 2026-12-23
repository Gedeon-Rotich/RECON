using UnityEngine;

namespace RECON
{
    public static class MobileInput
    {
        public static Vector2 Move { get; set; }
        public static Vector2 Look { get; set; }

        public static bool FireHeld { get; set; }
        public static bool AimHeld { get; set; }
        public static bool JumpPressed { get; set; }

        public static void SetMove(Vector2 value)
        {
            Move = Vector2.ClampMagnitude(value, 1f);
        }

        public static void SetLook(Vector2 value)
        {
            Look += value;
        }

        public static void PressJump()
        {
            JumpPressed = true;
        }

        public static void ResetFrame()
        {
            Look = Vector2.zero;
            JumpPressed = false;
        }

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
