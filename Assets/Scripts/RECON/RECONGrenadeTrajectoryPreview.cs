using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Local-only approximate grenade arc preview. This is visual guidance, never
    /// sent to the server and never used to decide collision or damage.
    /// Match these values to RECONGrenadeAuthoring in the shared SubScene.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONGrenadeTrajectoryPreview : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField, Min(1f)] private float launchSpeed = 14f;
        [SerializeField, Min(0f)] private float gravity = 9.81f;
        [SerializeField, Min(0.02f)] private float simulationStep = 0.1f;
        [SerializeField, Range(4, 40)] private int previewSteps = 24;
        [SerializeField, Min(0f)] private float launchHeightOffset = -0.15f;
        [SerializeField] private LayerMask collisionMask = ~0;

        private LineRenderer line;
        private Material runtimeMaterial;

        private void Awake()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            line = GetComponent<LineRenderer>();
            if (line == null) line = gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 0;
            line.startWidth = 0.045f;
            line.endWidth = 0.012f;
            line.numCapVertices = 2;
            line.numCornerVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                runtimeMaterial = new Material(shader);
                line.material = runtimeMaterial;
            }
            line.startColor = new Color(1f, 0.82f, 0.35f, 0.9f);
            line.endColor = new Color(1f, 0.35f, 0.12f, 0.25f);
        }

        private void LateUpdate()
        {
            bool aimingThrow = MobileInput.GrenadeHeld || MobileInput.SmokeGrenadeHeld ||
                Input.GetKey(KeyCode.T) || Input.GetKey(KeyCode.Y);
            if (!aimingThrow || viewCamera == null)
            {
                line.positionCount = 0;
                return;
            }

            Vector3 origin = viewCamera.transform.position +
                viewCamera.transform.forward * 0.55f +
                Vector3.up * launchHeightOffset;
            Vector3 velocity = viewCamera.transform.forward * launchSpeed +
                Vector3.up * 1.5f;
            line.positionCount = previewSteps + 1;
            line.SetPosition(0, origin);

            for (int i = 1; i <= previewSteps; i++)
            {
                float time = simulationStep;
                Vector3 next = origin + velocity * time +
                    Vector3.down * (0.5f * gravity * time * time);

                if (Physics.Linecast(origin, next, out RaycastHit hit, collisionMask,
                    QueryTriggerInteraction.Ignore))
                {
                    line.SetPosition(i, hit.point);
                    line.positionCount = i + 1;
                    break;
                }

                line.SetPosition(i, next);
                origin = next;
                velocity += Vector3.down * gravity * time;
            }
        }

        private void OnDisable()
        {
            if (line != null) line.positionCount = 0;
        }

        private void OnDestroy()
        {
            if (runtimeMaterial != null)
            {
                if (Application.isPlaying) Destroy(runtimeMaterial);
                else DestroyImmediate(runtimeMaterial);
            }
        }
    }
}