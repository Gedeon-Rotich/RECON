using System;
using System.Globalization;
using Unity.Services.Authentication;
using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
    [RequireComponent(typeof(Canvas))]
    public sealed class RECONPlayerProfileHUD : MonoBehaviour
    {
        [SerializeField] private RECONMatchHistoryClient historyClient;
        private GameObject panel;
        private Text identityText, summaryText, statusText;
        private RectTransform historyContent;
        private bool isOpen;

        private void Awake()
        {
            if (historyClient == null) historyClient = GetComponent<RECONMatchHistoryClient>();
            if (historyClient == null) historyClient = gameObject.AddComponent<RECONMatchHistoryClient>();
            Build();
            panel.SetActive(false);
        }

        private void OnEnable()
        {
            if (historyClient != null)
            {
                historyClient.OnHistoryLoaded += OnHistoryLoaded;
                historyClient.OnHistoryError += OnHistoryError;
            }
        }

        private void OnDisable()
        {
            if (historyClient != null)
            {
                historyClient.OnHistoryLoaded -= OnHistoryLoaded;
                historyClient.OnHistoryError -= OnHistoryError;
            }
        }

        public void Toggle() { SetVisible(!isOpen); }

        public void SetVisible(bool visible)
        {
            isOpen = visible;
            if (panel != null) panel.SetActive(visible);
            if (visible) { RefreshIdentity(); LoadHistory(); }
        }

        private void Build()
        {
            RectTransform root = CreateRect("RECON_PlayerProfile", transform);
            root.anchorMin = new Vector2(0.06f, 0.04f);
            root.anchorMax = new Vector2(0.94f, 0.96f);
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
            panel = root.gameObject;
            panel.AddComponent<Image>().color = new Color(0.025f, 0.04f, 0.065f, 0.98f);
            VerticalLayoutGroup layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(22, 22, 18, 18);
            layout.spacing = 8;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            Text title = CreateText(root, "RECON // PLAYER PROFILE", 26, 44);
            title.alignment = TextAnchor.MiddleCenter;
            identityText = CreateText(root, "PLAYER: AUTHENTICATING", 15, 32);
            summaryText = CreateText(root, "MATCH RECORD: --", 16, 76);
            statusText = CreateText(root, "HISTORY: NOT LOADED", 14, 30);
            statusText.color = new Color(0.55f, 0.82f, 1f);

            HorizontalLayoutGroup actions = CreateRow(root, 44);
            CreateButton(actions.transform, "REFRESH HISTORY", LoadHistory);
            CreateButton(actions.transform, "CLOSE PROFILE", () => SetVisible(false));

            GameObject scrollObject = new GameObject("MatchHistoryScroll",
                typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            scrollObject.transform.SetParent(root, false);
            scrollObject.GetComponent<LayoutElement>().flexibleHeight = 1;
            scrollObject.GetComponent<LayoutElement>().minHeight = 160;
            scrollObject.GetComponent<Image>().color = new Color(0.05f, 0.075f, 0.11f, 1f);

            GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scrollObject.transform, false);
            RectTransform viewportRect = viewport.GetComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero; viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero; viewportRect.offsetMax = Vector2.zero;
            viewport.GetComponent<Image>().color = Color.white;
            viewport.GetComponent<Mask>().showMaskGraphic = false;

            GameObject content = new GameObject("Content",
                typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            historyContent = content.GetComponent<RectTransform>();
            historyContent.anchorMin = new Vector2(0f, 1f);
            historyContent.anchorMax = Vector2.one;
            historyContent.pivot = new Vector2(0.5f, 1f);
            historyContent.anchoredPosition = Vector2.zero;
            historyContent.sizeDelta = Vector2.zero;
            VerticalLayoutGroup contentLayout = content.GetComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(12, 12, 12, 12);
            contentLayout.spacing = 8;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scroll = scrollObject.GetComponent<ScrollRect>();
            scroll.viewport = viewportRect; scroll.content = historyContent;
            scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
        }

        private void RefreshIdentity()
        {
            string id = AuthenticationService.Instance != null && AuthenticationService.Instance.IsSignedIn
                ? AuthenticationService.Instance.PlayerId : null;
            identityText.text = string.IsNullOrWhiteSpace(id) ? "PLAYER: NOT SIGNED IN" :
                "PLAYER ID: " + (id.Length > 12 ? id.Substring(0, 12) + "..." : id);
        }

        private async void LoadHistory()
        {
            if (!isOpen || historyClient == null) return;
            if (historyClient.IsLoading) { statusText.text = "HISTORY: REQUEST ALREADY IN PROGRESS"; return; }
            statusText.text = "HISTORY: LOADING...";
            ClearHistoryRows();
            AddHistoryRow("Retrieving your completed matches...");
            try { await historyClient.LoadMyHistoryAsync(); }
            catch (Exception exception) { OnHistoryError(exception.Message); }
        }

        private void OnHistoryLoaded(RECONPlayerMatchHistoryResponse response)
        {
            if (!isOpen || response == null) return;
            ClearHistoryRows();
            int count = response.matches != null ? response.matches.Count : 0;
            int wins = 0, kills = 0, eliminated = 0;
            double damage = 0;
            foreach (RECONPlayerMatchHistoryEntry match in response.matches)
            {
                if (match == null) continue;
                if (match.isWinner) wins++;
                kills += Math.Max(0, match.kills);
                if (match.wasEliminated) eliminated++;
                damage += Math.Max(0, match.damageDealt);
            }
            double winRate = count > 0 ? (double)wins / count * 100.0 : 0;
            summaryText.text = string.Format(CultureInfo.InvariantCulture,
                "MATCHES  {0}     WINS  {1}     WIN RATE  {2:0.0}%\nTOTAL KILLS  {3}     ELIMINATIONS  {4}     DAMAGE DEALT  {5:0}",
                count, wins, winRate, kills, eliminated, damage);
            statusText.text = count == 0 ? "HISTORY: NO COMPLETED MATCHES YET" :
                "HISTORY: " + count + " COMPLETED MATCHES";
            if (count == 0) AddHistoryRow("Your match history will appear here after your first completed match.");
            foreach (RECONPlayerMatchHistoryEntry match in response.matches)
                if (match != null) AddMatchRow(match);
        }

        private void OnHistoryError(string message)
        {
            if (!isOpen) return;
            ClearHistoryRows();
            statusText.text = "HISTORY: UNAVAILABLE";
            AddHistoryRow(string.IsNullOrWhiteSpace(message)
                ? "Could not load match history. Check your connection and try again."
                : "Could not load match history: " + message);
        }

        private void AddMatchRow(RECONPlayerMatchHistoryEntry match)
        {
            string outcome = match.isWinner ? "VICTORY" :
                match.wasEliminated ? "ELIMINATED" : "MATCH COMPLETE";
            string place = match.placement > 0 ? "PLACE #" + match.placement : "PLACE NOT YET CALCULATED";
            string date = "DATE UNAVAILABLE";
            try
            {
                if (match.completedAtUnixSeconds > 0)
                    date = DateTimeOffset.FromUnixTimeSeconds(match.completedAtUnixSeconds)
                        .ToLocalTime().ToString("dd MMM yyyy  HH:mm", CultureInfo.InvariantCulture);
            }
            catch (ArgumentOutOfRangeException) { }
            string details = string.Format(CultureInfo.InvariantCulture,
                "MATCH {0}  •  {1}\n{2}  •  {3}\nKILLS {4}  •  DAMAGE {5:0}  •  SQUAD {6}\nSURVIVORS {7}/{8}  •  {9}",
                match.matchSequence, outcome, place, date, match.kills, match.damageDealt,
                match.squadId, match.alivePlayers, match.participantsAtStart,
                match.wasConnected ? "CONNECTED AT RESULT" : "DISCONNECTED AT RESULT");
            AddHistoryRow(details);
        }

        private void ClearHistoryRows()
        {
            for (int i = historyContent.childCount - 1; i >= 0; i--)
                Destroy(historyContent.GetChild(i).gameObject);
        }

        private void AddHistoryRow(string value)
        {
            RectTransform rect = CreateRect("HistoryEntry", historyContent);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 86;
            rect.gameObject.AddComponent<Image>().color = new Color(0.09f, 0.14f, 0.2f, 1f);
            Text text = CreateText(rect, value, 14, 82);
            text.alignment = TextAnchor.MiddleLeft;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        private static Text CreateText(Transform parent, string value, int size, float height)
        {
            RectTransform rect = CreateRect("Text", parent);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(10, 0); rect.offsetMax = new Vector2(-10, 0);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            Text text = rect.gameObject.AddComponent<Text>();
            text.text = value; text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = size; text.color = Color.white; text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private static HorizontalLayoutGroup CreateRow(Transform parent, float height)
        {
            RectTransform rect = CreateRect("ActionRow", parent);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            HorizontalLayoutGroup row = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 10; row.childControlWidth = true; row.childForceExpandWidth = true;
            row.childControlHeight = true; row.childForceExpandHeight = true;
            return row;
        }

        private static void CreateButton(Transform parent, string label, UnityEngine.Events.UnityAction action)
        {
            GameObject go = new GameObject("Button_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.AddComponent<LayoutElement>().flexibleWidth = 1;
            Image image = go.GetComponent<Image>();
            image.color = new Color(0.12f, 0.28f, 0.42f, 1f);
            Button button = go.GetComponent<Button>();
            button.targetGraphic = image; button.onClick.AddListener(action);
            Text text = CreateText(go.transform, label, 14, 42);
            text.alignment = TextAnchor.MiddleCenter;
        }
    }
}
