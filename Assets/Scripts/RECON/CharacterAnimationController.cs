using UnityEngine;

namespace RECON
{
    [RequireComponent(typeof(Animator))]
    public class CharacterAnimationController : MonoBehaviour
    {
        [Header("Animation Settings")]
        public string moveSpeedParameter = "MoveSpeed";
        public string groundedParameter = "Grounded";
        public string jumpParameter = "Jump";

        [Header("Animation Smoothing")]
        [Min(0f)] public float animationSmoothTime = 0.1f;

        private Animator animator;

        private int moveSpeedHash;
        private int groundedHash;
        private int jumpHash;

        private bool hasMoveSpeedParameter;
        private bool hasGroundedParameter;
        private bool hasJumpParameter;

        private void Awake()
        {
            CacheAnimator();
            CacheParameterHashes();
        }

        private void OnValidate()
        {
            animationSmoothTime = Mathf.Max(0f, animationSmoothTime);
        }

        private void CacheAnimator()
        {
            if (animator == null)
                animator = GetComponent<Animator>();
        }

        private void CacheParameterHashes()
        {
            hasMoveSpeedParameter = !string.IsNullOrWhiteSpace(moveSpeedParameter);
            hasGroundedParameter = !string.IsNullOrWhiteSpace(groundedParameter);
            hasJumpParameter = !string.IsNullOrWhiteSpace(jumpParameter);

            moveSpeedHash = hasMoveSpeedParameter
                ? Animator.StringToHash(moveSpeedParameter) : 0;
            groundedHash = hasGroundedParameter
                ? Animator.StringToHash(groundedParameter) : 0;
            jumpHash = hasJumpParameter
                ? Animator.StringToHash(jumpParameter) : 0;
        }

        public void UpdateMovement(float speed, bool grounded)
        {
            if (animator == null || !animator.isActiveAndEnabled)
                return;

            if (hasMoveSpeedParameter)
            {
                animator.SetFloat(
                    moveSpeedHash,
                    Mathf.Max(0f, speed),
                    animationSmoothTime,
                    Time.deltaTime
                );
            }

            if (hasGroundedParameter)
                animator.SetBool(groundedHash, grounded);
        }

        public void TriggerJump()
        {
            if (animator == null || !animator.isActiveAndEnabled ||
                !hasJumpParameter)
                return;

            animator.SetTrigger(jumpHash);
        }

        private void OnDisable()
        {
            if (animator == null)
                return;

            if (hasJumpParameter)
                animator.ResetTrigger(jumpHash);
        }
    }
}