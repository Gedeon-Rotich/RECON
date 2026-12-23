using UnityEngine;
using UnityEngine.EventSystems;

namespace RECON
{
    /// <summary>
    /// Sends right-side touch drag deltas to MobileInput.Look.
    /// Put this on a transparent UI Image with Raycast Target enabled.
    /// </summary>
    public class MobileLookArea : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [SerializeField, Min(0f)] private float sensitivity = 0.12f;
        [SerializeField] private bool invertVertical;

        private int activePointerId = int.MinValue;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (activePointerId != int.MinValue)
                return;

            activePointerId = eventData.pointerId;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != activePointerId)
                return;

            Vector2 lookDelta = eventData.delta * sensitivity;

            if (invertVertical)
                lookDelta.y = -lookDelta.y;

            MobileInput.SetLook(lookDelta);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == activePointerId)
                activePointerId = int.MinValue;
        }

        private void OnDisable()
        {
            activePointerId = int.MinValue;
        }
    }
}