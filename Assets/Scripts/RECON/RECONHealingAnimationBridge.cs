using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Drives an optional character Animator from the locally owned player's
    /// server-replicated healing state. This component is presentation-only.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONHealingAnimationBridge : MonoBehaviour
    {
        [SerializeField] private Animator characterAnimator;
        [SerializeField] private string healingBoolParameter = "IsHealing";
        [SerializeField] private string startTriggerParameter = "HealStart";
        [SerializeField] private string stopTriggerParameter = "HealStop";

        private int healingBoolHash;
        private int startTriggerHash;
        private int stopTriggerHash;
        private bool hasHealingBool;
        private bool hasStartTrigger;
        private bool hasStopTrigger;
        private bool hasSnapshot;
        private bool lastHealing;
        private int lastHealSequence;
        private RECONAudioPresentation audioPresentation;

        private void Awake()
        {
            if (characterAnimator == null) characterAnimator = GetComponentInChildren<Animator>();
            audioPresentation = GetComponent<RECONAudioPresentation>();
            if (audioPresentation == null) audioPresentation = GetComponentInChildren<RECONAudioPresentation>();
            healingBoolHash = Animator.StringToHash(healingBoolParameter);
            startTriggerHash = Animator.StringToHash(startTriggerParameter);
            stopTriggerHash = Animator.StringToHash(stopTriggerParameter);
            CacheParameters();
        }

        private void OnEnable() { RECONClientHudEvents.SnapshotUpdated += OnSnapshot; }

        private void OnDisable()
        {
            RECONClientHudEvents.SnapshotUpdated -= OnSnapshot;
            if (characterAnimator != null && hasHealingBool) characterAnimator.SetBool(healingBoolHash, false);
        }

        private void CacheParameters()
        {
            hasHealingBool = hasStartTrigger = hasStopTrigger = false;
            if (characterAnimator == null || characterAnimator.runtimeAnimatorController == null) return;
            foreach (var parameter in characterAnimator.parameters)
            {
                if (parameter.nameHash == healingBoolHash && parameter.type == AnimatorControllerParameterType.Bool) hasHealingBool = true;
                if (parameter.nameHash == startTriggerHash && parameter.type == AnimatorControllerParameterType.Trigger) hasStartTrigger = true;
                if (parameter.nameHash == stopTriggerHash && parameter.type == AnimatorControllerParameterType.Trigger) hasStopTrigger = true;
            }
            if (!hasHealingBool) Debug.LogWarning("RECON healing animation Animator Bool parameter is missing.", this);
        }

        private void OnSnapshot(RECONClientHudSnapshot snapshot)
        {
            if (characterAnimator == null) return;
            if (!hasSnapshot)
            {
                hasSnapshot = true;
                lastHealing = snapshot.IsHealing;
                lastHealSequence = snapshot.HealSequence;
                if (hasHealingBool) characterAnimator.SetBool(healingBoolHash, lastHealing);
                return;
            }
            if (snapshot.IsHealing == lastHealing)
            {
                lastHealSequence = snapshot.HealSequence;
                return;
            }
            lastHealing = snapshot.IsHealing;
            if (hasHealingBool) characterAnimator.SetBool(healingBoolHash, lastHealing);
            if (lastHealing)
            {
                if (hasStartTrigger) characterAnimator.SetTrigger(startTriggerHash);
                if (audioPresentation != null) audioPresentation.PlayHealStart();
            }
            else
            {
                if (hasStopTrigger) characterAnimator.SetTrigger(stopTriggerHash);
                bool completed = snapshot.HealSequence != lastHealSequence;
                if (audioPresentation != null)
                {
                    if (completed) audioPresentation.PlayHealComplete();
                    else audioPresentation.PlayHealCancel();
                }
            }
            lastHealSequence = snapshot.HealSequence;
        }
    }
}