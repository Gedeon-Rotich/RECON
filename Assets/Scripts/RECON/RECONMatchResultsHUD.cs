using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
    /// <summary>
    /// Local prototype post-match results panel. Multiplayer stats must be
    /// replicated from the authoritative server before production use.
    /// </summary>
    [DisallowMultipleComponent]
    public class RECONMatchResultsHUD : MonoBehaviour
    {
        [SerializeField] private MatchManager matchManager;
        [SerializeField] private BattleRoyaleController battleRoyaleController;
        [SerializeField] private Transform localPlayer;

        private GameObject panel;
        private Text headingText;
        private Text winnerText;
        private Text statisticsText;
        private Button closeButton;

        private void Start()
        {
            if (matchManager == null)
                matchManager = FindFirstObjectByType<MatchManager>();
            if (battleRoyaleController == null)
                battleRoyaleController = FindFirstObjectByType<BattleRoyaleController>();

            if (localPlayer == null)
            {
                PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
                if (motor != null)
                    localPlayer = motor.transform;
            }

            BuildPanel();
            SetVisible(false);

            if (matchManager != null)
            {
                matchManager.OnMatchCompleted -= ShowResults;
                matchManager.OnMatchCompleted += ShowResults;

                if (matchManager.CurrentMatchState == MatchState.Completed)
                    ShowResults();
            }
        }

        private void OnDestroy()
        {
            if (matchManager != null)
                matchManager.OnMatchCompleted -= ShowResults;
        }

        private void ShowResults()
        {
            if (panel == null)
                BuildPanel();
            if (headingText == null || winnerText == null || statisticsText == null)
                return;

            PlayerHealth health = localPlayer != null
                ? localPlayer.GetComponent<PlayerHealth>() : null;
            if (health == null && localPlayer != null)
                health = localPlayer.GetComponentInParent<PlayerHealth>();

            GameObject winner = battleRoyaleController != null
                ? battleRoyaleController.WinningPlayer : null;

            bool localWon = winner != null && localPlayer != null &&
                (winner.transform == localPlayer || winner.transform.root == localPlayer.root);

            headingText.text = localWon ? "VICTORY" : "MATCH COMPLETE";

            if (winner != null)
                winnerText.text = "WINNER  " + CleanName(winner.name);
            else if (matchManager != null &&
                     matchManager.CurrentGameMode == GameMode.BattleRoyale &&
                     battleRoyaleController != null &&
                     battleRoyaleController.AlivePlayerCount > 0)
                winnerText.text = "MATCH ENDED  —  NO FINAL WINNER";
            else
                winnerText.text = "RESULTS";

            int placement = battleRoyaleController != null && localPlayer != null
                ? battleRoyaleController.GetPlacement(localPlayer.gameObject) : 0;

            string placementLine = matchManager != null &&
                matchManager.CurrentGameMode == GameMode.BattleRoyale
                ? (placement > 0 ? "PLACEMENT  #" + placement : "PLACEMENT  —")
                : "PLACEMENT  N/A (TEAM DEATHMATCH)";

            if (health != null)
            {
                statisticsText.text =
                    placementLine + "\n" +
                    "KILLS  " + health.KillCount + "\n" +
                    "DAMAGE DEALT  " + Mathf.RoundToInt(health.TotalDamageDealt) + "\n" +
                    "DAMAGE RECEIVED  " + Mathf.RoundToInt(health.TotalDamageReceived) + "\n" +
                    "SURVIVAL TIME  " + FormatTime(health.SurvivalTime);
            }
            else
            {
                statisticsText.text = placementLine +
                    "\nPLAYER STATISTICS UNAVAILABLE";
            }

            SetVisible(true);
        }

        private void BuildPanel()
        {
            if (panel != null)
                return;

            RectTransform root = transform as RectTransform;
            if (root == null)
                return;

            panel = new GameObject("MatchResultsPanel",
                typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);

            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;

            Image shade = panel.GetComponent<Image>();
            shade.color = new Color(0.015f, 0.025f, 0.045f, 0.94f);
            shade.raycastTarget = true;

            headingText = CreateText("ResultsHeading", panel.transform,
                new Vector2(0.1f, 0.72f), new Vector2(0.8f, 0.13f),
                58, new Color(1f, 0.78f, 0.2f, 1f));

            winnerText = CreateText("ResultsWinner", panel.transform,
                new Vector2(0.1f, 0.62f), new Vector2(0.8f, 0.08f),
                30, Color.white);

            statisticsText = CreateText("ResultsStatistics", panel.transform,
                new Vector2(0.2f, 0.27f), new Vector2(0.6f, 0.32f),
                27, Color.white);

            GameObject buttonObject = new GameObject("CloseResultsButton",
                typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(panel.transform, false);

            RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
            buttonRect.anchorMin = new Vector2(0.38f, 0.12f);
            buttonRect.anchorMax = new Vector2(0.62f, 0.21f);
            buttonRect.offsetMin = Vector2.zero;
            buttonRect.offsetMax = Vector2.zero;

            Image buttonImage = buttonObject.GetComponent<Image>();
            buttonImage.color = new Color(0.12f, 0.42f, 0.68f, 1f);

            closeButton = buttonObject.GetComponent<Button>();
            closeButton.targetGraphic = buttonImage;
            closeButton.onClick.AddListener(() => SetVisible(false));

            Text buttonLabel = CreateText("CloseLabel", buttonObject.transform,
                Vector2.zero, Vector2.one, 22, Color.white);
            buttonLabel.text = "CLOSE";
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

        private static string FormatTime(float seconds)
        {
            int totalSeconds = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return (totalSeconds / 60).ToString("00") + ":" +
                (totalSeconds % 60).ToString("00");
        }

        private static string CleanName(string value)
        {
            return value.Replace("(Clone)", "").Trim();
        }
    }
}
