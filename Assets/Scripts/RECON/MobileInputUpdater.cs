
using UnityEngine;

namespace RECON
{
    [DefaultExecutionOrder(10000)]
    public class MobileInputUpdater : MonoBehaviour
    {
        private void LateUpdate()
        {
            MobileInput.ResetFrame();
        }

        private void OnDisable()
        {
            MobileInput.ResetAll();
        }
    }
}
