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
        public float animationSmoothTime = 0.1f;

        private Animator animator;

        private int moveSpeedHash;
        private int groundedHash;
        private int jumpHash;

        private void Awake()
        {
            animator = GetComponent<Animator>();

            moveSpeedHash = Animator.StringToHash(moveSpeedParameter);
            groundedHash = Animator.StringToHash(groundedParameter);
            jumpHash = Animator.StringToHash(jumpParameter);
        }

        public void UpdateMovement(float speed, bool grounded)
        {
            animator.SetFloat(
                moveSpeedHash,
                speed,
                animationSmoothTime,
                Time.deltaTime
            );

            animator.SetBool(groundedHash, grounded);
        }

        public void TriggerJump()
        {
            animator.SetTrigger(jumpHash);
        }
    }
}
