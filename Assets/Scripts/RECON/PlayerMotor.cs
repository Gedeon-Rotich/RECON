
using UnityEngine;

namespace RECON
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Movement Settings")]
        [SerializeField] private float walkSpeed = 4.2f;
        [SerializeField] private float sprintSpeed = 6.2f;
        [SerializeField] private float rotationSpeed = 14f;

        [Header("Jump Settings")]
        [SerializeField] private float jumpHeight = 1.15f;
        [SerializeField] private float gravity = -22f;

        [Header("References")]
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Animator animator;

        private CharacterController controller;
        private Vector3 verticalVelocity;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
        }

        private void Update()
        {
            HandleMovement();
            HandleJump();
            UpdateAnimation();
        }

        private void HandleMovement()
        {
            Vector2 input = new Vector2(
                Input.GetAxisRaw("Horizontal"),
                Input.GetAxisRaw("Vertical")
            );

            if (MobileInput.Move.sqrMagnitude > 0.001f)
                input = MobileInput.Move;

            input = Vector2.ClampMagnitude(input, 1f);

            if (cameraTransform == null && Camera.main != null)
                cameraTransform = Camera.main.transform;

            Vector3 forward = cameraTransform
                ? Vector3.ProjectOnPlane(
                    cameraTransform.forward, Vector3.up).normalized
                : transform.forward;

            Vector3 right = cameraTransform
                ? Vector3.ProjectOnPlane(
                    cameraTransform.right, Vector3.up).normalized
                : transform.right;

            Vector3 direction =
                (forward * input.y + right * input.x).normalized;

            bool sprint = Input.GetKey(KeyCode.LeftShift);

            float speed = sprint ? sprintSpeed : walkSpeed;

            controller.Move(direction * speed * Time.deltaTime);

            if (direction.sqrMagnitude > 0.01f &&
                !MobileInput.AimHeld)
            {
                Quaternion targetRotation =
                    Quaternion.LookRotation(direction);

                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    targetRotation,
                    rotationSpeed * Time.deltaTime
                );
            }

            if (MobileInput.AimHeld && cameraTransform != null)
            {
                Vector3 aimDirection = Vector3.ProjectOnPlane(
                    cameraTransform.forward, Vector3.up
                ).normalized;

                if (aimDirection.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.Slerp(
                        transform.rotation,
                        Quaternion.LookRotation(aimDirection),
                        rotationSpeed * Time.deltaTime
                    );
                }
            }
        }

        private void HandleJump()
        {
            if (controller.isGrounded && verticalVelocity.y < 0)
                verticalVelocity.y = -2f;

            if ((Input.GetButtonDown("Jump") ||
                MobileInput.JumpPressed) &&
                controller.isGrounded)
            {
                verticalVelocity.y = Mathf.Sqrt(
                    jumpHeight * -2f * gravity
                );
            }

            verticalVelocity.y += gravity * Time.deltaTime;

            controller.Move(
                verticalVelocity * Time.deltaTime
            );
        }

        private void UpdateAnimation()
        {
            if (animator == null) return;

            float horizontal = Input.GetAxisRaw("Horizontal");
            float vertical = Input.GetAxisRaw("Vertical");

            Vector2 movement = new Vector2(horizontal, vertical);

            if (MobileInput.Move.sqrMagnitude > 0.001f)
                movement = MobileInput.Move;

            animator.SetFloat(
                "MoveSpeed",
                movement.magnitude *
                (Input.GetKey(KeyCode.LeftShift) ? 1.5f : 1f)
            );

            animator.SetBool(
                "Grounded",
                controller.isGrounded
            );
        }
    }
}
