using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RECON
{
    /// <summary>
    /// Full-screen recovery overlay for an already-established Netcode match.
    /// It is presentation-only: the server remains authoritative for recovery.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONMatchReconnectHUD : MonoBehaviour
    {
        [Header("Optional references")]
        [SerializeField] private RECONMatchConnectionManager connectionManager;
        [SerializeField] private RECONMatchmakingClient matchmakingClient;
        [SerializeField] private RECONPostMatchReturnCoordinator returnCoordinator;

        private Canvas overlayCanvas;
        private GameObject overlayRoot;
        private Text titleText;
        private Text statusText;
        private Text attemptsText;
        private Text detailText;
        private Button returnButton;
        private Button retryButton;
        private bool isSubscribed;
        private bool isStartupRecoveryOverlay;

        public event Action OnReturnToPartyRequested;

        private void Awake()
        {
            if (connectionManager == null)
                connectionManager = FindFirstObjectByType<RECONMatchConnectionManager>();
            if (matchmakingClient == null)
                matchmakingClient = FindFirstObjectByType<RECONMatchmakingClient>();
            if (returnCoordinator == null)
                returnCoordinator = FindFirstObjectByType<RECONPostMatchReturnCoordinator>();

            BuildOverlay();
            EnsureEventSystem();
            SetVisible(false);
        }

        private void Update()
        {
            // Party-session restoration may finish after the recovery lookup fails.
            // Keep the return action synchronized with the live party membership.
            if (isStartupRecoveryOverlay && matchmakingClient != null &&
                matchmakingClient.IsRecoveringSavedActiveMatch &&
                matchmakingClient.State == RECONMatchmakingClientState.Failed &&
                returnButton != null && returnCoordinator != null)
            {
                bool canReturn = returnCoordinator.CanReturnToParty;
                if (returnButton.gameObject.activeSelf != canReturn)
                    returnButton.gameObject.SetActive(canReturn);
            }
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
            if (isSubscribed || connectionManager == null)
                return;

            connectionManager.OnStateChanged += HandleStateChanged;
            connectionManager.OnReconnectAttemptStarted += HandleAttemptStarted;
            connectionManager.OnReconnectExhausted += HandleReconnectExhausted;
            if (matchmakingClient != null)
                matchmakingClient.OnStateChanged += HandleMatchmakingStateChanged;
            if (returnCoordinator != null)
            {
                returnCoordinator.OnReturnFailed += HandleReturnFailed;
                returnCoordinator.OnReturnToPartyPrepared += HandleReturnPrepared;
            }
            isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!isSubscribed || connectionManager == null)
                return;

            connectionManager.OnStateChanged -= HandleStateChanged;
            connectionManager.OnReconnectAttemptStarted -= HandleAttemptStarted;
            connectionManager.OnReconnectExhausted -= HandleReconnectExhausted;
            if (matchmakingClient != null)
                matchmakingClient.OnStateChanged -= HandleMatchmakingStateChanged;
            if (returnCoordinator != null)
            {
                returnCoordinator.OnReturnFailed -= HandleReturnFailed;
                returnCoordinator.OnReturnToPartyPrepared -= HandleReturnPrepared;
            }
            isSubscribed = false;
        }

        private void HandleMatchmakingStateChanged(RECONMatchmakingClientState state, string message)
        {
            if (matchmakingClient != null && matchmakingClient.IsRecoveringSavedActiveMatch)
            {
                if (statusText != null) statusText.text = string.IsNullOrWhiteSpace(message) ? "Checking your previous match..." : message;
                Refresh();
            }
        }

        private void HandleStateChanged(RECONServerConnectionState state, string message)
        {
            if (statusText != null)
                statusText.text = string.IsNullOrWhiteSpace(message) ? GetDefaultMessage(state) : message;
            Refresh();
        }

        private void HandleAttemptStarted(int attempt)
        {
            if (attemptsText != null)
                attemptsText.text = "RECOVERY ATTEMPT " + attempt + " / 2";
            if (detailText != null)
                detailText.text = "Rejoining the same match. Your saved player state remains server-controlled.";
            SetVisible(true);
        }

        private void HandleReconnectExhausted()
        {
            if (statusText != null)
                statusText.text = "RECONNECTION FAILED";
            if (detailText != null)
                detailText.text = "The server's recovery window or retry limit may have expired. Return to your party.";
            Refresh();
        }

        private void HandleReturnFailed(string message)
        {
            SetVisible(true);
            if (statusText != null)
                statusText.text = "COULD NOT RETURN TO PARTY";
            if (detailText != null)
                detailText.text = message;
            if (returnButton != null)
                returnButton.gameObject.SetActive(true);
        }

        private void HandleReturnPrepared()
        {
            SetVisible(false);
        }

        public void HideOverlay()
        {
            SetVisible(false);
        }

        private void Refresh()
        {
            if (overlayRoot == null || connectionManager == null)
            {
                SetVisible(false);
                return;
            }

            bool startupRecovery = matchmakingClient != null && matchmakingClient.IsRecoveringSavedActiveMatch;
            if (startupRecovery && matchmakingClient.State == RECONMatchmakingClientState.Failed)
            {
                isStartupRecoveryOverlay = true; SetVisible(true);
                if (titleText != null) titleText.text = "PREVIOUS MATCH RECOVERY";
                if (statusText != null) statusText.text = matchmakingClient.StatusMessage;
                if (attemptsText != null) attemptsText.text = "APP RESTART RECOVERY";
                if (detailText != null) detailText.text = "Retry the secure lookup or return to your party. The server's reconnect window still applies.";
                if (retryButton != null) retryButton.gameObject.SetActive(true);
                if (returnButton != null) returnButton.gameObject.SetActive(returnCoordinator != null && returnCoordinator.CanReturnToParty);
                return;
            }
            if (startupRecovery && (matchmakingClient.State == RECONMatchmakingClientState.Connecting || matchmakingClient.State == RECONMatchmakingClientState.ServerAssigned))
            {
                isStartupRecoveryOverlay = true; SetVisible(true);
                if (titleText != null) titleText.text = "RESTORING PREVIOUS MATCH";
                if (statusText != null) statusText.text = matchmakingClient.StatusMessage;
                if (attemptsText != null) attemptsText.text = "SECURE SERVER LOOKUP";
                if (detailText != null) detailText.text = "Verifying your account and requesting a fresh admission credential.";
                if (retryButton != null) retryButton.gameObject.SetActive(false);
                if (returnButton != null) returnButton.gameObject.SetActive(false);
                return;
            }
            isStartupRecoveryOverlay = false;
            bool hasMatch = connectionManager.HasReconnectableMatch;
            RECONServerConnectionState state = connectionManager.State;
            bool visible = hasMatch &&
                (state == RECONServerConnectionState.Reconnecting ||
                 state == RECONServerConnectionState.RequestingCredential ||
                 state == RECONServerConnectionState.Connecting ||
                 state == RECONServerConnectionState.Failed);

            if (!visible)
            {
                SetVisible(false);
                return;
            }

            SetVisible(true);
            if (titleText != null)
                titleText.text = state == RECONServerConnectionState.Failed
                    ? "MATCH CONNECTION LOST"
                    : "RECONNECTING TO MATCH";

            if (statusText != null && string.IsNullOrWhiteSpace(statusText.text))
                statusText.text = GetDefaultMessage(state);

            if (attemptsText != null)
                attemptsText.text = "RECOVERY ATTEMPTS " +
                    connectionManager.AutomaticReconnectAttempts + " / 2";

            bool exhausted = state == RECONServerConnectionState.Failed &&
                             (!connectionManager.AutomaticReconnectEnabled ||
                              connectionManager.AutomaticReconnectAttempts >=
                              connectionManager.MaximumAutomaticReconnectAttempts);
            if (returnButton != null)
                returnButton.gameObject.SetActive(exhausted && returnCoordinator != null);
        }

        private static string GetDefaultMessage(RECONServerConnectionState state)
        {
            switch (state)
            {
                case RECONServerConnectionState.RequestingCredential:
                    return "Securing your player identity...";
                case RECONServerConnectionState.Connecting:
                    return "Reconnecting to the dedicated server...";
                case RECONServerConnectionState.Reconnecting:
                    return "Connection interrupted. Preparing recovery...";
                default:
                    return "Waiting for match recovery...";
            }
        }

        private void BuildOverlay()
        {
            GameObject canvasObject = new GameObject("RECON_MatchReconnectCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            overlayCanvas = canvasObject.GetComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 2500;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            overlayRoot = new GameObject("RecoveryOverlay", typeof(RectTransform), typeof(Image));
            overlayRoot.transform.SetParent(canvasObject.transform, false);
            RectTransform rootRect = overlayRoot.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            overlayRoot.GetComponent<Image>().color = new Color(0.008f, 0.018f, 0.032f, 0.88f);

            GameObject panel = new GameObject("RecoveryPanel",
                typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            panel.transform.SetParent(overlayRoot.transform, false);
            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.07f, 0.22f);
            panelRect.anchorMax = new Vector2(0.93f, 0.78f);
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
            panel.GetComponent<Image>().color = new Color(0.035f, 0.065f, 0.09f, 0.98f);

            VerticalLayoutGroup layout = panel.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(34, 34, 28, 28);
            layout.spacing = 14f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            titleText = CreateLabel(panel.transform, "Title", 34, FontStyle.Bold, 62,
                new Color(0.95f, 0.98f, 1f));
            titleText.text = "RECONNECTING TO MATCH";

            statusText = CreateLabel(panel.transform, "Status", 23, FontStyle.Normal, 76,
                new Color(0.75f, 0.86f, 0.94f));
            statusText.text = "Connection interrupted. Preparing recovery...";
            statusText.alignment = TextAnchor.MiddleCenter;

            attemptsText = CreateLabel(panel.transform, "Attempts", 19, FontStyle.Bold, 42,
                new Color(0.35f, 0.82f, 1f));
            attemptsText.text = "RECOVERY ATTEMPTS 0 / 2";

            detailText = CreateLabel(panel.transform, "Detail", 17, FontStyle.Normal, 58,
                new Color(0.62f, 0.72f, 0.8f));
            detailText.text = "Your character state is restored only by the match server.";
            detailText.alignment = TextAnchor.MiddleCenter;

            retryButton = CreateActionButton(panel.transform, "RetryRecoveryButton", "RETRY RECOVERY", HandleRetryRecoveryPressed);
            retryButton.gameObject.SetActive(false);
            returnButton = CreateActionButton(panel.transform, "ReturnToPartyButton", "RETURN TO PARTY", HandleReturnToPartyPressed);
            returnButton.gameObject.SetActive(false);
        }

        private static Text CreateLabel(Transform parent, string objectName, int fontSize,
            FontStyle fontStyle, float height, Color color)
        {
            GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().preferredHeight = height;
            Text text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = fontSize;
            text.fontStyle = fontStyle;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private Button CreateActionButton(Transform parent, string objectName, string labelText, Action onPressed)
        {
            GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().preferredHeight = 64f;
            Image image = go.GetComponent<Image>(); image.color = new Color(0.12f, 0.34f, 0.48f, 1f);
            Button button = go.GetComponent<Button>(); button.targetGraphic = image;
            button.onClick.AddListener(() => onPressed?.Invoke());
            Text label = CreateLabel(go.transform, "Label", 20, FontStyle.Bold, 60, Color.white);
            RectTransform labelRect = label.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(8f, 0f); labelRect.offsetMax = new Vector2(-8f, 0f);
            label.text = labelText;
            return button;
        }

        private void HandleRetryRecoveryPressed()
        {
            if (matchmakingClient == null || !matchmakingClient.IsRecoveringSavedActiveMatch) return;
            if (retryButton != null) retryButton.gameObject.SetActive(false);
            if (returnButton != null) returnButton.gameObject.SetActive(false);
            _ = matchmakingClient.TryRecoverSavedActiveMatchAsync();
        }

        private void HandleReturnToPartyPressed()
        {
            bool startupRecovery = isStartupRecoveryOverlay && matchmakingClient != null && matchmakingClient.IsRecoveringSavedActiveMatch;
            if (returnCoordinator == null ||
                (!startupRecovery && (connectionManager == null || !connectionManager.HasReconnectableMatch)) ||
                !returnCoordinator.CanReturnToParty)
                return;

            // The coordinator stops local retries, records the party return, and
            // only hides this overlay after the party service confirms the update.
            OnReturnToPartyRequested?.Invoke();
            returnCoordinator.ReturnToPartyFromReconnect();
        }

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null)
                return;

            GameObject eventSystem = new GameObject("RECON_EventSystem",
                typeof(EventSystem), typeof(StandaloneInputModule));
            DontDestroyOnLoad(eventSystem);
        }

        private void SetVisible(bool visible)
        {
            if (overlayRoot != null)
                overlayRoot.SetActive(visible);
        }

        private void OnDestroy()
        {
            Unsubscribe();
            OnReturnToPartyRequested = null;
        }
    }
}