using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
    /// <summary>
    /// Runtime-built lobby interface for the local lobby prototype.
    /// Requires a Canvas and an EventSystem in the scene.
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class RECONLobbyHUD : MonoBehaviour
    {
        [SerializeField] private RECONLobbyManager lobbyManager;
        [SerializeField] private CharacterSelectionManager characterSelectionManager;

        private Text titleText;
        private Text statusText;
        private Text partyText;
        private Text operatorText;
        private Text errorText;
        private Dropdown modeDropdown;
        private Dropdown squadDropdown;
        private Button readyButton;
        private Button findMatchButton;
        private Button cancelButton;
        private int selectedOperatorIndex = -1;
        private bool built;

        private void Awake()
        {
            if (lobbyManager == null)
                lobbyManager = FindFirstObjectByType<RECONLobbyManager>();
            if (characterSelectionManager == null)
                characterSelectionManager = FindFirstObjectByType<CharacterSelectionManager>();

            if (lobbyManager != null && characterSelectionManager != null)
                lobbyManager.SetCharacterSelectionManager(characterSelectionManager);

            BuildInterface();
            Refresh();
        }

        private void OnEnable()
        {
            Subscribe();
            Refresh();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Subscribe()
        {
            if (lobbyManager == null)
                return;
            lobbyManager.OnPartyChanged += Refresh;
            lobbyManager.OnLobbyStateChanged += OnStateChanged;
        }

        private void Unsubscribe()
        {
            if (lobbyManager == null)
                return;
            lobbyManager.OnPartyChanged -= Refresh;
            lobbyManager.OnLobbyStateChanged -= OnStateChanged;
        }

        private void OnStateChanged(RECONLobbyState state)
        {
            Refresh();
        }

        private void BuildInterface()
        {
            if (built)
                return;
            built = true;

            RectTransform root = CreateRect("LobbyPanel", transform);
            root.anchorMin = new Vector2(0.08f, 0.06f);
            root.anchorMax = new Vector2(0.92f, 0.94f);
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;

            Image panel = root.gameObject.AddComponent<Image>();
            panel.color = new Color(0.035f, 0.055f, 0.085f, 0.96f);

            VerticalLayoutGroup layout = root.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(28, 28, 24, 24);
            layout.spacing = 12;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            titleText = CreateText(root, "RECON // DEPLOYMENT LOBBY", 32, 64);
            statusText = CreateText(root, "STATE: MAIN MENU", 19, 38);
            partyText = CreateText(root, "SQUAD", 22, 180);
            operatorText = CreateText(root, "OPERATOR: NONE", 20, 38);
            errorText = CreateText(root, string.Empty, 16, 36);
            errorText.color = new Color(1f, 0.45f, 0.35f);

            CreateText(root, "GAME MODE", 16, 28);
            modeDropdown = CreateDropdown(root, new string[] { "Battle Royale", "Team Deathmatch" });
            modeDropdown.onValueChanged.AddListener(OnModeChanged);

            CreateText(root, "BATTLE ROYALE SQUAD SIZE", 16, 28);
            squadDropdown = CreateDropdown(root, new string[] { "Solo", "Duo", "Squad (4)" });
            squadDropdown.onValueChanged.AddListener(OnSquadSizeChanged);

            HorizontalLayoutGroup operatorRow = CreateRow(root, 54);
            CreateButton(operatorRow.transform, "PREVIOUS OPERATOR", OnPreviousOperator);
            CreateButton(operatorRow.transform, "NEXT OPERATOR", OnNextOperator);

            HorizontalLayoutGroup actionRow = CreateRow(root, 58);
            readyButton = CreateButton(actionRow.transform, "READY UP", OnReady);
            findMatchButton = CreateButton(actionRow.transform, "FIND MATCH", OnFindMatch);
            cancelButton = CreateButton(actionRow.transform, "CANCEL SEARCH", OnCancelSearch);

            CreateText(root, "Party leader controls mode, squad size and matchmaking. All members must be ready.", 14, 42);
        }

        private void Refresh()
        {
            if (!built || lobbyManager == null)
                return;

            statusText.text = "STATE: " + lobbyManager.State.ToString().ToUpperInvariant();
            StringBuilder party = new StringBuilder();
            party.AppendLine("YOUR SQUAD  " + lobbyManager.PartyCount + "/" + lobbyManager.CurrentSquadCapacity);

            for (int i = 0; i < lobbyManager.CurrentSquadCapacity; i++)
            {
                RECONLobbyPlayer member = i < lobbyManager.PartyMembers.Count
                    ? lobbyManager.PartyMembers[i] : null;

                if (member == null)
                {
                    party.AppendLine("SLOT " + (i + 1) + "   [ EMPTY ]");
                    continue;
                }

                string leader = member.IsPartyLeader ? "  ★ LEADER" : string.Empty;
                string ready = member.IsReady ? "READY" : "NOT READY";
                string op = member.SelectedOperatorIndex >= 0
                    ? "  OPERATOR " + member.SelectedOperatorIndex : "  NO OPERATOR";
                party.AppendLine("SLOT " + member.SquadSlot + "   " +
                    member.DisplayName + leader + "   " + ready + op);
            }

            partyText.text = party.ToString();
            errorText.text = lobbyManager.LastError;
            modeDropdown.SetValueWithoutNotify((int)lobbyManager.SelectedGameMode);
            squadDropdown.SetValueWithoutNotify(SquadDropdownIndex(lobbyManager.SelectedSquadSize));

            RECONLobbyPlayer local = lobbyManager.GetPlayer(lobbyManager.LocalPlayerId);
            bool localReady = local != null && local.IsReady;
            readyButton.GetComponentInChildren<Text>().text = local == null
                ? "CREATE PARTY" : localReady ? "NOT READY" : "READY UP";
            readyButton.interactable = lobbyManager.State == RECONLobbyState.MainMenu ||
                (lobbyManager.State == RECONLobbyState.InParty && local != null);
            findMatchButton.interactable = lobbyManager.State == RECONLobbyState.InParty &&
                lobbyManager.IsPartyLeader && lobbyManager.PartyCount > 0;
            cancelButton.interactable = lobbyManager.State == RECONLobbyState.Searching;

            bool leader = lobbyManager.IsPartyLeader;
            modeDropdown.interactable = leader && lobbyManager.State == RECONLobbyState.InParty;
            squadDropdown.interactable = leader && lobbyManager.State == RECONLobbyState.InParty &&
                lobbyManager.SelectedGameMode == GameMode.BattleRoyale;

            if (characterSelectionManager != null)
            {
                selectedOperatorIndex = characterSelectionManager.SelectedIndex;
                string name = selectedOperatorIndex >= 0
                    ? characterSelectionManager.GetOperatorName(selectedOperatorIndex) : "NONE";
                operatorText.text = "OPERATOR: " + name.ToUpperInvariant();
            }
        }

        private void OnReady()
        {
            if (lobbyManager == null)
                return;
            RECONLobbyPlayer local = lobbyManager.GetPlayer(lobbyManager.LocalPlayerId);
            if (local == null)
            {
                lobbyManager.CreateParty();
                local = lobbyManager.GetPlayer(lobbyManager.LocalPlayerId);
            }
            if (local != null)
                lobbyManager.SetReady(local.PlayerId, !local.IsReady);
            Refresh();
        }

        private void OnFindMatch()
        {
            if (lobbyManager != null)
                lobbyManager.RequestMatchmaking();
            Refresh();
        }

        private void OnCancelSearch()
        {
            if (lobbyManager != null)
                lobbyManager.CancelMatchmaking();
            Refresh();
        }

        private void OnModeChanged(int index)
        {
            if (lobbyManager == null || !lobbyManager.IsPartyLeader)
                return;
            lobbyManager.SetGameMode(index == 0 ? GameMode.BattleRoyale : GameMode.TeamDeathmatch);
            Refresh();
        }

        private void OnSquadSizeChanged(int index)
        {
            if (lobbyManager == null || !lobbyManager.IsPartyLeader)
                return;
            RECONSquadSize size = index == 0 ? RECONSquadSize.Solo :
                index == 1 ? RECONSquadSize.Duo : RECONSquadSize.Squad;
            lobbyManager.SetSquadSize(size);
            Refresh();
        }

        private void OnPreviousOperator()
        {
            SelectOperator(-1);
        }

        private void OnNextOperator()
        {
            SelectOperator(1);
        }

        private void SelectOperator(int direction)
        {
            if (lobbyManager == null || characterSelectionManager == null ||
                lobbyManager.State != RECONLobbyState.InParty ||
                characterSelectionManager.OperatorCount == 0)
                return;

            int count = characterSelectionManager.OperatorCount;
            int start = characterSelectionManager.SelectedIndex;
            for (int step = 1; step <= count; step++)
            {
                int candidate = (start + direction * step) % count;
                if (candidate < 0)
                    candidate += count;
                if (!characterSelectionManager.CanSelectOperator(candidate))
                    continue;

                if (lobbyManager.SetSelectedOperator(lobbyManager.LocalPlayerId, candidate))
                    selectedOperatorIndex = candidate;
                break;
            }
            Refresh();
        }

        private static int SquadDropdownIndex(RECONSquadSize size)
        {
            return size == RECONSquadSize.Solo ? 0 :
                size == RECONSquadSize.Duo ? 1 : 2;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        private static Text CreateText(Transform parent, string value, int fontSize, float height)
        {
            RectTransform rect = CreateRect("Text_" + value, parent);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            LayoutElement element = rect.gameObject.AddComponent<LayoutElement>();
            element.preferredHeight = height;
            Text text = rect.gameObject.AddComponent<Text>();
            text.text = value;
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = fontSize;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private static Dropdown CreateDropdown(Transform parent, string[] options)
        {
            GameObject go = new GameObject("Dropdown", typeof(RectTransform), typeof(Image), typeof(Dropdown));
            go.transform.SetParent(parent, false);
            LayoutElement element = go.AddComponent<LayoutElement>();
            element.preferredHeight = 48;

            Image background = go.GetComponent<Image>();
            background.color = new Color(0.12f, 0.17f, 0.24f, 1f);

            Dropdown dropdown = go.GetComponent<Dropdown>();
            Text caption = CreateText(go.transform, "Dropdown Caption", 18, 42);
            dropdown.captionText = caption;
            dropdown.options.Clear();
            foreach (string option in options)
                dropdown.options.Add(new Dropdown.OptionData(option));

            GameObject template = new GameObject("Template",
                typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            template.transform.SetParent(go.transform, false);
            RectTransform templateRect = template.GetComponent<RectTransform>();
            templateRect.anchorMin = new Vector2(0f, 0f);
            templateRect.anchorMax = new Vector2(1f, 0f);
            templateRect.pivot = new Vector2(0.5f, 1f);
            templateRect.anchoredPosition = Vector2.zero;
            templateRect.sizeDelta = new Vector2(0f, 150f);
            Image templateImage = template.GetComponent<Image>();
            templateImage.color = new Color(0.08f, 0.12f, 0.18f, 1f);

            GameObject viewport = new GameObject("Viewport",
                typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(template.transform, false);
            RectTransform viewportRect = viewport.GetComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;
            viewport.GetComponent<Image>().color = Color.white;
            viewport.GetComponent<Mask>().showMaskGraphic = false;

            GameObject content = new GameObject("Content",
                typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            RectTransform contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = Vector2.one;
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = Vector2.zero;
            VerticalLayoutGroup contentLayout = content.GetComponent<VerticalLayoutGroup>();
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit =
                ContentSizeFitter.FitMode.PreferredSize;

            GameObject item = new GameObject("Item", typeof(RectTransform),
                typeof(Image), typeof(Toggle), typeof(LayoutElement));
            item.transform.SetParent(content.transform, false);
            item.GetComponent<LayoutElement>().preferredHeight = 40f;
            Image itemImage = item.GetComponent<Image>();
            itemImage.color = new Color(0.15f, 0.22f, 0.3f, 1f);
            Toggle toggle = item.GetComponent<Toggle>();
            toggle.targetGraphic = itemImage;

            Text itemText = CreateText(item.transform, "Option", 16, 36);
            itemText.gameObject.name = "Item Label";
            itemText.alignment = TextAnchor.MiddleLeft;

            ScrollRect scroll = template.GetComponent<ScrollRect>();
            scroll.viewport = viewportRect;
            scroll.content = contentRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            dropdown.template = templateRect;
            dropdown.itemText = itemText;
            dropdown.itemImage = null;
            dropdown.value = 0;
            template.SetActive(false);
            return dropdown;
        }

        private static HorizontalLayoutGroup CreateRow(Transform parent, float height)
        {
            RectTransform rect = CreateRect("ActionRow", parent);
            LayoutElement element = rect.gameObject.AddComponent<LayoutElement>();
            element.preferredHeight = height;
            HorizontalLayoutGroup row = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 10;
            row.childControlWidth = true;
            row.childForceExpandWidth = true;
            row.childControlHeight = true;
            row.childForceExpandHeight = true;
            return row;
        }

        private static Button CreateButton(Transform parent, string label, UnityEngine.Events.UnityAction action)
        {
            GameObject go = new GameObject("Button_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            LayoutElement element = go.AddComponent<LayoutElement>();
            element.flexibleWidth = 1;
            Image image = go.GetComponent<Image>();
            image.color = new Color(0.12f, 0.28f, 0.42f, 1f);
            Button button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            Text text = CreateText(go.transform, label, 16, 48);
            text.alignment = TextAnchor.MiddleCenter;
            return button;
        }
    }
}