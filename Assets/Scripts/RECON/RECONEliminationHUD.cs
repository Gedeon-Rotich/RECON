using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
    /// <summary>
    /// Local prototype elimination overlay with basic follow-camera spectating.
    /// Multiplayer target eligibility must be supplied by the authoritative server.
    /// </summary>
    [DisallowMultipleComponent]
    public class RECONEliminationHUD : MonoBehaviour
    {
        [Header("Optional Local Player")]
        [SerializeField] private Transform localPlayer;

        private PlayerHealth subscribedHealth;
        private bool networkEliminated;
        private GameObject panel;
        private Text titleText;
        private Text detailText;
        private Text spectatorText;
        private Button spectatorButton;
        private CameraPerspectiveController spectatorCamera;
        private int spectatorIndex = -1;
        private Transform currentSpectatorTarget;

        private void Start()
        {
            BuildOverlay();
            SetVisible(false);
            RECONCombatPresentationEvents.Eliminated -= HandleNetworkElimination;
            RECONCombatPresentationEvents.Eliminated += HandleNetworkElimination;
            TryBindLocalPlayer();
        }

        private void Update()
        {
            if (subscribedHealth == null)
                TryBindLocalPlayer();
        }

        private void OnDestroy()
        {
            RECONCombatPresentationEvents.Eliminated -= HandleNetworkElimination;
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
            spectatorCamera = localPlayer.GetComponentInChildren<CameraPerspectiveController>(true);

            if (subscribedHealth.IsEliminated)
                ShowElimination(subscribedHealth.gameObject, subscribedHealth.LastDamageSource);
        }

        private void Unbind()
        {
            if (subscribedHealth != null)
            {
                subscribedHealth.OnPlayerEliminatedWithKiller -= HandleEliminated;
                subscribedHealth.OnHealthChanged -= HandleHealthChanged;
            }

            if (spectatorCamera != null)
                spectatorCamera.RestoreLocalTarget();

            subscribedHealth = null;
            currentSpectatorTarget = null;
            spectatorIndex = -1;
        }

        private void HandleNetworkElimination(bool victimIsLocal, bool killerIsLocal,
            int killerNetworkId, int damageReceived, int sequence)
        {
            if (!victimIsLocal || networkEliminated)
                return;

            networkEliminated = true;
            if (panel == null)
                BuildOverlay();
            if (titleText == null || detailText == null)
                return;

            titleText.text = "YOU ARE ELIMINATED";
            string killerLine = killerNetworkId > 0
                ? "ELIMINATED BY  " + (killerIsLocal ? "YOU" : "OPPONENT")
                : "ELIMINATED  —  ZONE / ENVIRONMENT";
            detailText.text = killerLine + "\nDAMAGE RECEIVED  " + damageReceived;
            SetVisible(true);
            if (spectatorText != null)
            {
                spectatorText.text = "SPECTATING UNAVAILABLE";
                spectatorButton.interactable = false;
            }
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
            {
                networkEliminated = false;
                SetVisible(false);
                if (spectatorCamera != null)
                    spectatorCamera.RestoreLocalTarget();
                currentSpectatorTarget = null;
            }
        }

        private void ShowElimination(GameObject victim, GameObject killer)
        {
            if (panel == null)
                BuildOverlay();

            if (titleText == null || detailText == null)
                return;

            titleText.text = "YOU ARE ELIMINATED";
            float damageReceived = subscribedHealth != null
                ? subscribedHealth.TotalDamageReceived : 0f;
            string killerLine = killer != null
                ? "ELIMINATED BY  " + CleanName(killer.name)
                : "ELIMINATED  —  ZONE / ENVIRONMENT";
            detailText.text = killerLine + "\nDAMAGE RECEIVED  " +
                Mathf.RoundToInt(damageReceived);

            spectatorIndex = -1;
            currentSpectatorTarget = null;
            if (spectatorCamera != null)
                spectatorCamera.RestoreLocalTarget();

            SetVisible(true);
            RefreshSpectatorButton();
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
                new Vector2(0.1f, 0.56f), new Vector2(0.8f, 0.12f),
                54, new Color(1f, 0.22f, 0.18f, 1f));

            detailText = CreateText("EliminationDetails", panel.transform,
                new Vector2(0.1f, 0.43f), new Vector2(0.8f, 0.12f),
                26, Color.white);

            CreateSpectatorButton(panel.transform);
        }

        private void CreateSpectatorButton(Transform parent)
        {
            GameObject buttonObject = new GameObject("SpectateNextButton",
                typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);

            RectTransform rect = buttonObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.35f, 0.22f);
            rect.anchorMax = new Vector2(0.65f, 0.31f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image image = buttonObject.GetComponent<Image>();
            image.color = new Color(0.12f, 0.42f, 0.68f, 0.95f);

            spectatorButton = buttonObject.GetComponent<Button>();
            spectatorButton.targetGraphic = image;
            spectatorButton.onClick.AddListener(CycleSpectatorTarget);

            spectatorText = CreateText("SpectateButtonLabel", buttonObject.transform,
                Vector2.zero, Vector2.one, 22, Color.white);
            spectatorText.text = "SPECTATE NEXT";
        }

        private void CycleSpectatorTarget()
        {
            if (spectatorCamera == null || localPlayer == null)
            {
                RefreshSpectatorButton();
                return;
            }

            PlayerHealth[] players = FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None);
            int eligibleCount = 0;
            for (int i = 0; i < players.Length; i++)
            {
                if (IsEligibleSpectator(players[i]))
                    eligibleCount++;
            }

            if (eligibleCount == 0)
            {
                spectatorText.text = "NO SURVIVORS";
                spectatorButton.interactable = false;
                return;
            }

            int start = spectatorIndex;
            for (int step = 1; step <= players.Length; step++)
            {
                int index = (start + step) % players.Length;
                if (!IsEligibleSpectator(players[index]))
                    continue;

                spectatorIndex = index;
                currentSpectatorTarget = players[index].transform;
                spectatorCamera.SetSpectatorTarget(currentSpectatorTarget);
                spectatorText.text = "SPECTATING: " + CleanName(players[index].gameObject.name);
                spectatorButton.interactable = true;
                return;
            }

            RefreshSpectatorButton();
        }

        private bool IsEligibleSpectator(PlayerHealth health)
        {
            return health != null &&
                   !health.IsEliminated &&
                   localPlayer != null &&
                   health.transform.root != localPlayer.root;
        }

        private void RefreshSpectatorButton()
        {
            if (spectatorButton == null)
                return;

            bool canSpectate = spectatorCamera != null;
            spectatorButton.interactable = canSpectate;
            if (spectatorText != null)
                spectatorText.text = canSpectate ? "SPECTATE NEXT" : "SPECTATING UNAVAILABLE";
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
