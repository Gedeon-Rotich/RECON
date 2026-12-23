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
        private Text compassText;
        private Text mapLabel;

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
            if (player == null || playerMarker == null || mapContent == null)
                return;

            Vector3 position = player.position;
            float halfSize = Mathf.Max(1f, mapWorldSize) * 0.5f;
            float x = (position.x - mapWorldCenter.x) / halfSize;
            float y = (position.z - mapWorldCenter.y) / halfSize;

            playerMarker.anchoredPosition = new Vector2(
                Mathf.Clamp(x, -1f, 1f) * mapContent.rect.width * 0.5f,
                Mathf.Clamp(y, -1f, 1f) * mapContent.rect.height * 0.5f
            );

            float heading = headingSource != null
                ? headingSource.eulerAngles.y : player.eulerAngles.y;

            if (rotateMapWithPlayer)
                mapContent.localRotation = Quaternion.Euler(0f, 0f, heading);
            else
                mapContent.localRotation = Quaternion.identity;

            playerMarker.localRotation = Quaternion.Euler(
                0f, 0f, rotateMapWithPlayer ? 0f : -heading);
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
