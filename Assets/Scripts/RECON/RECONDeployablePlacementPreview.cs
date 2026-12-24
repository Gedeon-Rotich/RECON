using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Lightweight client-only footprint hint for deployables.
    /// This preview is advisory; the dedicated server independently validates every placement.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONDeployablePlacementPreview : MonoBehaviour
    {
        [SerializeField, Min(0.75f)] private float previewDistance = 2f;
        [SerializeField, Min(0.5f)] private float rayHeight = 2f;
        [SerializeField, Min(0.5f)] private float groundRayLength = 5f;

        private Camera gameplayCamera;
        private LineRenderer tripwireLine;
        private LineRenderer barricadeLine;
        private Material lineMaterial;
        private int tripwireCount;
        private int barricadeCount;
        private bool hasSnapshot;

        private void OnEnable()
        {
            RECONClientHudEvents.SnapshotUpdated += OnSnapshotUpdated;
            CreatePreviewLines();
        }

        private void OnDisable()
        {
            RECONClientHudEvents.SnapshotUpdated -= OnSnapshotUpdated;
            if (tripwireLine != null) tripwireLine.enabled = false;
            if (barricadeLine != null) barricadeLine.enabled = false;
        }

        private void OnDestroy()
        {
            if (lineMaterial != null)
                Destroy(lineMaterial);
        }

        private void OnSnapshotUpdated(RECONClientHudSnapshot snapshot)
        {
            tripwireCount = snapshot.Tripwires;
            barricadeCount = snapshot.Barricades;
            hasSnapshot = true;
        }

        private void CreatePreviewLines()
        {
            if (tripwireLine != null || barricadeLine != null)
                return;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
                return;

            lineMaterial = new Material(shader);
            tripwireLine = CreateLine("TripwireFootprintPreview", 2);
            barricadeLine = CreateLine("BarricadeFootprintPreview", 5);
        }

        private LineRenderer CreateLine(string objectName, int pointCount)
        {
            var child = new GameObject(objectName);
            child.transform.SetParent(transform, false);
            var line = child.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = pointCount;
            line.startWidth = 0.055f;
            line.endWidth = 0.055f;
            line.material = lineMaterial;
            line.numCapVertices = 2;
            line.numCornerVertices = 2;
            line.enabled = false;
            return line;
        }

        private void LateUpdate()
        {
            if (!hasSnapshot)
                return;

            if (tripwireLine == null || barricadeLine == null)
                CreatePreviewLines();

            if (tripwireLine == null || barricadeLine == null)
                return;

            if (tripwireCount <= 0 && barricadeCount <= 0)
            {
                tripwireLine.enabled = false;
                barricadeLine.enabled = false;
                return;
            }

            if (gameplayCamera == null)
                gameplayCamera = Camera.main;

            if (gameplayCamera == null)
            {
                tripwireLine.enabled = false;
                barricadeLine.enabled = false;
                return;
            }

            Vector3 forward = Vector3.ProjectOnPlane(gameplayCamera.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.5f)
                forward = Vector3.ProjectOnPlane(gameplayCamera.transform.right, Vector3.up).normalized;

            Vector3 desired = gameplayCamera.transform.position + forward * previewDistance;
            Vector3 origin = desired + Vector3.up * rayHeight;
            bool hasGround = Physics.Raycast(origin, Vector3.down, out RaycastHit groundHit,
                groundRayLength, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool walkable = hasGround && Vector3.Dot(groundHit.normal, Vector3.up) >= 0.75f;
            Vector3 centre = walkable ? groundHit.point + Vector3.up * 0.08f : desired;
            bool clearApproach = !Physics.Linecast(gameplayCamera.transform.position,
                centre + Vector3.up * 0.65f, out RaycastHit obstruction,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                obstruction.collider == null;
            bool validHint = walkable && clearApproach;
            Color hint = validHint
                ? new Color(0.15f, 1f, 0.35f, 0.9f)
                : new Color(1f, 0.18f, 0.12f, 0.95f);

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            if (tripwireCount > 0)
            {
                tripwireLine.enabled = true;
                tripwireLine.startColor = hint;
                tripwireLine.endColor = hint;
                tripwireLine.SetPosition(0, centre - right * 1.5f);
                tripwireLine.SetPosition(1, centre + right * 1.5f);
            }
            else tripwireLine.enabled = false;

            if (barricadeCount > 0)
            {
                barricadeLine.enabled = true;
                barricadeLine.startColor = hint;
                barricadeLine.endColor = hint;
                Vector3 halfWidth = right * 0.9f;
                Vector3 halfDepth = forward * 0.18f;
                barricadeLine.SetPosition(0, centre - halfWidth - halfDepth);
                barricadeLine.SetPosition(1, centre + halfWidth - halfDepth);
                barricadeLine.SetPosition(2, centre + halfWidth + halfDepth);
                barricadeLine.SetPosition(3, centre - halfWidth + halfDepth);
                barricadeLine.SetPosition(4, centre - halfWidth - halfDepth);
            }
            else barricadeLine.enabled = false;
        }
    }
}
