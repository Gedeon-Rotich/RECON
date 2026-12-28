using System;\nusing Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
    /// <summary>
    /// Client-side results overlay driven only by the replicated ECS player Ghost.
    /// Attach this component to a RectTransform under the in-match HUD Canvas.
    /// It does not decide winners, calculate rewards, or disconnect players.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONECSMatchResultsHUD : MonoBehaviour
    {
        [Header("Display")]
        [SerializeField] private bool showDamageDealt = true;
        [SerializeField] private bool showKills = true;
        [SerializeField, Min(16)] private int headingFontSize = 48;
        [SerializeField, Min(12)] private int bodyFontSize = 24;

        private EntityQuery localPlayerQuery;
        private EntityManager entityManager;
        private World sourceWorld;
        private GameObject panel;
        private Text heading;
        private Text winner;
        private Text summary;
        private Button dismissButton;
        public event Action OnContinueRequested;
        private int lastShownSequence = int.MinValue;
        private bool queryReady;

        private void OnEnable()
        {
            BuildPanel();
            SetVisible(false);
            TryBindClientWorld();
        }

        private void OnDisable()
        {
            queryReady = false;
            if (sourceWorld != null && sourceWorld.IsCreated && localPlayerQuery.IsCreated)
                localPlayerQuery.Dispose();
            sourceWorld = null;
        }

        private void Update()
        {
            if (!queryReady || sourceWorld == null || !sourceWorld.IsCreated ||
                !entityManager.IsCreated)
            {
                TryBindClientWorld();
                return;
            }

            using (var players = localPlayerQuery.ToEntityArray(Allocator.Temp))
            {
                if (players.Length == 0)
                    return;

                Entity localPlayer = players[0];
                RECONMatchRuntime runtime =
                    entityManager.GetComponentData<RECONMatchRuntime>(localPlayer);

                if (runtime.State != 3 || runtime.MatchSequence == lastShownSequence)
                    return;

                lastShownSequence = runtime.MatchSequence;
                ShowResults(localPlayer, runtime);
            }
        }

        private void TryBindClientWorld()
        {
            World candidate = World.DefaultGameObjectInjectionWorld;
            if (candidate == null || !candidate.IsCreated || !candidate.IsClient())
                return;

            if (sourceWorld == candidate && queryReady)
                return;

            if (sourceWorld != null && sourceWorld.IsCreated && localPlayerQuery.IsCreated)
                localPlayerQuery.Dispose();

            sourceWorld = candidate;
            entityManager = candidate.EntityManager;
            localPlayerQuery = entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<RECONPlayerTag>(),
                ComponentType.ReadOnly<RECONMatchRuntime>(),
                ComponentType.ReadOnly<RECONPlayerVitals>(),
                ComponentType.ReadOnly<RECONCombatStats>(),
                ComponentType.ReadOnly<GhostOwner>(),
                ComponentType.ReadOnly<GhostOwnerIsLocal>());
            queryReady = true;
        }

        private void ShowResults(Entity localPlayer, RECONMatchRuntime runtime)
        {
            if (panel == null)
                BuildPanel();
            if (heading == null || winner == null || summary == null)
                return;

            GhostOwner owner = entityManager.GetComponentData<GhostOwner>(localPlayer);
            RECONCombatStats combat = entityManager.GetComponentData<RECONCombatStats>(localPlayer);
            RECONPlayerVitals vitals = entityManager.GetComponentData<RECONPlayerVitals>(localPlayer);

            bool localWon = runtime.WinnerNetworkId != 0 &&
                            runtime.WinnerNetworkId == owner.NetworkId;

            heading.text = localWon ? "VICTORY" : "MATCH COMPLETE";
            if (runtime.WinnerNetworkId == 0)
                winner.text = "NO WINNER DECLARED";
            else if (localWon)
                winner.text = "WINNER  YOU";
            else
                winner.text = "WINNER  PLAYER #" + runtime.WinnerNetworkId;

            string details = "SURVIVORS  " + Mathf.Max(0, runtime.AlivePlayers) +
                             " / " + Mathf.Max(0, runtime.ParticipantsAtStart);
            if (runtime.ParticipantsAtStart <= 0)
                details = "SURVIVORS  " + Mathf.Max(0, runtime.AlivePlayers) +
                          "  |  MATCH DID NOT START";

            if (showKills)
                details += "\nKILLS  " + Mathf.Max(0, combat.Kills);
            if (showDamageDealt)
                details += "\nDAMAGE DEALT  " + Mathf.RoundToInt(
                    Mathf.Max(0f, combat.DamageDealt));
            details += "\nYOUR STATUS  " +
                       (vitals.IsEliminated ? "ELIMINATED" : "ALIVE AT MATCH END");
            details += "\nMATCH  #" + Mathf.Max(0, runtime.MatchSequence);

            summary.text = details;
            SetVisible(true);
        }

        private void BuildPanel()
        {
            if (panel != null)
                return;

            RectTransform root = transform as RectTransform;
            if (root == null)
            {
                Debug.LogError("RECONECSMatchResultsHUD must be attached to a RectTransform under a Canvas.", this);
                return;
            }

            panel = new GameObject("RECONECSMatchResultsPanel",
                typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);

            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;

            Image shade = panel.GetComponent<Image>();
            shade.color = new Color(0.012f, 0.022f, 0.04f, 0.96f);
            shade.raycastTarget = true;

            heading = CreateText("ResultsHeading", panel.transform,
                new Vector2(0.08f, 0.72f), new Vector2(0.84f, 0.14f),
                headingFontSize, new Color(1f, 0.76f, 0.18f, 1f));

            winner = CreateText("ResultsWinner", panel.transform,
                new Vector2(0.08f, 0.61f), new Vector2(0.84f, 0.08f),
                bodyFontSize + 4, Color.white);

            summary = CreateText("ResultsSummary", panel.transform,
                new Vector2(0.14f, 0.25f), new Vector2(0.72f, 0.32f),
                bodyFontSize, Color.white);
            summary.alignment = TextAnchor.MiddleCenter;

            GameObject buttonObject = new GameObject("DismissResultsButton",
                typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(panel.transform, false);

            RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
            buttonRect.anchorMin = new Vector2(0.36f, 0.09f);
            buttonRect.anchorMax = new Vector2(0.64f, 0.19f);
            buttonRect.offsetMin = Vector2.zero;
            buttonRect.offsetMax = Vector2.zero;

            Image buttonImage = buttonObject.GetComponent<Image>();
            buttonImage.color = new Color(0.10f, 0.36f, 0.58f, 1f);
            dismissButton = buttonObject.GetComponent<Button>();
            dismissButton.targetGraphic = buttonImage;
            dismissButton.onClick.AddListener(HandleContinuePressed);

            Text buttonLabel = CreateText("DismissLabel", buttonObject.transform,
                Vector2.zero, Vector2.one, Mathf.Max(16, bodyFontSize - 2), Color.white);
            buttonLabel.text = "CONTINUE";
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
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private void HandleContinuePressed()
        {
            if (OnContinueRequested != null)
                OnContinueRequested.Invoke();
            else
                SetVisible(false);
        }

        public void HideResults()
        {
            SetVisible(false);
        }

        private void SetVisible(bool visible)
        {
            if (panel != null)
                panel.SetActive(visible);
        }

        private void OnDestroy()
        {
            OnContinueRequested = null;
            if (dismissButton != null)
                dismissButton.onClick.RemoveListener(HandleContinuePressed);
        }
    }
}
