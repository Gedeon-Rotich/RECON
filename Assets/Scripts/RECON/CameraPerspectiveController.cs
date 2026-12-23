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
        [Min(0.1f)] [SerializeField] private float thirdPersonDistance = 3.8f;
        [Min(0f)] [SerializeField] private float thirdPersonHeight = 1.55f;
        [Min(0f)] [SerializeField] private float firstPersonHeight = 1.62f;

        [Header("Camera Rotation")]
        [Min(0f)] [SerializeField] private float sensitivity = 2f;
        [SerializeField] private float minPitch = -35f;
        [SerializeField] private float maxPitch = 70f;

        [Header("Camera Collision")]
        [Min(0.01f)] [SerializeField] private float collisionRadius = 0.18f;
        [Min(0f)] [SerializeField] private float smoothSpeed = 18f;

        [Header("Camera Modes")]
        [SerializeField] private ViewMode startingView = ViewMode.ThirdPerson;

        private ViewMode currentView;
        private float yaw;
        private float pitch = 10f;
        private Renderer[] bodyRenderers;
        private Camera cam;
        private Transform originalPlayerRoot;
        private Transform originalFirstPersonAnchor;

        public ViewMode CurrentView => currentView;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            originalPlayerRoot = playerRoot;
            originalFirstPersonAnchor = firstPersonAnchor;

            if (playerRoot != null)
                yaw = playerRoot.eulerAngles.y;

            CacheBodyRenderers();

            currentView = startingView;
            UpdateView();
        }

        private void OnValidate()
        {
            thirdPersonDistance = Mathf.Max(0.1f, thirdPersonDistance);
            thirdPersonHeight = Mathf.Max(0f, thirdPersonHeight);
            firstPersonHeight = Mathf.Max(0f, firstPersonHeight);
            sensitivity = Mathf.Max(0f, sensitivity);
            collisionRadius = Mathf.Max(0.01f, collisionRadius);
            smoothSpeed = Mathf.Max(0f, smoothSpeed);

            if (minPitch > maxPitch)
            {
                float swap = minPitch;
                minPitch = maxPitch;
                maxPitch = swap;
            }
        }

        private void CacheBodyRenderers()
        {
            bodyRenderers = playerVisualRoot != null
                ? playerVisualRoot.GetComponentsInChildren<Renderer>(true)
                : null;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.V))
                TogglePerspective();

            float mouseX = Input.GetAxis("Mouse X") * sensitivity;
            float mouseY = Input.GetAxis("Mouse Y") * sensitivity;

            yaw += mouseX + MobileInput.Look.x;
            pitch -= mouseY + MobileInput.Look.y;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        private void LateUpdate()
        {
            if (playerRoot == null)
                return;

            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.rotation = rotation;

            if (currentView == ViewMode.FirstPerson)
            {
                Vector3 eyePosition = firstPersonAnchor != null
                    ? firstPersonAnchor.position
                    : playerRoot.position + Vector3.up * firstPersonHeight;

                transform.position = Vector3.Lerp(
                    transform.position,
                    eyePosition,
                    GetSmoothFactor()
                );
            }
            else
            {
                Vector3 pivot = playerRoot.position +
                    Vector3.up * thirdPersonHeight;
                Vector3 direction = -(rotation * Vector3.forward);
                float distance = thirdPersonDistance;

                if (Physics.SphereCast(
                    pivot,
                    collisionRadius,
                    direction,
                    out RaycastHit hit,
                    thirdPersonDistance,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
                {
                    bool hitPlayer = hit.transform == playerRoot ||
                        hit.transform.IsChildOf(playerRoot);

                    if (!hitPlayer)
                        distance = Mathf.Clamp(
                            hit.distance - collisionRadius,
                            0.2f,
                            thirdPersonDistance
                        );
                }

                Vector3 targetPosition = pivot + direction * distance;

                transform.position = Vector3.Lerp(
                    transform.position,
                    targetPosition,
                    GetSmoothFactor()
                );
            }
        }

        private float GetSmoothFactor()
        {
            return smoothSpeed <= 0f
                ? 1f
                : 1f - Mathf.Exp(-smoothSpeed * Time.deltaTime);
        }

        /// <summary>
        /// Makes this prototype camera follow another player while spectating.
        /// The server must provide a validated target list in multiplayer.
        /// </summary>
        public void SetSpectatorTarget(Transform target)
        {
            if (target == null)
                return;

            playerRoot = target;
            firstPersonAnchor = null;
            yaw = target.eulerAngles.y;
            pitch = 10f;
        }

        public void RestoreLocalTarget()
        {
            if (originalPlayerRoot == null)
                return;

            playerRoot = originalPlayerRoot;
            firstPersonAnchor = originalFirstPersonAnchor;
            yaw = originalPlayerRoot.eulerAngles.y;
            pitch = 10f;
        }

        public void TogglePerspective()
        {
            currentView = currentView == ViewMode.ThirdPerson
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
                        item.enabled = currentView == ViewMode.ThirdPerson;
                }
            }

            if (cam == null)
                cam = GetComponent<Camera>();

            if (cam != null)
                cam.fieldOfView = currentView == ViewMode.FirstPerson
                    ? 78f : 65f;
        }

        // Prototype camera only. Multiplayer ownership and remote-player
        // camera isolation will be configured in the network player prefab.
    }
}