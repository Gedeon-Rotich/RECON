
using UnityEngine;

namespace RECON
{
    [RequireComponent(typeof(Camera))]
    public class CameraPerspectiveController : MonoBehaviour
    {
        public enum ViewMode
        {
            ThirdPerson,
            FirstPerson
        }

        [Header("Player References")]
        [SerializeField] private Transform playerRoot;
        [SerializeField] private Transform playerVisualRoot;
        [SerializeField] private Transform firstPersonAnchor;

        [Header("Camera Settings")]
        [SerializeField] private float thirdPersonDistance = 3.8f;
        [SerializeField] private float thirdPersonHeight = 1.55f;
        [SerializeField] private float firstPersonHeight = 1.62f;

        [Header("Camera Rotation")]
        [SerializeField] private float sensitivity = 2f;
        [SerializeField] private float minPitch = -35f;
        [SerializeField] private float maxPitch = 70f;

        [Header("Camera Collision")]
        [SerializeField] private float collisionRadius = 0.18f;
        [SerializeField] private float smoothSpeed = 18f;

        [Header("Camera Modes")]
        [SerializeField] private ViewMode startingView =
            ViewMode.ThirdPerson;

        private ViewMode currentView;
        private float yaw;
        private float pitch = 10f;

        private Renderer[] bodyRenderers;
        private Camera cam;

        public ViewMode CurrentView => currentView;

        private void Awake()
        {
            cam = GetComponent<Camera>();

            if (playerRoot != null)
                yaw = playerRoot.eulerAngles.y;

            if (playerVisualRoot != null)
            {
                bodyRenderers =
                    playerVisualRoot.GetComponentsInChildren<Renderer>(true);
            }

            currentView = startingView;
            UpdateView();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.V))
                TogglePerspective();

            float mouseX =
                Input.GetAxis("Mouse X") * sensitivity;

            float mouseY =
                Input.GetAxis("Mouse Y") * sensitivity;

            yaw += mouseX + MobileInput.Look.x;
            pitch -= mouseY + MobileInput.Look.y;

            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        private void LateUpdate()
        {
            if (playerRoot == null)
                return;

            Quaternion rotation =
                Quaternion.Euler(pitch, yaw, 0f);

            transform.rotation = rotation;

            if (currentView == ViewMode.FirstPerson)
            {
                Vector3 eyePosition = firstPersonAnchor != null
                    ? firstPersonAnchor.position
                    : playerRoot.position +
                      Vector3.up * firstPersonHeight;

                transform.position = Vector3.Lerp(
                    transform.position,
                    eyePosition,
                    smoothSpeed * Time.deltaTime
                );
            }
            else
            {
                Vector3 pivot = playerRoot.position +
                    Vector3.up * thirdPersonHeight;

                Vector3 direction =
                    -rotation * Vector3.forward;

                float distance = thirdPersonDistance;

                if (Physics.SphereCast(
                    pivot,
                    collisionRadius,
                    direction,
                    out RaycastHit hit,
                    distance))
                {
                    bool hitPlayer =
                        hit.transform == playerRoot ||
                        hit.transform.IsChildOf(playerRoot);

                    if (!hitPlayer)
                    {
                        distance = Mathf.Max(
                            0.2f,
                            hit.distance - 0.1f
                        );
                    }
                }

                Vector3 targetPosition =
                    pivot + direction * distance;

                transform.position = Vector3.Lerp(
                    transform.position,
                    targetPosition,
                    smoothSpeed * Time.deltaTime
                );
            }
        }

        public void TogglePerspective()
        {
            currentView =
                currentView == ViewMode.ThirdPerson
                ? ViewMode.FirstPerson
                : ViewMode.ThirdPerson;

            UpdateView();
        }

        public void SetFirstPerson()
        {
            currentView = ViewMode.FirstPerson;
            UpdateView();
        }

        public void SetThirdPerson()
        {
            currentView = ViewMode.ThirdPerson;
            UpdateView();
        }

        private void UpdateView()
        {
            if (bodyRenderers != null)
            {
                foreach (Renderer item in bodyRenderers)
                {
                    if (item != null)
                    {
                        item.enabled =
                            currentView == ViewMode.ThirdPerson;
                    }
                }
            }

            if (cam != null)
            {
                cam.fieldOfView =
                    currentView == ViewMode.FirstPerson
                    ? 78f : 65f;
            }
        }
    }
}
