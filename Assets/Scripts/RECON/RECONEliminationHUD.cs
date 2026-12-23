using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
    /// <summary>
    /// Shows a local-player elimination overlay. This is presentation only;
    /// spectator camera controls and replicated match data are separate systems.
    /// </summary>
    [DisallowMultipleComponent]
    public class RECONEliminationHUD : MonoBehaviour
    {
        [Header("Optional Local Player")]
        [SerializeField] private Transform localPlayer;

        private PlayerHealth subscribedHealth;
        private GameObject panel;
        private Text titleText;
        private Text detailText;

        private void Start()
        {
            BuildOverlay();
            TryBindLocalPlayer();
            SetVisible(false);
        }

        private void Update()
        {
            if (subscribedHealth == null)
                TryBindLocalPlayer();
        }

        private void OnDestroy()
        {
            Unbind();
        }

        private void TryBindLocalPlayer()
        {
            if (localPlayer == null)
            {
                PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
                if (motor != null)
                    localPlayer = motor.transform;
            }

            if (localPlayer == null)
                return;

            PlayerHealth health = localPlayer.GetComponent<PlayerHealth>();
            if (health == null)
                health = localPlayer.GetComponentInParent<PlayerHealth>();

            if (health == null || health == subscribedHealth)
                return;

            Unbind();
            subscribedHealth = health;
            subscribedHealth.OnPlayerEliminatedWithKiller += HandleEliminated;
            subscribedHealth.OnHealthChanged += HandleHealthChanged;

            if (subscribedHealth.IsEliminated)
                ShowElimination(subscribedHealth.gameObject, null);
        }

        private void Unbind()
        {
            if (subscribedHealth == null)
                return;

            subscribedHealth.OnPlayerEliminatedWithKiller -= HandleEliminated;
            subscribedHealth.OnHealthChanged -= HandleHealthChanged;
            subscribedHealth = null;
        }

        private void HandleEliminated(GameObject victim, GameObject killer)
        {
            if (victim == null || localPlayer == null)
                return;

            if (victim.transform != localPlayer &&
                victim.transform.root != localPlayer.root)
                return;

            ShowElimination(victim, killer);
        }

        private void HandleHealthChanged(float health, float armor)
        {
            if (health > 0f)
                SetVisible(false);
        }

        private void ShowElimination(GameObject victim, GameObject killer)
        {
            if (panel == null)
                BuildOverlay();

            titleText.text = "YOU ARE ELIMINATED";
            float damageReceived = subscribedHealth != null
                ? subscribedHealth.TotalDamageReceived : 0f;
            string killerLine = killer != null
                ? "ELIMINATED BY  " + CleanName(killer.name)
                : "ELIMINATED  —  ZONE / ENVIRONMENT";
            detailText.text = killerLine + "\\nDAMAGE RECEIVED  " +
                Mathf.RoundToInt(damageReceived);
            SetVisible(true);
        }

        private void BuildOverlay()
        {
            if (panel != null)
                return;

            RectTransform root = transform as RectTransform;
            if (root == null)
                return;

            panel = new GameObject("EliminationOverlay",
                typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);

            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;

            Image shade = panel.GetComponent<Image>();
            shade.color = new Color(0.015f, 0.02f, 0.035f, 0.88f);
            shade.raycastTarget = true;

            titleText = CreateText("EliminationTitle", panel.transform,
                new Vector2(0.1f, 0.52f), new Vector2(0.8f, 0.12f),
                54, new Color(1f, 0.22f, 0.18f, 1f));

            detailText = CreateText("EliminationDetails", panel.transform,
                new Vector2(0.1f, 0.40f), new Vector2(0.8f, 0.08f),
                26, Color.white);
        }

        private static Text CreateText(string objectName, Transform parent,
            Vector2 anchorMin, Vector2 anchorSize, int fontSize, Color color)
        {
            GameObject go = new GameObject(objectName,
                typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMin + anchorSize;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Text text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        private void SetVisible(bool visible)
        {
            if (panel != null)
                panel.SetActive(visible);
        }

        private static string CleanName(string value)
        {
            return value.Replace("(Clone)", "").Trim();
        }
    }
}
