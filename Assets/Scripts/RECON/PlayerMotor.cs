using UnityEngine;

namespace RECON
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Movement")]
        public float walkSpeed = 4f;
        public float runSpeed = 7f;
        public float jumpHeight = 1.5f;
        public float gravity = -20f;

        [Header("References")]
        public Transform cameraTransform;
        public CharacterAnimationController animationController;

        private CharacterController controller;
        private Vector3 verticalVelocity;
        private float currentSpeed;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();

            if (animationController == null)
                animationController =
                    GetComponent<CharacterAnimationController>();
        }

        private void Update()
        {
            MovePlayer();
            UpdateAnimation();
        }

        private void MovePlayer()
        {
            Vector2 input = MobileInput.Move;

            // Keep keyboard controls available for editor/desktop testing.
            float horizontal = Input.GetAxisRaw("Horizontal");
            float vertical = Input.GetAxisRaw("Vertical");

            if (input.sqrMagnitude < 0.01f)
                input = new Vector2(horizontal, vertical);

            input = Vector2.ClampMagnitude(input, 1f);

            // Move relative to the camera's horizontal facing direction.
            Transform movementReference =
                cameraTransform != null ? cameraTransform : transform;

            Vector3 forward = movementReference.forward;
            Vector3 right = movementReference.right;

            forward.y = 0f;
            right.y = 0f;

            if (forward.sqrMagnitude > 0.001f)
                forward.Normalize();
            else
                forward = transform.forward;

            if (right.sqrMagnitude > 0.001f)
                right.Normalize();
            else
                right = transform.right;

            Vector3 movement = forward * input.y + right * input.x;
            movement = Vector3.ClampMagnitude(movement, 1f);

            bool running =
                MobileInput.SprintHeld || Input.GetKey(KeyCode.LeftShift);

            currentSpeed = running
                ? Mathf.Max(0f, runSpeed)
                : Mathf.Max(0f, walkSpeed);

            controller.Move(
                movement * currentSpeed * Time.deltaTime
            );

            if (movement.sqrMagnitude > 0.01f)
            {
                Quaternion targetRotation =
                    Quaternion.LookRotation(movement, Vector3.up);

                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    targetRotation,
                    12f * Time.deltaTime
                );
            }

            if (controller.isGrounded && verticalVelocity.y < 0f)
                verticalVelocity.y = -2f;

            bool jumpRequested =
                MobileInput.JumpPressed ||
                Input.GetKeyDown(KeyCode.Space);

            if (controller.isGrounded && jumpRequested && gravity < 0f)
            {
                verticalVelocity.y =
                    Mathf.Sqrt(jumpHeight * -2f * gravity);

                if (animationController != null)
                    animationController.TriggerJump();
            }

            verticalVelocity.y += gravity * Time.deltaTime;

            controller.Move(verticalVelocity * Time.deltaTime);
        }

        private void UpdateAnimation()
        {
            if (animationController == null)
                return;

            // Exclude vertical velocity so jumping/falling does not look like
            // the character is running faster on the ground.
            Vector3 horizontalVelocity = controller.velocity;
            horizontalVelocity.y = 0f;

            animationController.UpdateMovement(
                horizontalVelocity.magnitude,
                controller.isGrounded
            );
        }
    }
}