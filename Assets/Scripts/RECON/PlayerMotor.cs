using UnityEngine;

namespace RECON
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Movement")]
        [Min(0f)] public float walkSpeed = 4f;
        [Min(0f)] public float runSpeed = 7f;
        [Min(0f)] public float jumpHeight = 1.5f;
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
                animationController = GetComponent<CharacterAnimationController>();
        }

        private void OnValidate()
        {
            walkSpeed = Mathf.Max(0f, walkSpeed);
            runSpeed = Mathf.Max(0f, runSpeed);
            jumpHeight = Mathf.Max(0f, jumpHeight);

            // CharacterController movement expects downward gravity.
            gravity = Mathf.Min(0f, gravity);
        }

        private void Update()
        {
            // A disabled controller can occur during spawn/despawn transitions.
            if (controller == null || !controller.enabled)
                return;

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

            Vector3 forward = Vector3.ProjectOnPlane(
                movementReference.forward, Vector3.up);
            Vector3 right = Vector3.ProjectOnPlane(
                movementReference.right, Vector3.up);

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

            currentSpeed = running ? runSpeed : walkSpeed;

            controller.Move(movement * currentSpeed * Time.deltaTime);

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

        private void OnDisable()
        {
            verticalVelocity = Vector3.zero;
            currentSpeed = 0f;
        }

        // Prototype note: this MonoBehaviour consumes local input and moves a
        // local CharacterController. It is not authoritative multiplayer
        // movement. Netcode for Entities will replace this with predicted
        // input and server-authoritative simulation during the migration.
    }
}