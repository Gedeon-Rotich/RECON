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
        [SerializeField] private RECONMultiplayerServicesBridge multiplayerServices;

        private RECONPlayerProfileHUD profileHUD;
        private RECONAccountIdentityHUD accountIdentityHUD;
        private RECONLeaderboardHUD leaderboardHUD;
        private Text titleText;
        private Text statusText;
        private Text partyText;
        private Text operatorText;
        private Text errorText;
        private Text onlineStatusText;
        private Text joinCodeText;
        private InputField joinCodeInput;
        private string onlineStatusMessage = "Waiting for Unity services...";
        private Dropdown modeDropdown;
        private Dropdown squadDropdown;
        private Dropdown kickMemberDropdown;
        private Button kickMemberButton;
        private Button readyButton;
        private Button findMatchButton;
        private Button cancelButton;
        private Button placementConsentButton;
        private Button reconnectPartyButton;
        private Text placementConsentText;
        private int selectedOperatorIndex = -1;
        private bool built;

        private void Awake()
        {
            if (lobbyManager == null)
                lobbyManager = FindFirstObjectByType<RECONLobbyManager>();
            if (characterSelectionManager == null)
                characterSelectionManager = FindFirstObjectByType<CharacterSelectionManager>();
            if (multiplayerServices == null)
                multiplayerServices = FindFirstObjectByType<RECONMultiplayerServicesBridge>();
            profileHUD = GetComponent<RECONPlayerProfileHUD>();
            if (profileHUD == null)
                profileHUD = gameObject.AddComponent<RECONPlayerProfileHUD>();
            accountIdentityHUD = GetComponent<RECONAccountIdentityHUD>();
            if (accountIdentityHUD == null)
                accountIdentityHUD = gameObject.AddComponent<RECONAccountIdentityHUD>();
            leaderboardHUD = GetComponent<RECONLeaderboardHUD>();
            if (leaderboardHUD == null)
                leaderboardHUD = gameObject.AddComponent<RECONLeaderboardHUD>();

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
            if (multiplayerServices != null)
            {
                multiplayerServices.OnStatusChanged += OnOnlineStatusChanged;
                multiplayerServices.OnJoinCodeAvailable += OnJoinCodeAvailable;
                multiplayerServices.OnPartyRosterChanged += OnPartyRosterChanged;
                multiplayerServices.OnPartySettingsChanged += OnPartySettingsChanged;
            }
        }

        private void Unsubscribe()
        {
            if (lobbyManager == null)
                return;
            lobbyManager.OnPartyChanged -= Refresh;
            lobbyManager.OnLobbyStateChanged -= OnStateChanged;
            if (multiplayerServices != null)
            {
                multiplayerServices.OnStatusChanged -= OnOnlineStatusChanged;
                multiplayerServices.OnJoinCodeAvailable -= OnJoinCodeAvailable;
                multiplayerServices.OnPartyRosterChanged -= OnPartyRosterChanged;
                multiplayerServices.OnPartySettingsChanged -= OnPartySettingsChanged;
            }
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
            HorizontalLayoutGroup profileRow = CreateRow(root, 48);
            CreateButton(profileRow.transform, "PLAYER PROFILE / MEDALS / ARMORY", OnOpenPlayerProfile);
            CreateButton(profileRow.transform, "ACCOUNT / CALLSIGN", OnOpenAccountIdentity);
            CreateButton(profileRow.transform, "SEASON LEADERBOARDS", OnOpenLeaderboards);
            statusText = CreateText(root, "STATE: MAIN MENU", 19, 38);
            partyText = CreateText(root, "SQUAD", 22, 180);
            operatorText = CreateText(root, "OPERATOR: NONE", 20, 38);
            errorText = CreateText(root, string.Empty, 16, 36);
            errorText.color = new Color(1f, 0.45f, 0.35f);

            CreateText(root, "ONLINE PARTY", 20, 34);
            onlineStatusText = CreateText(root, "ONLINE: SERVICES STARTING", 14, 32);
            joinCodeText = CreateText(root, "INVITE CODE: --", 18, 34);
            HorizontalLayoutGroup onlineActionRow = CreateRow(root, 52);
            CreateButton(onlineActionRow.transform, "CREATE ONLINE PARTY", OnCreateOnlineParty);
            CreateButton(onlineActionRow.transform, "COPY INVITE CODE", OnCopyInviteCode);
            CreateButton(onlineActionRow.transform, "LEAVE ONLINE PARTY", OnLeaveOnlineParty);
            HorizontalLayoutGroup reconnectRow = CreateRow(root, 48);
            reconnectPartyButton = CreateButton(
                reconnectRow.transform, "RECONNECT SAVED PARTY", OnReconnectParty);

            HorizontalLayoutGroup joinRow = CreateRow(root, 52);
            joinCodeInput = CreateInputField(joinRow.transform, "Enter invite code");
            CreateButton(joinRow.transform, "JOIN BY CODE", OnJoinOnlineParty);

            CreateText(root, "PARTY INVITATIONS", 16, 28);
            CreateText(root, "Share the invite code above. Friends can enter it using JOIN BY CODE.", 14, 32);
            CreateText(root, "HOST CONTROLS", 16, 28);
            HorizontalLayoutGroup moderationRow = CreateRow(root, 50);
            kickMemberDropdown = CreateDropdown(moderationRow.transform, new string[] { "No members to remove" });
            kickMemberButton = CreateButton(moderationRow.transform, "REMOVE MEMBER", OnKickMember);

            CreateText(root, "GAME MODE", 16, 28);
            modeDropdown = CreateDropdown(root, new string[] { "Battle Royale", "Team Deathmatch" });
            modeDropdown.onValueChanged.AddListener(OnModeChanged);

            CreateText(root, "BATTLE ROYALE SQUAD SIZE", 16, 28);
            squadDropdown = CreateDropdown(root, new string[] { "Solo", "Duo", "Squad (4)" });
            squadDropdown.onValueChanged.AddListener(OnSquadSizeChanged);

            HorizontalLayoutGroup operatorRow = CreateRow(root, 54);
            CreateButton(operatorRow.transform, "PREVIOUS OPERATOR", OnPreviousOperator);
            CreateButton(operatorRow.transform, "NEXT OPERATOR", OnNextOperator);

            placementConsentText = CreateText(root,
                "SERVER PLACEMENT PRIVACY: Your public IP can be shared with RECON matchmaking and its hosting provider to choose a suitable server. It is not displayed to squad members. You can withdraw consent at any time; matchmaking requires every player to opt in.",
                14, 76);
            placementConsentButton = CreateButton(root, "ALLOW SERVER PLACEMENT", OnTogglePlacementConsent);

            HorizontalLayoutGroup actionRow = CreateRow(root, 58);
            readyButton = CreateButton(actionRow.transform, "READY UP", OnReady);
            findMatchButton = CreateButton(actionRow.transform, "FIND MATCH", OnFindMatch);
            cancelButton = CreateButton(actionRow.transform, "CANCEL SEARCH", OnCancelSearch);

            CreateText(root, "ONLINE: roster, readiness, operator picks and host queue settings sync through Unity sessions. Matchmaking remains prototype-only.", 14, 48);
        }

        /// <summary>Shows the lobby HUD and refreshes its state after a match return.</summary>
        public void ShowAfterMatchReturn()
        {
            Canvas canvas = GetComponent<Canvas>();
            if (canvas != null)
                canvas.enabled = true;
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
            Refresh();
        }

        public void SetLobbyVisible(bool visible)
        {
            Canvas canvas = GetComponent<Canvas>();
            if (canvas != null)
                canvas.enabled = visible;
            else
                gameObject.SetActive(visible);
        }

        private void Refresh()
        {
            if (!built || lobbyManager == null)
                return;

            statusText.text = "STATE: " + lobbyManager.State.ToString().ToUpperInvariant();
            if (multiplayerServices != null)
            {
                if (string.IsNullOrEmpty(onlineStatusMessage))
                    onlineStatusMessage = multiplayerServices.IsServicesReady ? "Services ready." : "Not connected.";
                onlineStatusText.text = "ONLINE: " + onlineStatusMessage;
                joinCodeText.text = string.IsNullOrEmpty(multiplayerServices.CurrentJoinCode)
                    ? "INVITE CODE: --"
                    : "INVITE CODE: " + multiplayerServices.CurrentJoinCode;
            }
            else
            {
                onlineStatusText.text = "ONLINE: SERVICES BRIDGE MISSING";
                joinCodeText.text = "INVITE CODE: --";
            }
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
                string returnState = member.HasReturnedFromMatch ? "  RETURNED" : "  MATCH/NOT RETURNED";
                string operatorName = characterSelectionManager != null && member.SelectedOperatorIndex >= 0
                    ? characterSelectionManager.GetOperatorName(member.SelectedOperatorIndex)
                    : string.Empty;
                string op = member.SelectedOperatorIndex >= 0
                    ? "  OPERATOR " + (string.IsNullOrWhiteSpace(operatorName)
                        ? member.SelectedOperatorIndex.ToString() : operatorName)
                    : "  NO OPERATOR";
                party.AppendLine("SLOT " + member.SquadSlot + "   " +
                    member.DisplayName + leader + "   " + ready + returnState + op);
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
                lobbyManager.IsPartyLeader && lobbyManager.AreAllPartyMembersReady;
            cancelButton.interactable = lobbyManager.State == RECONLobbyState.Searching;
            bool hasOnlineParty = multiplayerServices != null && multiplayerServices.HasPartySession;
            if (reconnectPartyButton != null)
                reconnectPartyButton.interactable = multiplayerServices != null &&
                    (hasOnlineParty || multiplayerServices.HasSavedPartySession) && !multiplayerServices.IsBusy;
            if (reconnectPartyButton != null)
                reconnectPartyButton.GetComponentInChildren<Text>().text = hasOnlineParty
                    ? "RECONNECT PARTY" : "RECONNECT SAVED PARTY";
            bool placementConsented = hasOnlineParty && multiplayerServices.HasLocalPlacementConsent;
            placementConsentButton.interactable = hasOnlineParty && !multiplayerServices.IsBusy;
            placementConsentButton.GetComponentInChildren<Text>().text = placementConsented
                ? "WITHDRAW PLACEMENT CONSENT" : "ALLOW SERVER PLACEMENT";
            placementConsentText.text = hasOnlineParty
                ? (placementConsented
                    ? "SERVER PLACEMENT PRIVACY: Enabled for this party session. Your IP is stored as private player data, not shown to squad members."
                    : "SERVER PLACEMENT PRIVACY: Not enabled. Matchmaking will require your explicit opt-in.")
                : "SERVER PLACEMENT PRIVACY: Join an online party before choosing. Your public IP is used only for server placement and is not displayed to squad members.";

            RefreshKickMemberOptions();
            bool canModerateOnlineParty = multiplayerServices != null && multiplayerServices.HasPartySession && multiplayerServices.IsCurrentPlayerSessionHost;
            bool hasKickTargets = kickMemberDropdown.options.Count > 0 && !kickMemberDropdown.options[0].text.StartsWith("No members");
            kickMemberDropdown.interactable = canModerateOnlineParty && hasKickTargets;
            kickMemberButton.interactable = canModerateOnlineParty && hasKickTargets;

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


        private void OnOpenPlayerProfile()
        {
            if (profileHUD != null)
            {
                if (leaderboardHUD != null) leaderboardHUD.SetVisible(false);
                if (accountIdentityHUD != null) accountIdentityHUD.SetVisible(false);
                profileHUD.Toggle();
            }
        }

        private void OnOpenAccountIdentity()
        {
            if (profileHUD != null) profileHUD.SetVisible(false);
            if (leaderboardHUD != null) leaderboardHUD.SetVisible(false);
            if (accountIdentityHUD != null) accountIdentityHUD.Toggle();
        }

        private void OnOpenLeaderboards()
        {
            if (leaderboardHUD != null)
            {
                if (profileHUD != null) profileHUD.SetVisible(false);
                if (accountIdentityHUD != null) accountIdentityHUD.SetVisible(false);
                leaderboardHUD.Toggle();
            }
        }

        private async void OnCreateOnlineParty()
        {
            if (multiplayerServices == null)
            {
                OnOnlineStatusChanged("Online services bridge is missing. Recreate the lobby using RECON > Lobby > Create Lobby UI.");
                return;
            }
            await multiplayerServices.CreatePartySessionAsync();
            Refresh();
        }

        private async void OnJoinOnlineParty()
        {
            if (multiplayerServices == null)
            {
                OnOnlineStatusChanged("Online services bridge is missing.");
                return;
            }
            string code = joinCodeInput != null ? joinCodeInput.text : string.Empty;
            await multiplayerServices.JoinPartyByCodeAsync(code);
            Refresh();
        }

        private async void OnLeaveOnlineParty()
        {
            if (multiplayerServices == null)
                return;
            await multiplayerServices.LeavePartySessionAsync();
            Refresh();
        }

        private void RefreshKickMemberOptions()
        {
            if (kickMemberDropdown == null) return;
            kickMemberDropdown.ClearOptions();
            System.Collections.Generic.List<string> labels = new System.Collections.Generic.List<string>();
            if (multiplayerServices != null && multiplayerServices.HasPartySession && multiplayerServices.IsCurrentPlayerSessionHost && lobbyManager != null)
            {
                foreach (RECONLobbyPlayer member in lobbyManager.PartyMembers)
                {
                    if (member == null || member.PlayerId == lobbyManager.LocalPlayerId) continue;
                    string suffix = member.PlayerId.Substring(0, Mathf.Min(6, member.PlayerId.Length));
                    labels.Add(member.DisplayName + "  [" + suffix + "]");
                }
            }
            if (labels.Count == 0) labels.Add("No members to remove");
            kickMemberDropdown.AddOptions(labels);
            kickMemberDropdown.SetValueWithoutNotify(0);
        }

        private async void OnKickMember()
        {
            if (multiplayerServices == null || lobbyManager == null || !multiplayerServices.IsCurrentPlayerSessionHost)
            {
                OnOnlineStatusChanged("Only the current online party host can remove members.");
                return;
            }
            int selectedIndex = kickMemberDropdown != null ? kickMemberDropdown.value : -1;
            int optionIndex = 0;
            foreach (RECONLobbyPlayer member in lobbyManager.PartyMembers)
            {
                if (member == null || member.PlayerId == lobbyManager.LocalPlayerId) continue;
                if (optionIndex == selectedIndex)
                {
                    await multiplayerServices.RemovePartyMemberAsync(member.PlayerId);
                    Refresh();
                    return;
                }
                optionIndex++;
            }
            OnOnlineStatusChanged("Select a valid party member first.");
        }

        private void OnCopyInviteCode()
        {
            if (multiplayerServices == null ||
                string.IsNullOrEmpty(multiplayerServices.CurrentJoinCode))
            {
                OnOnlineStatusChanged("There is no invite code to copy yet.");
                return;
            }
            GUIUtility.systemCopyBuffer = multiplayerServices.CurrentJoinCode;
            OnOnlineStatusChanged("Party invite code copied to clipboard.");
        }

        private void OnOnlineStatusChanged(string message)
        {
            onlineStatusMessage = message;
            if (onlineStatusText != null)
                onlineStatusText.text = "ONLINE: " + message;
            Refresh();
        }

        private async void OnReconnectParty()
        {
            if (multiplayerServices == null)
                return;
            await multiplayerServices.TryReconnectPartyAsync();
            Refresh();
        }


        private void OnPartyRosterChanged(
            System.Collections.Generic.IReadOnlyList<RECONOnlinePartyMember> members,
            string sessionHostId,
            string authenticatedLocalPlayerId,
            string sessionId)
        {
            if (lobbyManager != null)
            {
                lobbyManager.ApplyOnlinePartyRoster(
                    members, sessionHostId, authenticatedLocalPlayerId, sessionId);
            }
            Refresh();
        }

        private void OnPartySettingsChanged(int gameMode, int squadSize)
        {
            if (lobbyManager != null)
                lobbyManager.ApplyOnlinePartySettings(gameMode, squadSize);
            Refresh();
        }

        private void OnJoinCodeAvailable(string code)
        {
            if (joinCodeText != null)
                joinCodeText.text = string.IsNullOrEmpty(code)
                    ? "INVITE CODE: --" : "INVITE CODE: " + code;
            Refresh();
        }

        private static InputField CreateInputField(Transform parent, string placeholder)
        {
            GameObject go = new GameObject("InviteCodeInput",
                typeof(RectTransform), typeof(Image), typeof(InputField));
            go.transform.SetParent(parent, false);
            LayoutElement element = go.AddComponent<LayoutElement>();
            element.flexibleWidth = 2f;
            element.preferredHeight = 48f;
            Image background = go.GetComponent<Image>();
            background.color = new Color(0.12f, 0.17f, 0.24f, 1f);

            Text valueText = CreateText(go.transform, "CODE", 18, 42);
            valueText.alignment = TextAnchor.MiddleLeft;
            valueText.color = Color.white;

            Text placeholderText = CreateText(go.transform, placeholder, 16, 42);
            placeholderText.alignment = TextAnchor.MiddleLeft;
            placeholderText.color = new Color(0.65f, 0.7f, 0.76f, 0.8f);

            InputField input = go.GetComponent<InputField>();
            input.textComponent = valueText;
            input.placeholder = placeholderText;
            input.characterLimit = 32;
            input.contentType = InputField.ContentType.Alphanumeric;
            input.lineType = InputField.LineType.SingleLine;
            return input;
        }

        private async void OnReady()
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
            {
                bool nextReady = !local.IsReady;
                if (multiplayerServices != null && multiplayerServices.HasPartySession)
                    await multiplayerServices.SetLocalReadyAsync(nextReady);
                else
                    lobbyManager.SetReady(local.PlayerId, nextReady);
            }
            Refresh();
        }

        private async void OnTogglePlacementConsent()
        {
            if (multiplayerServices == null || !multiplayerServices.HasPartySession)
            {
                OnOnlineStatusChanged("Join an online party before changing placement privacy.");
                return;
            }

            bool enable = !multiplayerServices.HasLocalPlacementConsent;
            bool saved = await multiplayerServices.SetLocalPlacementConsentAsync(enable);
            OnOnlineStatusChanged(saved
                ? (enable ? "Placement sharing enabled." : "Placement sharing withdrawn.")
                : "Placement privacy setting could not be updated.");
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

        private async void OnModeChanged(int index)
        {
            if (lobbyManager == null || !lobbyManager.IsPartyLeader)
                return;
            GameMode mode = index == 0 ? GameMode.BattleRoyale : GameMode.TeamDeathmatch;
            if (multiplayerServices != null && multiplayerServices.HasPartySession)
            {
                if (!multiplayerServices.IsCurrentPlayerSessionHost)
                {
                    OnOnlineStatusChanged("Only the online party host can change game mode.");
                    Refresh();
                    return;
                }
                int squadSize = mode == GameMode.TeamDeathmatch ? 4 : (int)lobbyManager.SelectedSquadSize;
                await multiplayerServices.SetPartySettingsAsync((int)mode, squadSize);
            }
            else
            {
                lobbyManager.SetGameMode(mode);
            }
            Refresh();
        }

        private async void OnSquadSizeChanged(int index)
        {
            if (lobbyManager == null || !lobbyManager.IsPartyLeader)
                return;
            RECONSquadSize size = index == 0 ? RECONSquadSize.Solo :
                index == 1 ? RECONSquadSize.Duo : RECONSquadSize.Squad;
            if (multiplayerServices != null && multiplayerServices.HasPartySession)
            {
                if (!multiplayerServices.IsCurrentPlayerSessionHost)
                {
                    OnOnlineStatusChanged("Only the online party host can change squad size.");
                    Refresh();
                    return;
                }
                await multiplayerServices.SetPartySettingsAsync(
                    (int)lobbyManager.SelectedGameMode, (int)size);
            }
            else
            {
                lobbyManager.SetSquadSize(size);
            }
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

        private async void SelectOperator(int direction)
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

                if (multiplayerServices != null && multiplayerServices.HasPartySession)
                {
                    bool saved = await multiplayerServices.SetLocalOperatorAsync(candidate);
                    if (!saved)
                        OnOnlineStatusChanged("Operator selection could not be synchronized.");
                    else
                        selectedOperatorIndex = candidate;
                }
                else if (lobbyManager.SetSelectedOperator(lobbyManager.LocalPlayerId, candidate))
                {
                    selectedOperatorIndex = candidate;
                }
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