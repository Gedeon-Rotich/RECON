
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

            float horizontal = Input.GetAxisRaw("Horizontal");
            float vertical = Input.GetAxisRaw("Vertical");

            if (input.sqrMagnitude < 0.01f)
                input = new Vector2(horizontal, vertical);

            input = Vector2.ClampMagnitude(input, 1f);

            Vector3 forward = cameraTransform != null
                ? cameraTransform.forward
                : transform.forward;

            Vector3 right = cameraTransform != null
                ? cameraTransform.right
                : transform.right;

            forward.y = 0f;
            right.y = 0f;

            forward.Normalize();
            right.Normalize();

            Vector3 movement =
                forward * input.y + right * input.x;

            bool running = Input.GetKey(KeyCode.LeftShift);

            currentSpeed = running ? runSpeed : walkSpeed;

            controller.Move(
                movement * currentSpeed * Time.deltaTime
            );

            if (movement.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    Quaternion.LookRotation(movement),
                    12f * Time.deltaTime
                );
            }

            if (controller.isGrounded && verticalVelocity.y < 0f)
                verticalVelocity.y = -2f;

            if (controller.isGrounded &&
                (MobileInput.JumpPressed ||
                 Input.GetKeyDown(KeyCode.Space)))
            {
                verticalVelocity.y =
                    Mathf.Sqrt(jumpHeight * -2f * gravity);
            }

            verticalVelocity.y += gravity * Time.deltaTime;

            controller.Move(
                verticalVelocity * Time.deltaTime
            );
        }

        private void UpdateAnimation()
        {
            if (animationController == null)
                return;

            float speed = controller.velocity.magnitude;

            animationController.UpdateMovement(
                speed,
                controller.isGrounded
            );
        }
    }
}
