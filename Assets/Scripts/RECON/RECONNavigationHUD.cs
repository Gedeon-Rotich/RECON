using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
    /// <summary>
    /// Local prototype minimap and heading compass.
    /// Assign a map texture and matching world bounds to display the real level map.
    /// </summary>
    [DisallowMultipleComponent]
    public class RECONNavigationHUD : MonoBehaviour
    {
        [Header("Player and Map")]
        [SerializeField] private Transform player;
        [SerializeField] private Transform headingSource;
        [SerializeField] private Texture2D mapTexture;
        [SerializeField] private Vector2 mapWorldCenter = Vector2.zero;
        [Min(1f)] [SerializeField] private float mapWorldSize = 3000f;
        [SerializeField] private bool rotateMapWithPlayer;

        [Header("Layout")]
        [SerializeField] private Vector2 minimapSize = new Vector2(230f, 230f);
        [SerializeField] private int compassFontSize = 26;

        private RawImage mapImage;
        private RectTransform mapContent;
        private RectTransform playerMarker;
        private RectTransform supplyDropMarker;
        private Text compassText;
        private Text mapLabel;
        private RectTransform safeZoneRing;
        private Image[] safeZoneSegments;
        private RECONClientHudSnapshot ecsSnapshot;
        private bool hasEcsSnapshot;
        private const int SafeZoneSegmentCount = 48;

        private void OnEnable()
        {
            RECONClientHudEvents.SnapshotUpdated += OnEcsSnapshotUpdated;
        }

        private void OnDisable()
        {
            RECONClientHudEvents.SnapshotUpdated -= OnEcsSnapshotUpdated;
        }

        private void OnEcsSnapshotUpdated(RECONClientHudSnapshot snapshot)
        {
            ecsSnapshot = snapshot;
            hasEcsSnapshot = true;
        }

        private void Awake()
        {
            ResolvePlayer();
            BuildNavigationUI();
        }

        private void Update()
        {
            if (player == null || headingSource == null)
                ResolvePlayer();

            UpdateMap();
            UpdateSafeZoneRing();
            UpdateCompass();
        }

        private void ResolvePlayer()
        {
            if (player == null)
            {
                PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
                if (motor != null)
                    player = motor.transform;
            }

            if (headingSource == null)
            {
                Camera mainCamera = Camera.main;
                headingSource = mainCamera != null ? mainCamera.transform : player;
            }
        }

        private void BuildNavigationUI()
        {
            RectTransform root = transform as RectTransform;
            if (root == null)
                return;

            GameObject panel = new GameObject("MinimapWindow",
                typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);

            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(1f, 1f);
            panelRect.anchorMax = new Vector2(1f, 1f);
            panelRect.pivot = new Vector2(1f, 1f);
            panelRect.anchoredPosition = new Vector2(-28f, -28f);
            panelRect.sizeDelta = minimapSize;

            Image panelImage = panel.GetComponent<Image>();
            panelImage.color = new Color(0.025f, 0.045f, 0.065f, 0.88f);
            panelImage.raycastTarget = false;

            GameObject map = new GameObject("MapImage",
                typeof(RectTransform), typeof(RawImage));
            map.transform.SetParent(panel.transform, false);
            mapContent = map.GetComponent<RectTransform>();
            mapContent.anchorMin = Vector2.zero;
            mapContent.anchorMax = Vector2.one;
            mapContent.offsetMin = new Vector2(5f, 5f);
            mapContent.offsetMax = new Vector2(-5f, -5f);

            mapImage = map.GetComponent<RawImage>();
            mapImage.texture = mapTexture;
            mapImage.color = mapTexture != null
                ? Color.white : new Color(0.12f, 0.17f, 0.2f, 1f);
            mapImage.raycastTarget = false;

            CreateGridLine(mapContent, new Vector2(0.33f, 0f),
                new Vector2(0.33f, 1f), new Vector2(1f, 0f));
            CreateGridLine(mapContent, new Vector2(0.66f, 0f),
                new Vector2(0.66f, 1f), new Vector2(1f, 0f));
            CreateGridLine(mapContent, new Vector2(0f, 0.33f),
                new Vector2(1f, 0.33f), new Vector2(0f, 1f));
            CreateGridLine(mapContent, new Vector2(0f, 0.66f),
                new Vector2(1f, 0.66f), new Vector2(0f, 1f));

            BuildSafeZoneRing();
            BuildSupplyDropMarker();

            GameObject marker = new GameObject("PlayerMarker",
                typeof(RectTransform), typeof(Image));
            marker.transform.SetParent(mapContent, false);
            playerMarker = marker.GetComponent<RectTransform>();
            playerMarker.anchorMin = new Vector2(0.5f, 0.5f);
            playerMarker.anchorMax = new Vector2(0.5f, 0.5f);
            playerMarker.pivot = new Vector2(0.5f, 0.5f);
            playerMarker.sizeDelta = new Vector2(20f, 20f);

            Image markerImage = marker.GetComponent<Image>();
            markerImage.color = new Color(1f, 0.82f, 0.2f, 1f);
            markerImage.raycastTarget = false;

            GameObject arrowObject = new GameObject("DirectionArrow",
                typeof(RectTransform), typeof(Text));
            arrowObject.transform.SetParent(marker.transform, false);
            RectTransform arrowRect = arrowObject.GetComponent<RectTransform>();
            arrowRect.anchorMin = Vector2.zero;
            arrowRect.anchorMax = Vector2.one;
            arrowRect.offsetMin = Vector2.zero;
            arrowRect.offsetMax = Vector2.zero;
            Text arrowText = arrowObject.GetComponent<Text>();
            arrowText.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            arrowText.text = "▲";
            arrowText.fontSize = 19;
            arrowText.fontStyle = FontStyle.Bold;
            arrowText.alignment = TextAnchor.MiddleCenter;
            arrowText.color = new Color(0.05f, 0.08f, 0.1f, 1f);
            arrowText.raycastTarget = false;

            mapLabel = CreateText("MapLabel", panel.transform,
                new Vector2(0f, 1f), new Vector2(8f, -5f),
                new Vector2(100f, 24f), 14, TextAnchor.MiddleLeft);
            mapLabel.text = "MAP";

            compassText = CreateText("BearingCompass", root,
                new Vector2(0.5f, 1f), new Vector2(0f, -8f),
                new Vector2(520f, 42f), compassFontSize, TextAnchor.MiddleCenter);
            compassText.text = "N 000°";
        }

        private static void CreateGridLine(Transform parent, Vector2 start,
            Vector2 end, Vector2 direction)
        {
            GameObject line = new GameObject("GridLine",
                typeof(RectTransform), typeof(Image));
            line.transform.SetParent(parent, false);
            RectTransform rect = line.GetComponent<RectTransform>();
            rect.anchorMin = start;
            rect.anchorMax = end;
            rect.sizeDelta = direction.x > 0f
                ? new Vector2(0f, 1f) : new Vector2(1f, 0f);
            Image image = line.GetComponent<Image>();
            image.color = new Color(0.75f, 0.85f, 0.9f, 0.18f);
            image.raycastTarget = false;
        }

        private static Text CreateText(string objectName, Transform parent,
            Vector2 anchor, Vector2 position, Vector2 size, int fontSize,
            TextAnchor alignment)
        {
            GameObject go = new GameObject(objectName,
                typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(anchor.x, anchor.y);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Text text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        private void UpdateMap()
        {
            if (playerMarker == null || mapContent == null || (player == null && !hasEcsSnapshot))
                return;

            float worldX = hasEcsSnapshot ? ecsSnapshot.PlayerWorldX : player.position.x;
            float worldZ = hasEcsSnapshot ? ecsSnapshot.PlayerWorldZ : player.position.z;
            float halfSize = Mathf.Max(1f, mapWorldSize) * 0.5f;
            float x = (worldX - mapWorldCenter.x) / halfSize;
            float y = (worldZ - mapWorldCenter.y) / halfSize;

            playerMarker.anchoredPosition = new Vector2(
                Mathf.Clamp(x, -1f, 1f) * mapContent.rect.width * 0.5f,
                Mathf.Clamp(y, -1f, 1f) * mapContent.rect.height * 0.5f
            );

            UpdateSupplyDropMarker(halfSize);

            float heading = headingSource != null
                ? headingSource.eulerAngles.y : player.eulerAngles.y;

            if (rotateMapWithPlayer)
                mapContent.localRotation = Quaternion.Euler(0f, 0f, heading);
            else
                mapContent.localRotation = Quaternion.identity;

            playerMarker.localRotation = Quaternion.Euler(
                0f, 0f, rotateMapWithPlayer ? 0f : -heading);
        }


        private void BuildSupplyDropMarker()
        {
            GameObject marker = new GameObject("SupplyDropMapMarker",
                typeof(RectTransform), typeof(Image));
            marker.transform.SetParent(mapContent, false);
            supplyDropMarker = marker.GetComponent<RectTransform>();
            supplyDropMarker.anchorMin = new Vector2(0.5f, 0.5f);
            supplyDropMarker.anchorMax = new Vector2(0.5f, 0.5f);
            supplyDropMarker.pivot = new Vector2(0.5f, 0.5f);
            supplyDropMarker.sizeDelta = new Vector2(22f, 22f);
            Image image = marker.GetComponent<Image>();
            image.color = new Color(1f, 0.42f, 0.12f, 1f);
            image.raycastTarget = false;

            GameObject label = new GameObject("SupplyDropLabel",
                typeof(RectTransform), typeof(Text));
            label.transform.SetParent(marker.transform, false);
            RectTransform labelRect = label.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            Text text = label.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.text = "S";
            text.fontSize = 15;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            supplyDropMarker.gameObject.SetActive(false);
        }

        private void UpdateSupplyDropMarker(float halfMap)
        {
            if (supplyDropMarker == null)
                return;
            if (!hasEcsSnapshot || !ecsSnapshot.SupplyDropVisible)
            {
                supplyDropMarker.gameObject.SetActive(false);
                return;
            }

            float x = (ecsSnapshot.SupplyDropWorldX - mapWorldCenter.x) / halfMap;
            float y = (ecsSnapshot.SupplyDropWorldZ - mapWorldCenter.y) / halfMap;
            bool insideMap = Mathf.Abs(x) <= 1f && Mathf.Abs(y) <= 1f;
            supplyDropMarker.gameObject.SetActive(insideMap);
            if (!insideMap)
                return;

            supplyDropMarker.anchoredPosition = new Vector2(
                x * mapContent.rect.width * 0.5f,
                y * mapContent.rect.height * 0.5f);
            Image image = supplyDropMarker.GetComponent<Image>();
            image.color = ecsSnapshot.SupplyDropLanded
                ? new Color(1f, 0.68f, 0.12f, 1f)
                : new Color(1f, 0.3f, 0.12f, 1f);
        }

        private void BuildSafeZoneRing()
        {
            GameObject ring = new GameObject("SafeZoneBoundary",
                typeof(RectTransform));
            ring.transform.SetParent(mapContent, false);
            safeZoneRing = ring.GetComponent<RectTransform>();
            safeZoneRing.anchorMin = new Vector2(0.5f, 0.5f);
            safeZoneRing.anchorMax = new Vector2(0.5f, 0.5f);
            safeZoneRing.pivot = new Vector2(0.5f, 0.5f);
            safeZoneRing.anchoredPosition = Vector2.zero;
            safeZoneSegments = new Image[SafeZoneSegmentCount];

            for (int i = 0; i < SafeZoneSegmentCount; i++)
            {
                GameObject segment = new GameObject("Segment_" + i,
                    typeof(RectTransform), typeof(Image));
                segment.transform.SetParent(safeZoneRing, false);
                Image image = segment.GetComponent<Image>();
                image.color = new Color(0.25f, 0.9f, 1f, 0.95f);
                image.raycastTarget = false;
                safeZoneSegments[i] = image;
            }

            safeZoneRing.gameObject.SetActive(false);
        }

        private void UpdateSafeZoneRing()
        {
            if (safeZoneRing == null || safeZoneSegments == null)
                return;

            if (!hasEcsSnapshot || !ecsSnapshot.SafeZoneActive ||
                ecsSnapshot.SafeZoneRadius <= 0f || mapContent.rect.width <= 0f)
            {
                safeZoneRing.gameObject.SetActive(false);
                return;
            }

            safeZoneRing.gameObject.SetActive(true);
            float halfMap = Mathf.Max(1f, mapWorldSize) * 0.5f;
            float centerX = (ecsSnapshot.SafeZoneCenterX - mapWorldCenter.x) / halfMap;
            float centerY = (ecsSnapshot.SafeZoneCenterY - mapWorldCenter.y) / halfMap;
            safeZoneRing.anchoredPosition = new Vector2(
                centerX * mapContent.rect.width * 0.5f,
                centerY * mapContent.rect.height * 0.5f);

            float radiusPixels = ecsSnapshot.SafeZoneRadius /
                Mathf.Max(1f, mapWorldSize) * mapContent.rect.width;
            float circumference = 2f * Mathf.PI * radiusPixels;
            float segmentLength = circumference / SafeZoneSegmentCount + 1f;

            for (int i = 0; i < SafeZoneSegmentCount; i++)
            {
                RectTransform segment = safeZoneSegments[i].rectTransform;
                float angle = i * (360f / SafeZoneSegmentCount);
                float radians = angle * Mathf.Deg2Rad;
                segment.anchorMin = new Vector2(0.5f, 0.5f);
                segment.anchorMax = new Vector2(0.5f, 0.5f);
                segment.pivot = new Vector2(0.5f, 0.5f);
                segment.anchoredPosition = new Vector2(
                    Mathf.Cos(radians) * radiusPixels,
                    Mathf.Sin(radians) * radiusPixels);
                segment.sizeDelta = new Vector2(segmentLength, 2.5f);
                segment.localRotation = Quaternion.Euler(0f, 0f, angle + 90f);
                safeZoneSegments[i].color = ecsSnapshot.SafeZoneShrinking
                    ? new Color(1f, 0.55f, 0.2f, 1f)
                    : new Color(0.25f, 0.9f, 1f, 0.95f);
            }
        }

        private void UpdateCompass()
        {
            if (compassText == null || headingSource == null)
                return;

            float bearing = Mathf.Repeat(headingSource.eulerAngles.y, 360f);
            int degrees = Mathf.RoundToInt(bearing) % 360;
            compassText.text = GetCardinalDirection(degrees) + "  " +
                degrees.ToString("000") + "°";
        }

        private static string GetCardinalDirection(int degrees)
        {
            string[] directions =
                { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int index = Mathf.RoundToInt(degrees / 45f) % 8;
            return directions[index];
        }

        public void SetMapTexture(Texture2D texture)
        {
            mapTexture = texture;
            if (mapImage != null)
            {
                mapImage.texture = texture;
                mapImage.color = texture != null ? Color.white :
                    new Color(0.12f, 0.17f, 0.2f, 1f);
            }
        }

        public void SetMapWorldBounds(Vector2 center, float worldSize)
        {
            mapWorldCenter = center;
            mapWorldSize = Mathf.Max(1f, worldSize);
        }
    }
}
