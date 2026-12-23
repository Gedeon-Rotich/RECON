using UnityEngine;

namespace RECON
{
    [DefaultExecutionOrder(10000)]
    public class MobileInputUpdater : MonoBehaviour
    {
        private void LateUpdate()
        {
            // Clear one-frame requests only after gameplay scripts have had
            // an opportunity to consume them during this frame.
            MobileInput.ResetFrame();
        }

        private void OnDisable()
        {
            MobileInput.ResetAll();
        }

        private void OnApplicationPause(bool isPaused)
        {
            if (isPaused)
                MobileInput.ResetAll();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
                MobileInput.ResetAll();
        }
    }
}