using UnityEngine;

namespace RECON
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Movement")]
        [Min(0f)] public float walkSpeed = 4f;
        [Min(0f)] public float runSpeed = 7f;
        [Min(0f)] public float crouchSpeed = 2.2f;
        [Min(0f)] public float jumpHeight = 1.5f;
        public float gravity = -20f;

        [Header("Crouch")]
        [Min(0.5f)] [SerializeField] private float crouchHeight = 1.1f;

        [Header("References")]
        public Transform cameraTransform;
        public CharacterAnimationController animationController;

        private CharacterController controller;
        private Vector3 verticalVelocity;
        private float currentSpeed;
        private float standingHeight;
        private Vector3 standingCenter;
        private bool isCrouching;
        private readonly Collider[] crouchCheckResults = new Collider[16];

        public bool IsCrouching => isCrouching;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            standingHeight = controller.height;
            standingCenter = controller.center;

            if (animationController == null)
                animationController = GetComponent<CharacterAnimationController>();

            crouchHeight = Mathf.Clamp(crouchHeight, 0.5f, standingHeight);
        }

        private void OnValidate()
        {
            walkSpeed = Mathf.Max(0f, walkSpeed);
            runSpeed = Mathf.Max(0f, runSpeed);
            crouchSpeed = Mathf.Max(0f, crouchSpeed);
            jumpHeight = Mathf.Max(0f, jumpHeight);
            crouchHeight = Mathf.Max(0.5f, crouchHeight);

            // CharacterController movement expects downward gravity.
            gravity = Mathf.Min(0f, gravity);
        }

        private void Update()
        {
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

            bool crouchRequested =
                MobileInput.CrouchHeld || Input.GetKey(KeyCode.LeftControl);
            SetCrouching(crouchRequested);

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
                !isCrouching &&
                (MobileInput.SprintHeld || Input.GetKey(KeyCode.LeftShift));

            currentSpeed = isCrouching
                ? crouchSpeed
                : running ? runSpeed : walkSpeed;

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

        private void SetCrouching(bool crouch)
        {
            if (crouch == isCrouching)
                return;

            if (!crouch && !HasRoomToStand())
                return;

            isCrouching = crouch;

            float targetHeight = isCrouching
                ? Mathf.Min(crouchHeight, standingHeight)
                : standingHeight;

            // Keep the CharacterController's feet at the same local height.
            float bottom = standingCenter.y - standingHeight * 0.5f;
            controller.height = targetHeight;
            Vector3 center = standingCenter;
            center.y = bottom + targetHeight * 0.5f;
            controller.center = center;
        }

        private bool HasRoomToStand()
        {
            Vector3 scale = transform.lossyScale;
            float radius = controller.radius * Mathf.Max(
                Mathf.Abs(scale.x), Mathf.Abs(scale.z));

            Vector3 bottom = transform.TransformPoint(
                standingCenter + Vector3.down * (standingHeight * 0.5f - controller.radius));
            Vector3 top = transform.TransformPoint(
                standingCenter + Vector3.up * (standingHeight * 0.5f - controller.radius));

            int count = Physics.OverlapCapsuleNonAlloc(
                bottom,
                top,
                radius,
                crouchCheckResults,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider hit = crouchCheckResults[i];
                if (hit == null)
                    continue;

                // Ignore this player and all colliders parented beneath it.
                if (hit.transform == transform || hit.transform.IsChildOf(transform))
                    continue;

                return false;
            }

            return true;
        }

        private void UpdateAnimation()
        {
            if (animationController == null)
                return;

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
            isCrouching = false;

            if (controller != null)
            {
                controller.height = standingHeight;
                controller.center = standingCenter;
            }
        }

        // Prototype note: this MonoBehaviour consumes local input and moves a
        // local CharacterController. It is not authoritative multiplayer
        // movement. Netcode for Entities will replace this with predicted
        // input and server-authoritative simulation during the migration.
    }
}
