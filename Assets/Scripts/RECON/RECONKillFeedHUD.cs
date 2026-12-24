using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
    /// <summary>
    /// Displays recent local-prototype eliminations and counts eliminations
    /// credited to the locally controlled player.
    /// Multiplayer kill events must come from server-validated replicated data.
    /// </summary>
    [DisallowMultipleComponent]
    public class RECONKillFeedHUD : MonoBehaviour
    {
        [Header("Optional Local Player")]
        [SerializeField] private Transform localPlayer;

        [Header("Feed Settings")]
        [Min(1)] [SerializeField] private int maximumVisibleEntries = 3;
        [Min(12)] [SerializeField] private int fontSize = 18;
        [SerializeField] private Color panelColor = new Color(0.02f, 0.035f, 0.05f, 0.68f);

        private readonly Queue<string> entries = new Queue<string>();
        private Text feedText;
        private Text killsText;
        private int localKillCount;

        private void Awake()
        {
            ResolveLocalPlayer();
            BuildFeed();
            RefreshFeed();
        }

        private void OnEnable()
        {
            PlayerHealth.OnAnyPlayerEliminated -= HandleElimination;
            PlayerHealth.OnAnyPlayerEliminated += HandleElimination;
            RECONCombatPresentationEvents.Eliminated -= HandleNetworkElimination;
            RECONCombatPresentationEvents.Eliminated += HandleNetworkElimination;
        }

        private void OnDisable()
        {
            PlayerHealth.OnAnyPlayerEliminated -= HandleElimination;
            RECONCombatPresentationEvents.Eliminated -= HandleNetworkElimination;
        }

        private void ResolveLocalPlayer()
        {
            if (localPlayer != null)
                return;

            PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
            if (motor != null)
                localPlayer = motor.transform;
        }

        private void BuildFeed()
        {
            RectTransform root = transform as RectTransform;
            if (root == null)
                return;

            GameObject panel = new GameObject("KillFeedPanel",
                typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);

            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(28f, -205f);
            panelRect.sizeDelta = new Vector2(390f, 150f);

            Image background = panel.GetComponent<Image>();
            background.color = panelColor;
            background.raycastTarget = false;

            killsText = CreateText("KillCount", panel.transform,
                new Vector2(0f, 1f), new Vector2(12f, -7f),
                new Vector2(360f, 28f), fontSize + 2, TextAnchor.MiddleLeft);
            killsText.color = new Color(1f, 0.82f, 0.25f, 1f);
            killsText.text = "KILLS  0";

            feedText = CreateText("KillFeedEntries", panel.transform,
                new Vector2(0f, 1f), new Vector2(12f, -38f),
                new Vector2(366f, 102f), fontSize, TextAnchor.UpperLeft);
            feedText.horizontalOverflow = HorizontalWrapMode.Wrap;
            feedText.verticalOverflow = VerticalWrapMode.Truncate;
        }

        private static Text CreateText(string objectName, Transform parent,
            Vector2 anchor, Vector2 position, Vector2 size, int sizeInPoints,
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
            text.fontSize = sizeInPoints;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        private void HandleElimination(GameObject victim, GameObject killer)
        {
            if (victim == null)
                return;

            string victimName = GetDisplayName(victim);
            string killerName = killer != null
                ? GetDisplayName(killer)
                : "ZONE / ENVIRONMENT";

            string entry = killer != null
                ? killerName + "  >  " + victimName
                : victimName + "  —  " + killerName;

            entries.Enqueue(entry);
            while (entries.Count > maximumVisibleEntries)
                entries.Dequeue();

            if (killer != null && IsLocalPlayer(killer))
                localKillCount++;

            RefreshFeed();
        }

        private void HandleNetworkElimination(bool victimIsLocal, bool killerIsLocal,
            int killerNetworkId, int damageReceived, int sequence)
        {
            string victimName = victimIsLocal ? "YOU" : "PLAYER";
            string killerName = killerNetworkId > 0
                ? (killerIsLocal ? "YOU" : "PLAYER")
                : "ZONE / ENVIRONMENT";
            string entry = killerNetworkId > 0
                ? killerName + "  >  " + victimName
                : victimName + "  —  " + killerName;

            entries.Enqueue(entry);
            while (entries.Count > maximumVisibleEntries)
                entries.Dequeue();

            if (killerIsLocal)
                localKillCount++;

            RefreshFeed();
        }

        private bool IsLocalPlayer(GameObject candidate)
        {
            if (candidate == null)
                return false;

            if (localPlayer == null)
                ResolveLocalPlayer();

            return localPlayer != null &&
                (candidate.transform == localPlayer ||
                 candidate.transform.root == localPlayer.root);
        }

        private static string GetDisplayName(GameObject player)
        {
            return player.name.Replace("(Clone)", "").Trim();
        }

        private void RefreshFeed()
        {
            if (killsText != null)
                killsText.text = "KILLS  " + localKillCount;

            if (feedText != null)
                feedText.text = string.Join("\n", entries.ToArray());
        }
    }
}
