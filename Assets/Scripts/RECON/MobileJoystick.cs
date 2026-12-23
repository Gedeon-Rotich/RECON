using UnityEngine;
using UnityEngine.EventSystems;

namespace RECON
{
    /// <summary>
    /// Virtual movement joystick. Place this component on the joystick's
    /// background Image and assign the movable handle RectTransform.
    /// </summary>
    public class MobileJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [SerializeField] private RectTransform joystickArea;
        [SerializeField] private RectTransform handle;
        [SerializeField, Range(0.1f, 1f)] private float deadZone = 0.08f;

        private int activePointerId = int.MinValue;
        private float movementRadius;

        private void Awake()
        {
            if (joystickArea == null)
                joystickArea = transform as RectTransform;

            RecalculateRadius();
            ResetJoystick();
        }

        private void OnRectTransformDimensionsChange()
        {
            RecalculateRadius();
        }

        private void RecalculateRadius()
        {
            if (joystickArea == null)
                return;

            float handleRadius = handle != null
                ? Mathf.Max(handle.rect.width, handle.rect.height) * 0.5f
                : 0f;

            movementRadius = Mathf.Max(
                1f,
                Mathf.Min(joystickArea.rect.width, joystickArea.rect.height) * 0.5f
                - handleRadius
            );
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (activePointerId != int.MinValue)
                return;

            activePointerId = eventData.pointerId;
            UpdateJoystick(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != activePointerId)
                return;

            UpdateJoystick(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != activePointerId)
                return;

            activePointerId = int.MinValue;
            ResetJoystick();
        }

        private void UpdateJoystick(PointerEventData eventData)
        {
            if (joystickArea == null)
                return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                joystickArea,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 localPoint))
                return;

            Vector2 normalized = Vector2.ClampMagnitude(
                localPoint / movementRadius, 1f);

            if (normalized.magnitude < deadZone)
                normalized = Vector2.zero;

            MobileInput.SetMove(normalized);

            if (handle != null)
                handle.anchoredPosition = normalized * movementRadius;
        }

        private void ResetJoystick()
        {
            MobileInput.SetMove(Vector2.zero);

            if (handle != null)
                handle.anchoredPosition = Vector2.zero;
        }

        private void OnDisable()
        {
            activePointerId = int.MinValue;
            ResetJoystick();
        }
    }
}