using UnityEngine;
using UnityEngine.UI;

namespace RECON
{
    /// <summary>
    /// Runtime information HUD for the local gameplay prototype.
    /// Values are read from local MonoBehaviour systems and are not network-authoritative.
    /// </summary>
    [DisallowMultipleComponent]
    public class RECONGameplayHUD : MonoBehaviour
    {
        [Header("Optional References")]
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private WeaponInventory weaponInventory;
        [SerializeField] private MatchManager matchManager;
        [SerializeField] private BattleRoyaleController battleRoyaleController;
        [SerializeField] private SafeZoneController safeZoneController;

        [Header("Appearance")]
        [SerializeField] private int textSize = 24;
        [SerializeField] private Color panelColor = new Color(0.025f, 0.045f, 0.07f, 0.78f);
        [SerializeField] private Color healthColor = new Color(0.2f, 0.85f, 0.35f, 0.95f);
        [SerializeField] private Color armorColor = new Color(0.2f, 0.6f, 1f, 0.95f);

        private Text healthText;
        private Text matchCashText;
        private Text armorText;
        private Text ammoText;
        private Text aliveText;
        private Text matchText;
        private Text zoneText;
        private Text aircraftText;
        private Text combatText;
        private Button aircraftJumpButton;
        private Button sponsorRedeployButton;
        private Text supplyDropText;
        private Text supplyDropOpenButtonText;
        private Button supplyDropOpenButton;
        private Text hitFeedbackText;
        private Text damageDirectionText;
        private Text damageTakenText;
        private Text lowHealthText;
        private Text healingStatusText;
        private Text healButtonText;
        private Text grenadeButtonText;
        private Text smokeGrenadeButtonText;
        private Text flashbangButtonText;
        private Text mineButtonText;
        private Text mineWarningText;
        private Text disarmMineButtonText;
        private Text tripwireButtonText;
        private Text barricadeButtonText;
        private Image flashbangOverlay;
        private readonly Image[] healingRingSegments = new Image[24];
        private Image screenFlash;
        private Color screenFlashColor = Color.clear;
        private float screenFlashRemaining;
        [SerializeField, Min(0.05f)] private float screenFlashDuration = 0.28f;
        [SerializeField, Range(0.02f, 0.35f)] private float damageFlashAlpha = 0.16f;
        private int lastObservedHealth;
        private bool hasHealthBaseline;
        [Header("Combat Feedback")]
        [SerializeField, Min(0.1f)] private float hitFeedbackDuration = 0.65f;
        [SerializeField] private AudioClip hitConfirmClip;
        [SerializeField] private AudioClip eliminationConfirmClip;
        private AudioSource feedbackAudio;
        private float hitFeedbackRemaining;
        [SerializeField, Min(0.1f)] private float damageDirectionDuration = 1.1f;
        private float damageDirectionRemaining;
        private int lastDamageDirectionSequence;
        private int lastDamageFeedbackSequence;
        private int lastArmorBreakSequence;
        private int lastTripwireEventSequence;
        [SerializeField, Min(0.1f)] private float damageTakenFeedbackDuration = 0.9f;
        private float damageTakenFeedbackRemaining;
        private int lastHitConfirmSequence;
        private int lastHeadshotConfirmSequence;
        private int lastEliminationConfirmSequence;
        private bool hasCombatEventBaseline;
        private RECONClientHudSnapshot ecsSnapshot;
        private bool hasEcsSnapshot;
        private Image healthFill;
        private Image armorFill;
        private readonly Image[] crosshairSegments = new Image[4];
        [SerializeField, Min(2f)] private float crosshairBaseGap = 7f;
        [SerializeField, Min(1f)] private float crosshairBloomScale = 2.2f;

        private void OnEnable()
        {
            RECONClientHudEvents.SnapshotUpdated += OnEcsSnapshotUpdated;
        }

        private void OnDisable()
        {
            RECONClientHudEvents.SnapshotUpdated -= OnEcsSnapshotUpdated;
        }

        private void OnEcsSnapshotUpdated(RECONClientHudSnapshot snapshot)
        {
            if (!hasCombatEventBaseline)
            {
                lastHitConfirmSequence = snapshot.HitConfirmSequence;
                lastHeadshotConfirmSequence = snapshot.HeadshotConfirmSequence;
                lastEliminationConfirmSequence = snapshot.EliminationConfirmSequence;
                lastDamageDirectionSequence = snapshot.DamageDirectionSequence;
                lastDamageFeedbackSequence = snapshot.DamageFeedbackSequence;
                lastArmorBreakSequence = snapshot.ArmorBreakSequence;
                lastTripwireEventSequence = snapshot.TripwireEventSequence;
                lastObservedHealth = snapshot.Health;
                hasHealthBaseline = true;
                hasCombatEventBaseline = true;
            }
            else
            {
                if (snapshot.HitConfirmSequence != lastHitConfirmSequence)
                {
                    lastHitConfirmSequence = snapshot.HitConfirmSequence;
                    hitFeedbackRemaining = hitFeedbackDuration;
                    if (hitFeedbackText != null)
                    {
                        hitFeedbackText.text = snapshot.LastHitWasHeadshot
                            ? "HEADSHOT  +" + snapshot.LastHitDamage
                            : "HIT  +" + snapshot.LastHitDamage;
                        hitFeedbackText.color = snapshot.LastHitWasHeadshot
                            ? new Color(1f, 0.72f, 0.25f, 1f)
                            : new Color(1f, 0.9f, 0.35f, 1f);
                    }
                    if (feedbackAudio != null && hitConfirmClip != null)
                        feedbackAudio.PlayOneShot(hitConfirmClip);
                }
                if (snapshot.HeadshotConfirmSequence != lastHeadshotConfirmSequence)
                    lastHeadshotConfirmSequence = snapshot.HeadshotConfirmSequence;

                if (snapshot.TripwireEventSequence != lastTripwireEventSequence)
                {
                    lastTripwireEventSequence = snapshot.TripwireEventSequence;
                    damageTakenFeedbackRemaining = damageTakenFeedbackDuration * 1.5f;
                    if (damageTakenText != null)
                    {
                        damageTakenText.text = snapshot.LastTripwireElimination
                            ? "TRIPWIRE ELIMINATION  +" + snapshot.LastTripwireDamage + " DAMAGE"
                            : "TRIPWIRE HIT  +" + snapshot.LastTripwireDamage + " DAMAGE";
                        damageTakenText.color = new Color(1f, 0.72f, 0.25f, 1f);
                    }
                }

                if (snapshot.DamageFeedbackSequence != lastDamageFeedbackSequence)
                {
                    lastDamageFeedbackSequence = snapshot.DamageFeedbackSequence;
                    damageTakenFeedbackRemaining = damageTakenFeedbackDuration;
                    TriggerScreenFlash(snapshot.LastHealthDamage > 0
                        ? new Color(1f, 0.08f, 0.06f, damageFlashAlpha)
                        : new Color(0.08f, 0.42f, 1f, damageFlashAlpha * 0.75f));
                    if (damageTakenText != null)
                    {
                        string source = snapshot.LastDamageSource == 2 ? "ZONE  " :
                            snapshot.LastDamageSource == 3 ? "GRENADE  " :
                            snapshot.LastDamageSource == 4 ? "SHRAPNEL  " :
                            snapshot.LastDamageSource == 5 ? "PROXIMITY MINE  " :
                            snapshot.LastDamageSource == 6 ? "TRIPWIRE  " :
                            snapshot.LastDamageSource == 7 ? "EXPLOSIVE PROP  " : "";
                        if (snapshot.LastArmorDamage > 0 && snapshot.LastHealthDamage > 0)
                            damageTakenText.text = source + "ARMOR -" + snapshot.LastArmorDamage + "   HEALTH -" + snapshot.LastHealthDamage;
                        else if (snapshot.LastHealthDamage > 0)
                            damageTakenText.text = source + "HEALTH HIT  -" + snapshot.LastHealthDamage;
                        else if (snapshot.LastArmorDamage > 0)
                            damageTakenText.text = source + "ARMOR HIT  -" + snapshot.LastArmorDamage;
                        damageTakenText.color = snapshot.LastHealthDamage > 0
                            ? new Color(1f, 0.28f, 0.22f, 1f)
                            : new Color(0.35f, 0.72f, 1f, 1f);
                    }
                }
                if (snapshot.ArmorBreakSequence != lastArmorBreakSequence)
                {
                    lastArmorBreakSequence = snapshot.ArmorBreakSequence;
                    damageTakenFeedbackRemaining = damageTakenFeedbackDuration * 1.5f;
                    if (damageTakenText != null)
                    {
                        damageTakenText.text = "ARMOR BROKEN";
                        damageTakenText.color = new Color(1f, 0.55f, 0.18f, 1f);
                    }
                }

                if (snapshot.EliminationConfirmSequence != lastEliminationConfirmSequence)
                {
                    lastEliminationConfirmSequence = snapshot.EliminationConfirmSequence;
                    hitFeedbackRemaining = hitFeedbackDuration * 1.8f;
                    if (hitFeedbackText != null)
                    {
                        hitFeedbackText.text = "ELIMINATION";
                        hitFeedbackText.color = new Color(1f, 0.35f, 0.2f, 1f);
                    }
                    if (feedbackAudio != null && eliminationConfirmClip != null)
                        feedbackAudio.PlayOneShot(eliminationConfirmClip);
                }
            }
            if (snapshot.DamageDirectionSequence != lastDamageDirectionSequence)
            {
                lastDamageDirectionSequence = snapshot.DamageDirectionSequence;
                damageDirectionRemaining = damageDirectionDuration;
                if (damageDirectionText != null)
                {
                    damageDirectionText.text = "INCOMING  " +
                        GetDamageDirectionArrow(snapshot.DamageDirectionX, snapshot.DamageDirectionZ);
                    GameObject flashbangOverlayObject = new GameObject("FlashbangWhiteout", typeof(RectTransform), typeof(Image));
            flashbangOverlayObject.transform.SetParent(root, false);
            flashbangOverlayObject.transform.SetAsFirstSibling();
            RectTransform flashbangOverlayRect = flashbangOverlayObject.GetComponent<RectTransform>();
            flashbangOverlayRect.anchorMin = Vector2.zero; flashbangOverlayRect.anchorMax = Vector2.one;
            flashbangOverlayRect.offsetMin = Vector2.zero; flashbangOverlayRect.offsetMax = Vector2.zero;
            flashbangOverlay = flashbangOverlayObject.GetComponent<Image>();
            flashbangOverlay.color = Color.clear; flashbangOverlay.raycastTarget = false;
            damageDirectionText.color = new Color(1f, 0.35f, 0.25f, 1f);
                }
            }
            if (hasHealthBaseline && snapshot.Health > lastObservedHealth && !snapshot.IsEliminated)
            {
                int restored = snapshot.Health - lastObservedHealth;
                if (damageTakenText != null)
                {
                    damageTakenText.text = "HEALED  +" + restored;
                    damageTakenText.color = new Color(0.35f, 1f, 0.48f, 1f);
                    damageTakenFeedbackRemaining = damageTakenFeedbackDuration;
                }
                TriggerScreenFlash(new Color(0.08f, 1f, 0.28f, damageFlashAlpha * 0.65f));
            }
            lastObservedHealth = snapshot.Health;
            hasHealthBaseline = true;
            ecsSnapshot = snapshot;
            hasEcsSnapshot = true;
        }

        private void Awake()
        {
            ResolveReferences();
            if (GetComponent<RECONDeployablePlacementPreview>() == null)
                gameObject.AddComponent<RECONDeployablePlacementPreview>();
            BuildHud();
            RefreshHud();
        }

        private void Update()
        {
            ResolveMissingReferences();
            RefreshHud();
            UpdateAircraftHud();
            if (flashbangOverlay != null)
            {
                float flashAlpha = hasEcsSnapshot ? Mathf.Clamp01(ecsSnapshot.FlashRemaining / 3f) * 0.92f : 0f;
                flashbangOverlay.color = new Color(1f, 1f, 1f, flashAlpha);
            }
            if (damageDirectionRemaining > 0f)
            {
                damageDirectionRemaining -= Time.unscaledDeltaTime;
                if (damageDirectionRemaining <= 0f && damageDirectionText != null)
                    damageDirectionText.text = string.Empty;
            }
            if (damageTakenFeedbackRemaining > 0f)
            {
                damageTakenFeedbackRemaining -= Time.unscaledDeltaTime;
                if (damageTakenFeedbackRemaining <= 0f && damageTakenText != null)
                    damageTakenText.text = string.Empty;
            }
            if (screenFlashRemaining > 0f && screenFlash != null)
            {
                screenFlashRemaining -= Time.unscaledDeltaTime;
                float fade = Mathf.Clamp01(screenFlashRemaining / Mathf.Max(0.01f, screenFlashDuration));
                Color flash = screenFlashColor;
                flash.a *= fade;
                screenFlash.color = flash;
                if (screenFlashRemaining <= 0f)
                    screenFlash.color = Color.clear;
            }
            if (hitFeedbackRemaining > 0f)
            {
                hitFeedbackRemaining -= Time.unscaledDeltaTime;
                if (hitFeedbackRemaining <= 0f && hitFeedbackText != null)
                    hitFeedbackText.text = string.Empty;
            }
        }


        private void TriggerScreenFlash(Color color)
        {
            screenFlashColor = color;
            screenFlashRemaining = screenFlashDuration;
            if (screenFlash != null)
                screenFlash.color = color;
        }

        private static string GetDamageDirectionArrow(float x, float z)
        {
            float angle = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
            int sector = Mathf.RoundToInt(angle / 45f);
            switch ((sector % 8 + 8) % 8)
            {
                case 0: return "↑";
                case 1: return "↗";
                case 2: return "→";
                case 3: return "↘";
                case 4: return "↓";
                case 5: return "↙";
                case 6: return "←";
                default: return "↖";
            }
        }

        private void ResolveReferences()
        {
            if (playerHealth == null)
                playerHealth = FindFirstObjectByType<PlayerHealth>();
            if (weaponInventory == null && playerHealth != null)
                weaponInventory = playerHealth.GetComponent<WeaponInventory>();
            if (matchManager == null)
                matchManager = FindFirstObjectByType<MatchManager>();
            if (battleRoyaleController == null)
                battleRoyaleController = FindFirstObjectByType<BattleRoyaleController>();
            if (safeZoneController == null)
                safeZoneController = FindFirstObjectByType<SafeZoneController>();
        }

        private void ResolveMissingReferences()
        {
            if (playerHealth == null || matchManager == null ||
                battleRoyaleController == null || safeZoneController == null)
                ResolveReferences();

            if (weaponInventory == null && playerHealth != null)
                weaponInventory = playerHealth.GetComponent<WeaponInventory>();
        }

        private void BuildHud()
        {
            RectTransform root = transform as RectTransform;
            if (root == null)
                return;

            healthText = CreateText("HealthText", root, new Vector2(0f, 1f),
                new Vector2(35f, -35f), new Vector2(300f, 42f), TextAnchor.MiddleLeft);
            matchCashText = CreateText("MatchCashText", root, new Vector2(0f, 1f),
                new Vector2(35f, -205f), new Vector2(320f, 38f), TextAnchor.MiddleLeft);
            matchCashText.color = new Color(1f, 0.82f, 0.28f, 1f);
            healthFill = CreateBar("HealthBar", root, new Vector2(0f, 1f),
                new Vector2(35f, -82f), healthColor);

            armorText = CreateText("ArmorText", root, new Vector2(0f, 1f),
                new Vector2(35f, -115f), new Vector2(300f, 38f), TextAnchor.MiddleLeft);
            armorFill = CreateBar("ArmorBar", root, new Vector2(0f, 1f),
                new Vector2(35f, -158f), armorColor);

            ammoText = CreateText("AmmoText", root, new Vector2(1f, 0f),
                new Vector2(-35f, 58f), new Vector2(420f, 92f), TextAnchor.MiddleRight);
            aliveText = CreateText("AliveText", root, new Vector2(1f, 1f),
                new Vector2(-28f, -275f), new Vector2(230f, 42f), TextAnchor.MiddleRight);
            matchText = CreateText("MatchText", root, new Vector2(0.5f, 1f),
                new Vector2(0f, -58f), new Vector2(440f, 42f), TextAnchor.MiddleCenter);
            zoneText = CreateText("ZoneText", root, new Vector2(0.5f, 1f),
                new Vector2(0f, -108f), new Vector2(520f, 40f), TextAnchor.MiddleCenter);
            aircraftText = CreateText("AircraftStatusText", root, new Vector2(0.5f, 1f),
                new Vector2(0f, -190f), new Vector2(520f, 36f), TextAnchor.MiddleCenter);
            aircraftText.color = new Color(0.55f, 0.85f, 1f, 1f);
            GameObject aircraftJumpObject = new GameObject("AircraftJumpButton", typeof(RectTransform), typeof(Image), typeof(Button));
            aircraftJumpObject.transform.SetParent(root, false);
            RectTransform aircraftJumpRect = aircraftJumpObject.GetComponent<RectTransform>();
            aircraftJumpRect.anchorMin = new Vector2(0.5f, 0f);
            aircraftJumpRect.anchorMax = new Vector2(0.5f, 0f);
            aircraftJumpRect.pivot = new Vector2(0.5f, 0f);
            aircraftJumpRect.anchoredPosition = new Vector2(0f, 390f);
            aircraftJumpRect.sizeDelta = new Vector2(230f, 64f);
            Image aircraftJumpImage = aircraftJumpObject.GetComponent<Image>();
            aircraftJumpImage.color = new Color(0.05f, 0.34f, 0.48f, 0.96f);
            aircraftJumpButton = aircraftJumpObject.GetComponent<Button>();
            aircraftJumpButton.targetGraphic = aircraftJumpImage;
            aircraftJumpButton.onClick.AddListener(() => MobileInput.PressAircraftJump());
            Text aircraftJumpLabel = CreateText("AircraftJumpButtonLabel", aircraftJumpRect,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(220f, 54f), TextAnchor.MiddleCenter);
            aircraftJumpLabel.text = "JUMP FROM AIRCRAFT";
            aircraftJumpLabel.fontSize = Mathf.Max(18, textSize - 2);
            aircraftJumpLabel.raycastTarget = false;
            aircraftJumpObject.SetActive(false);

            GameObject sponsorRedeployObject = new GameObject("SponsorTeammateRedeploymentButton", typeof(RectTransform), typeof(Image), typeof(Button));
            sponsorRedeployObject.transform.SetParent(root, false);
            RectTransform sponsorRedeployRect = sponsorRedeployObject.GetComponent<RectTransform>();
            sponsorRedeployRect.anchorMin = new Vector2(0.5f, 0f);
            sponsorRedeployRect.anchorMax = new Vector2(0.5f, 0f);
            sponsorRedeployRect.pivot = new Vector2(0.5f, 0f);
            sponsorRedeployRect.anchoredPosition = new Vector2(0f, 465f);
            sponsorRedeployRect.sizeDelta = new Vector2(270f, 58f);
            Image sponsorRedeployImage = sponsorRedeployObject.GetComponent<Image>();
            sponsorRedeployImage.color = new Color(0.42f, 0.27f, 0.06f, 0.96f);
            sponsorRedeployButton = sponsorRedeployObject.GetComponent<Button>();
            sponsorRedeployButton.targetGraphic = sponsorRedeployImage;
            sponsorRedeployButton.onClick.AddListener(() => MobileInput.PressSponsorRedeploy());
            Text sponsorRedeployLabel = CreateText("SponsorRedeploymentButtonLabel", sponsorRedeployRect,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260f, 52f), TextAnchor.MiddleCenter);
            sponsorRedeployLabel.text = "REDEPLOY TEAMMATE · 4,000";
            sponsorRedeployLabel.fontSize = Mathf.Max(16, textSize - 4);
            sponsorRedeployLabel.raycastTarget = false;
            sponsorRedeployObject.SetActive(false);
            supplyDropText = CreateText("SupplyDropMarker", root, new Vector2(0.5f, 1f),
                new Vector2(0f, -150f), new Vector2(520f, 38f), TextAnchor.MiddleCenter);
            supplyDropText.color = new Color(1f, 0.78f, 0.28f, 1f);
            supplyDropText.text = string.Empty;
            GameObject supplyOpenObject = new GameObject("OpenSupplyDropButton", typeof(RectTransform), typeof(Image), typeof(Button));
            supplyOpenObject.transform.SetParent(root, false);
            RectTransform supplyOpenRect = supplyOpenObject.GetComponent<RectTransform>();
            supplyOpenRect.anchorMin = new Vector2(0.5f, 0f);
            supplyOpenRect.anchorMax = new Vector2(0.5f, 0f);
            supplyOpenRect.pivot = new Vector2(0.5f, 0f);
            supplyOpenRect.anchoredPosition = new Vector2(0f, 320f);
            supplyOpenRect.sizeDelta = new Vector2(230f, 58f);
            Image supplyOpenImage = supplyOpenObject.GetComponent<Image>();
            supplyOpenImage.color = new Color(0.34f, 0.19f, 0.06f, 0.94f);
            supplyDropOpenButton = supplyOpenObject.GetComponent<Button>();
            supplyDropOpenButton.targetGraphic = supplyOpenImage;
            supplyDropOpenButton.onClick.AddListener(() => MobileInput.PressOpenSupplyDrop());
            supplyDropOpenButtonText = CreateText("OpenSupplyDropButtonLabel", supplyOpenRect,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(220f, 48f), TextAnchor.MiddleCenter);
            supplyDropOpenButtonText.fontSize = Mathf.Max(16, textSize - 4);
            supplyDropOpenButtonText.raycastTarget = false;
            supplyDropOpenButtonText.text = "OPEN CRATE  [B]";
            supplyOpenObject.SetActive(false);
            combatText = CreateText("CombatStatsText", root, new Vector2(1f, 1f),
                new Vector2(-28f, -325f), new Vector2(260f, 70f), TextAnchor.MiddleRight);
            BuildCrosshair(root);
            hitFeedbackText = CreateText("CombatHitFeedback", root, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -62f), new Vector2(300f, 42f), TextAnchor.MiddleCenter);
            hitFeedbackText.fontSize = Mathf.Max(18, textSize - 2);
            damageDirectionText = CreateText("IncomingDamageDirection", root,
                new Vector2(0.5f, 0.5f), new Vector2(0f, 118f),
                new Vector2(320f, 44f), TextAnchor.MiddleCenter);
            damageDirectionText.fontSize = Mathf.Max(20, textSize);
            damageTakenText = CreateText("DamageTakenFeedback", root, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 72f), new Vector2(520f, 42f), TextAnchor.MiddleCenter);
            damageTakenText.fontSize = Mathf.Max(17, textSize - 4);
            damageTakenText.text = string.Empty;
            lowHealthText = CreateText("LowHealthWarning", root, new Vector2(0f, 1f),
                new Vector2(35f, -195f), new Vector2(300f, 36f), TextAnchor.MiddleLeft);
            lowHealthText.fontSize = Mathf.Max(16, textSize - 5);
            lowHealthText.color = new Color(1f, 0.25f, 0.2f, 1f);
            lowHealthText.text = string.Empty;
            healingStatusText = CreateText("HealingStatus", root, new Vector2(0.5f, 0f),
                new Vector2(0f, 205f), new Vector2(360f, 34f), TextAnchor.MiddleCenter);
            healingStatusText.text = string.Empty;
            mineWarningText = CreateText("ArmedMineWarning", root, new Vector2(0.5f, 1f),
                new Vector2(0f, -155f), new Vector2(420f, 38f), TextAnchor.MiddleCenter);
            mineWarningText.fontSize = Mathf.Max(18, textSize - 3);
            mineWarningText.color = new Color(1f, 0.28f, 0.12f, 1f);
            mineWarningText.text = string.Empty;
            GameObject healButtonObject = new GameObject("UseHealingItemButton", typeof(RectTransform), typeof(Image), typeof(Button));
            healButtonObject.transform.SetParent(root, false);
            RectTransform healRect = healButtonObject.GetComponent<RectTransform>();
            healRect.anchorMin = new Vector2(0.5f, 0f);
            healRect.anchorMax = new Vector2(0.5f, 0f);
            healRect.pivot = new Vector2(0.5f, 0f);
            healRect.anchoredPosition = new Vector2(0f, 245f);
            healRect.sizeDelta = new Vector2(190f, 58f);
            Image healImage = healButtonObject.GetComponent<Image>();
            healImage.color = new Color(0.08f, 0.2f, 0.16f, 0.9f);
            Button healButton = healButtonObject.GetComponent<Button>();
            healButton.targetGraphic = healImage;
            healButton.onClick.AddListener(() => MobileInput.PressUseHeal());
            healButtonText = CreateText("HealButtonLabel", healRect, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(180f, 48f), TextAnchor.MiddleCenter);
            healButtonText.fontSize = Mathf.Max(16, textSize - 5);
            healButtonText.raycastTarget = false;
            healButtonText.text = "USE HEAL  [H]";
            BuildHealingRing(root);
            GameObject grenadeButtonObject = new GameObject("ThrowGrenadeButton", typeof(RectTransform), typeof(Image), typeof(Button));
            grenadeButtonObject.transform.SetParent(root, false);
            RectTransform grenadeRect = grenadeButtonObject.GetComponent<RectTransform>();
            grenadeRect.anchorMin = new Vector2(0.5f, 0f);
            grenadeRect.anchorMax = new Vector2(0.5f, 0f);
            grenadeRect.pivot = new Vector2(0.5f, 0f);
            grenadeRect.anchoredPosition = new Vector2(145f, 245f);
            grenadeRect.sizeDelta = new Vector2(170f, 58f);
            Image grenadeImage = grenadeButtonObject.GetComponent<Image>();
            grenadeImage.color = new Color(0.24f, 0.12f, 0.06f, 0.92f);
            Button grenadeButton = grenadeButtonObject.GetComponent<Button>();
            grenadeButton.targetGraphic = grenadeImage;
            grenadeButtonObject.AddComponent<MobileControlButton>().Configure(MobileControlAction.Grenade);
            grenadeButtonText = CreateText("GrenadeButtonLabel", grenadeRect, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(160f, 48f), TextAnchor.MiddleCenter);
            grenadeButtonText.fontSize = Mathf.Max(16, textSize - 5);
            grenadeButtonText.raycastTarget = false;
            grenadeButtonText.text = "FRAG  [T]";
            GameObject smokeButtonObject = new GameObject("ThrowSmokeGrenadeButton", typeof(RectTransform), typeof(Image), typeof(Button));
            smokeButtonObject.transform.SetParent(root, false);
            RectTransform smokeRect = smokeButtonObject.GetComponent<RectTransform>();
            smokeRect.anchorMin = new Vector2(0.5f, 0f);
            smokeRect.anchorMax = new Vector2(0.5f, 0f);
            smokeRect.pivot = new Vector2(0.5f, 0f);
            smokeRect.anchoredPosition = new Vector2(330f, 245f);
            smokeRect.sizeDelta = new Vector2(170f, 58f);
            Image smokeImage = smokeButtonObject.GetComponent<Image>();
            smokeImage.color = new Color(0.12f, 0.22f, 0.25f, 0.92f);
            Button smokeButton = smokeButtonObject.GetComponent<Button>();
            smokeButton.targetGraphic = smokeImage;
            smokeButtonObject.AddComponent<MobileControlButton>().Configure(MobileControlAction.SmokeGrenade);
            smokeGrenadeButtonText = CreateText("SmokeGrenadeButtonLabel", smokeRect, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(160f, 48f), TextAnchor.MiddleCenter);
            smokeGrenadeButtonText.fontSize = Mathf.Max(16, textSize - 5);
            smokeGrenadeButtonText.raycastTarget = false;
            smokeGrenadeButtonText.text = "SMOKE  [Y]";
                    flashbangButtonText.text = "FLASH  [U]";
                    mineButtonText.text = "MINE  [I]";
            GameObject flashbangButtonObject = new GameObject("ThrowFlashbangButton", typeof(RectTransform), typeof(Image), typeof(Button));
            flashbangButtonObject.transform.SetParent(root, false);
            RectTransform flashbangRect = flashbangButtonObject.GetComponent<RectTransform>();
            flashbangRect.anchorMin = new Vector2(0.5f, 0f); flashbangRect.anchorMax = new Vector2(0.5f, 0f);
            flashbangRect.pivot = new Vector2(0.5f, 0f); flashbangRect.anchoredPosition = new Vector2(-185f, 245f);
            flashbangRect.sizeDelta = new Vector2(170f, 58f);
            flashbangButtonObject.GetComponent<Image>().color = new Color(0.28f, 0.24f, 0.08f, 0.92f);
            flashbangButtonObject.AddComponent<MobileControlButton>().Configure(MobileControlAction.Flashbang);
            flashbangButtonText = CreateText("FlashbangButtonLabel", flashbangRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(160f, 48f), TextAnchor.MiddleCenter);
            flashbangButtonText.fontSize = Mathf.Max(16, textSize - 5); flashbangButtonText.raycastTarget = false;
            flashbangButtonText.text = "FLASH  [U]";

            GameObject mineButtonObject = new GameObject("ThrowProximityMineButton", typeof(RectTransform), typeof(Image), typeof(Button));
            mineButtonObject.transform.SetParent(root, false);
            RectTransform mineRect = mineButtonObject.GetComponent<RectTransform>();
            mineRect.anchorMin = new Vector2(0.5f, 0f); mineRect.anchorMax = new Vector2(0.5f, 0f);
            mineRect.pivot = new Vector2(0.5f, 0f); mineRect.anchoredPosition = new Vector2(515f, 245f);
            mineRect.sizeDelta = new Vector2(170f, 58f);
            mineButtonObject.GetComponent<Image>().color = new Color(0.22f, 0.08f, 0.08f, 0.92f);
            mineButtonObject.AddComponent<MobileControlButton>().Configure(MobileControlAction.ProximityMine);
            mineButtonText = CreateText("ProximityMineButtonLabel", mineRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(160f, 48f), TextAnchor.MiddleCenter);
            mineButtonText.fontSize = Mathf.Max(16, textSize - 5); mineButtonText.raycastTarget = false;
            mineButtonText.text = "MINE  [I]";

            GameObject disarmMineButtonObject = new GameObject("DisarmMineButton", typeof(RectTransform), typeof(Image), typeof(Button));
            disarmMineButtonObject.transform.SetParent(root, false);
            RectTransform disarmMineRect = disarmMineButtonObject.GetComponent<RectTransform>();
            disarmMineRect.anchorMin = new Vector2(0.5f, 0f); disarmMineRect.anchorMax = new Vector2(0.5f, 0f);
            disarmMineRect.pivot = new Vector2(0.5f, 0f); disarmMineRect.anchoredPosition = new Vector2(0f, 285f);
            disarmMineRect.sizeDelta = new Vector2(150f, 52f);
            disarmMineButtonObject.GetComponent<Image>().color = new Color(0.12f, 0.28f, 0.16f, 0.92f);
            disarmMineButtonObject.AddComponent<MobileControlButton>().Configure(MobileControlAction.DisarmMine);
            disarmMineButtonText = CreateText("DisarmMineButtonLabel", disarmMineRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(145f, 46f), TextAnchor.MiddleCenter);
            disarmMineButtonText.fontSize = Mathf.Max(16, textSize - 5); disarmMineButtonText.raycastTarget = false;
            disarmMineButtonText.text = "DISARM [F]";
            GameObject wireObj = new GameObject("DeployTripwireButton", typeof(RectTransform), typeof(Image), typeof(Button));
            wireObj.transform.SetParent(root, false);
            RectTransform wireRect = wireObj.GetComponent<RectTransform>(); wireRect.anchorMin = wireRect.anchorMax = new Vector2(0.5f, 0f); wireRect.pivot = new Vector2(0.5f, 0f); wireRect.anchoredPosition = new Vector2(-345f, 330f); wireRect.sizeDelta = new Vector2(160f, 52f);
            wireObj.GetComponent<Image>().color = new Color(0.35f, 0.22f, 0.08f, 0.92f); wireObj.AddComponent<MobileControlButton>().Configure(MobileControlAction.DeployTripwire);
            tripwireButtonText = CreateText("TripwireButtonLabel", wireRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(154f, 46f), TextAnchor.MiddleCenter); tripwireButtonText.fontSize = Mathf.Max(15, textSize - 6); tripwireButtonText.raycastTarget = false; tripwireButtonText.text = "WIRE [O]";
            GameObject coverObj = new GameObject("DeployBarricadeButton", typeof(RectTransform), typeof(Image), typeof(Button));
            coverObj.transform.SetParent(root, false);
            RectTransform coverRect = coverObj.GetComponent<RectTransform>(); coverRect.anchorMin = coverRect.anchorMax = new Vector2(0.5f, 0f); coverRect.pivot = new Vector2(0.5f, 0f); coverRect.anchoredPosition = new Vector2(345f, 330f); coverRect.sizeDelta = new Vector2(160f, 52f);
            coverObj.GetComponent<Image>().color = new Color(0.12f, 0.24f, 0.32f, 0.92f); coverObj.AddComponent<MobileControlButton>().Configure(MobileControlAction.DeployBarricade);
            barricadeButtonText = CreateText("BarricadeButtonLabel", coverRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(154f, 46f), TextAnchor.MiddleCenter); barricadeButtonText.fontSize = Mathf.Max(15, textSize - 6); barricadeButtonText.raycastTarget = false; barricadeButtonText.text = "COVER [P]";

            GameObject flashObject = new GameObject("DamageHealScreenFlash", typeof(RectTransform), typeof(Image));
            flashObject.transform.SetParent(root, false);
            flashObject.transform.SetAsFirstSibling();
            RectTransform flashRect = flashObject.GetComponent<RectTransform>();
            flashRect.anchorMin = Vector2.zero;
            flashRect.anchorMax = Vector2.one;
            flashRect.offsetMin = Vector2.zero;
            flashRect.offsetMax = Vector2.zero;
            screenFlash = flashObject.GetComponent<Image>();
            screenFlash.color = Color.clear;
            screenFlash.raycastTarget = false;
            damageDirectionText.color = new Color(1f, 0.35f, 0.25f, 1f);
            damageDirectionText.text = string.Empty;
            hitFeedbackText.color = new Color(1f, 0.9f, 0.35f, 1f);
            hitFeedbackText.text = string.Empty;
            feedbackAudio = GetComponent<AudioSource>();
            if (feedbackAudio == null) feedbackAudio = gameObject.AddComponent<AudioSource>();
            feedbackAudio.playOnAwake = false;
            feedbackAudio.spatialBlend = 0f;
        }

        private Text CreateText(string objectName, Transform parent, Vector2 anchor,
            Vector2 position, Vector2 size, TextAnchor alignment)
        {
            GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(anchor.x, anchor.y);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Text text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = textSize;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private Image CreateBar(string objectName, Transform parent, Vector2 anchor,
            Vector2 position, Color fillColor)
        {
            GameObject background = new GameObject(objectName + "Background",
                typeof(RectTransform), typeof(Image));
            background.transform.SetParent(parent, false);

            RectTransform rect = background.GetComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(anchor.x, anchor.y);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(270f, 18f);

            Image backgroundImage = background.GetComponent<Image>();
            backgroundImage.color = panelColor;
            backgroundImage.raycastTarget = false;

            GameObject fill = new GameObject(objectName + "Fill",
                typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(background.transform, false);

            RectTransform fillRect = fill.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(2f, 2f);
            fillRect.offsetMax = new Vector2(-2f, -2f);

            Image image = fill.GetComponent<Image>();
            image.color = fillColor;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = (int)Image.OriginHorizontal.Left;
            image.fillAmount = 1f;
            image.raycastTarget = false;
            return image;
        }

        private void RefreshHud()
        {
            if (healthText == null)
                return;

            if (hasEcsSnapshot)
            {
                bool lowHealth = ecsSnapshot.MaxHealth > 0 && ecsSnapshot.Health > 0 &&
                    ecsSnapshot.Health <= Mathf.CeilToInt(ecsSnapshot.MaxHealth * 0.25f);
                healthText.text = "HEALTH  " + ecsSnapshot.Health + " / " + ecsSnapshot.MaxHealth;
                if (matchCashText != null)
                    matchCashText.text = "MATCH CASH  " + ecsSnapshot.MatchCash.ToString("N0");
                healthText.color = lowHealth ? new Color(1f, 0.25f, 0.2f, 1f) : healthColor;
                lowHealthText.text = lowHealth ? "LOW HEALTH  ·  HEAL NOW" : string.Empty;
                healButtonText.text = "HEAL  B:" + ecsSnapshot.Bandages + "  M:" + ecsSnapshot.Medkits;
                grenadeButtonText.text = MobileInput.GrenadeHeld
                    ? "COOKING FRAG · RELEASE  x" + ecsSnapshot.Grenades
                    : "FRAG  x" + ecsSnapshot.Grenades;
                smokeGrenadeButtonText.text = MobileInput.SmokeGrenadeHeld
                    ? "COOKING SMOKE · RELEASE  x" + ecsSnapshot.SmokeGrenades
                    : "SMOKE  x" + ecsSnapshot.SmokeGrenades;
                flashbangButtonText.text = "FLASH  x" + ecsSnapshot.Flashbangs;
                mineButtonText.text = "MINE  x" + ecsSnapshot.ProximityMines;
                mineWarningText.text = ecsSnapshot.NearbyTriggeredTripwire
                    ? "WARNING · TRIPWIRE TRIGGERED NEARBY"
                    : ecsSnapshot.NearbyArmedMine
                        ? "WARNING · ARMED MINE " + GetDamageDirectionArrow(ecsSnapshot.NearbyMineDirectionX, ecsSnapshot.NearbyMineDirectionZ) + "  " + ecsSnapshot.NearbyMineDistance.ToString("0.0") + "m"
                        : string.Empty;
                disarmMineButtonText.text = ecsSnapshot.NearbyArmedMine ? "DISARM MINE [F]" : "DISARM [F]";
                tripwireButtonText.text = "WIRE x" + ecsSnapshot.Tripwires + " [O]";
                barricadeButtonText.text = "COVER x" + ecsSnapshot.Barricades + " [P]";
                healingStatusText.text = ecsSnapshot.IsHealing
                    ? (ecsSnapshot.HealItemKind == 1 ? "USING BANDAGE" : "USING MEDKIT") + "  ·  MOVE/FIRE TO CANCEL"
                    : string.Empty;
                UpdateHealingRing(ecsSnapshot.IsHealing, ecsSnapshot.HealProgress);
                armorText.text = "ARMOR  " + ecsSnapshot.Armor + " / " + ecsSnapshot.MaxArmor;
                healthFill.fillAmount = ecsSnapshot.MaxHealth > 0 ? Mathf.Clamp01((float)ecsSnapshot.Health / ecsSnapshot.MaxHealth) : 0f;
                armorFill.fillAmount = ecsSnapshot.MaxArmor > 0 ? Mathf.Clamp01((float)ecsSnapshot.Armor / ecsSnapshot.MaxArmor) : 0f;
                UpdateCrosshair(ecsSnapshot.RecoilPitch, ecsSnapshot.IsAiming, ecsSnapshot.SelectedOptic);
                ammoText.text = WeaponLabel(GetSelectedWeaponType(ecsSnapshot)) + "   " + ecsSnapshot.MagazineAmmo + " / " + ecsSnapshot.ReserveAmmo + (ecsSnapshot.IsReloading ? "   RELOADING" : "") + (ecsSnapshot.IsAiming ? "   ADS" : "") + "\n" + BuildSlotLine(ecsSnapshot) + "\n" + BuildAttachmentLine(ecsSnapshot);
                combatText.text = "KILLS  " + ecsSnapshot.Kills + "   DAMAGE  " + Mathf.RoundToInt(ecsSnapshot.DamageDealt) + "\nKEYCARDS  " + BuildKeycardLine(ecsSnapshot.KeycardMask);
                supplyDropText.text = ecsSnapshot.SupplyDropVisible
                    ? (ecsSnapshot.SupplyDropOpened ? "SUPPLY DROP OPENED  " :
                       ecsSnapshot.SupplyDropLanded ? "SUPPLY DROP LANDED  " : "SUPPLY DROP INBOUND  ") +
                      GetDamageDirectionArrow(ecsSnapshot.SupplyDropDirectionX, ecsSnapshot.SupplyDropDirectionZ) +
                      "  " + ecsSnapshot.SupplyDropDistance.ToString("0") + " m"
                    : string.Empty;
                bool showOpenButton = ecsSnapshot.SupplyDropCanOpen && !ecsSnapshot.SupplyDropOpened;
                if (supplyDropOpenButton != null)
                    supplyDropOpenButton.gameObject.SetActive(showOpenButton);
                if (supplyDropOpenButtonText != null)
                {
                    if (ecsSnapshot.SupplyDropContested)
                        supplyDropOpenButtonText.text = "CONTESTED · RETRY  [B]";
                    else if (ecsSnapshot.SupplyDropOpening)
                        supplyDropOpenButtonText.text = "OPENING · PLAYER #" + ecsSnapshot.SupplyDropOpeningPlayerNetworkId + "  " + Mathf.RoundToInt(ecsSnapshot.SupplyDropOpenProgress * 100f) + "%";
                    else
                        supplyDropOpenButtonText.text = "OPEN CRATE  [B]";
                }
                aliveText.text = "ALIVE  " + ecsSnapshot.AlivePlayers;
                if (ecsSnapshot.MatchState == 1)
                {
                    if (!ecsSnapshot.RosterReady)
                    {
                        int connected = Mathf.Max(0, ecsSnapshot.ConnectedPlayers);
                        int expected = Mathf.Max(connected, ecsSnapshot.ExpectedPlayers);
                        matchText.text = expected > 0
                            ? "WAITING FOR SQUAD  " + connected + " / " + expected
                            : "WAITING FOR PLAYERS";
                    }
                    else
                    {
                        matchText.text = "WARMUP  " + FormatTime(ecsSnapshot.WarmupRemaining);
                    }
                }
                else if (ecsSnapshot.MatchState == 2)
                {
                    matchText.text = "BATTLE ROYALE  LIVE  " + FormatTime(ecsSnapshot.MatchRemainingTime);
                }
                else if (ecsSnapshot.MatchState == 3)
                {
                    matchText.text = ecsSnapshot.WinnerNetworkId != 0
                        ? "MATCH COMPLETE  WINNER ID " + ecsSnapshot.WinnerNetworkId
                        : "MATCH COMPLETE  NO WINNER";
                }
                else
                {
                    matchText.text = "WAITING FOR PLAYERS";
                }
                if (ecsSnapshot.IsEliminated) ammoText.text = "ELIMINATED";

                if (!ecsSnapshot.SafeZoneActive)
                {
                    zoneText.text = ecsSnapshot.MatchState == 2
                        ? "SAFE ZONE  INITIALIZING"
                        : "SAFE ZONE  INACTIVE";
                }
                else
                {
                    int totalPhases = Mathf.Max(1, ecsSnapshot.SafeZoneTotalPhases);
                    int completedPhases = Mathf.Clamp(ecsSnapshot.SafeZonePhase, 0, totalPhases);
                    string radius = Mathf.RoundToInt(ecsSnapshot.SafeZoneRadius) + " m";
                    if (completedPhases >= totalPhases)
                    {
                        zoneText.text = "FINAL ZONE  " + radius;
                    }
                    else if (ecsSnapshot.SafeZoneShrinking)
                    {
                        zoneText.text = "ZONE " + (completedPhases + 1) + "  SHRINKING " +
                            FormatTime(ecsSnapshot.SafeZoneShrinkRemaining) + "  →  " +
                            Mathf.RoundToInt(ecsSnapshot.SafeZoneTargetRadius) + " m";
                    }
                    else if (ecsSnapshot.SafeZoneWaitRemaining > 0f)
                    {
                        zoneText.text = "ZONE " + (completedPhases + 1) + "  NEXT SHRINK " +
                            FormatTime(ecsSnapshot.SafeZoneWaitRemaining) + "  ·  " + radius +
                            " → " + Mathf.RoundToInt(ecsSnapshot.SafeZoneTargetRadius) + " m";
                    }
                    else
                    {
                        zoneText.text = "ZONE " + (completedPhases + 1) + "  " + radius;
                    }
                }
            }
            else
            {
                UpdateCrosshair(0f, false, 0);
                if (playerHealth != null)
                {
                    bool lowHealth = playerHealth.MaxHealth > 0f && playerHealth.CurrentHealth > 0f &&
                        playerHealth.CurrentHealth <= playerHealth.MaxHealth * 0.25f;
                    healthText.text = "HEALTH  " + Mathf.CeilToInt(playerHealth.CurrentHealth) + " / " + Mathf.CeilToInt(playerHealth.MaxHealth);
                    healthText.color = lowHealth ? new Color(1f, 0.25f, 0.2f, 1f) : healthColor;
                    lowHealthText.text = lowHealth ? "LOW HEALTH  ·  HEAL NOW" : string.Empty;
                    healButtonText.text = "HEAL  [ECS]";
                    grenadeButtonText.text = "FRAG  [ECS]";
                    smokeGrenadeButtonText.text = "SMOKE  [ECS]";
                    flashbangButtonText.text = "FLASH  [ECS]";
                    mineButtonText.text = "MINE  [ECS]";
                    healingStatusText.text = string.Empty;
                    UpdateHealingRing(false, 0f);
                    armorText.text = "ARMOR  " + Mathf.CeilToInt(playerHealth.CurrentArmor) + " / " + Mathf.CeilToInt(playerHealth.MaxArmor);
                    healthFill.fillAmount = playerHealth.MaxHealth > 0f ? Mathf.Clamp01(playerHealth.CurrentHealth / playerHealth.MaxHealth) : 0f;
                    armorFill.fillAmount = playerHealth.MaxArmor > 0f ? Mathf.Clamp01(playerHealth.CurrentArmor / playerHealth.MaxArmor) : 0f;
                }
                else
                {
                    healthText.text = "HEALTH  --";
                    healthText.color = healthColor;
                    lowHealthText.text = string.Empty;
                    healButtonText.text = "HEAL  [H]";
                    grenadeButtonText.text = "FRAG  [T]";
                    smokeGrenadeButtonText.text = "SMOKE  [Y]";
                    healingStatusText.text = string.Empty;
                    UpdateHealingRing(false, 0f);
                    armorText.text = "ARMOR  --";
                    healthFill.fillAmount = 0f;
                    armorFill.fillAmount = 0f;
                }
                WeaponController weapon = weaponInventory != null ? weaponInventory.CurrentWeapon : null;
                ammoText.text = weapon != null ? weapon.WeaponName + "   " + weapon.CurrentAmmo + " / " + weapon.ReserveAmmo + (weapon.IsReloading ? "   RELOADING" : "") : "NO WEAPON";
                combatText.text = "KILLS  --   DAMAGE  --";
                supplyDropText.text = string.Empty;
            }

            if (hasEcsSnapshot)
                aliveText.text = "ALIVE  " + Mathf.Max(0, ecsSnapshot.AlivePlayers);
            else if (battleRoyaleController != null &&
                     (matchManager == null || matchManager.CurrentGameMode == GameMode.BattleRoyale))
                aliveText.text = "ALIVE  " + battleRoyaleController.AlivePlayerCount;
            else
                aliveText.text = "ALIVE  --";

            if (!hasEcsSnapshot && matchManager != null)
            {
                matchText.text = matchManager.CurrentGameMode.ToString().ToUpper() +
                    "   " + matchManager.CurrentMatchState.ToString().ToUpper() +
                    "   " + FormatTime(matchManager.RemainingTime);
            }
            else if (!hasEcsSnapshot)
            {
                matchText.text = "MATCH --";
            }

            if (!hasEcsSnapshot && safeZoneController != null && safeZoneController.ZoneActive)
            {
                string phase = "PHASE " + safeZoneController.CurrentPhase +
                    "/" + safeZoneController.TotalPhases;
                string radius = Mathf.RoundToInt(safeZoneController.CurrentRadius) + " m";
                string wait = safeZoneController.RemainingWaitTime > 0f
                    ? "   SHRINK IN " + FormatTime(safeZoneController.RemainingWaitTime)
                    : "   SHRINKING / STABLE";
                zoneText.text = "SAFE ZONE  " + phase + "   " + radius + wait;
            }
            else if (!hasEcsSnapshot)
            {
                zoneText.text = "SAFE ZONE  INACTIVE";
            }
        }


        /// <summary>Called by the squad roster UI after the player selects an eliminated teammate.</summary>
        public void SelectTeammateForRedeployment(int teammateNetworkId)
        {
            MobileInput.SelectSponsorRedeployTarget(teammateNetworkId);
            UpdateAircraftHud();
        }

        private void UpdateAircraftHud()
        {
            if (aircraftText == null)
                return;
            if (!hasEcsSnapshot)
            {
                aircraftText.text = string.Empty;
                return;
            }

            if (aircraftJumpButton != null)
                aircraftJumpButton.gameObject.SetActive(ecsSnapshot.AircraftPlayerState == 1 &&
                    (ecsSnapshot.AircraftPhase == 1 || ecsSnapshot.AircraftPhase == 3) &&
                    ecsSnapshot.AircraftJumpWindowRemaining > 0f);

            bool canRequestSponsorRedeployment = ecsSnapshot.MatchState == 2 &&
                ecsSnapshot.RedeploymentFlowState == 0 &&
                !ecsSnapshot.HasUsedSponsorRedeployment &&
                ecsSnapshot.MatchCash >= 4000 &&
                MobileInput.SponsorRedeployTargetNetworkId > 0;
            if (sponsorRedeployButton != null)
                sponsorRedeployButton.gameObject.SetActive(canRequestSponsorRedeployment);

            if (ecsSnapshot.RedeploymentFlowState == 2 && ecsSnapshot.AircraftPlayerState == 0)
            {
                aircraftText.text = "SOLO REDEPLOYMENT  ·  NEXT AIRCRAFT";
                return;
            }
            if (ecsSnapshot.AircraftPlayerState == 2)
            {
                aircraftText.text = "FREEFALL  ·  PREPARE PARACHUTE";
                return;
            }
            if (ecsSnapshot.AircraftPlayerState == 3)
            {
                aircraftText.text = "PARACHUTE OPEN  ·  STEER TO LAND";
                return;
            }
            if (ecsSnapshot.AircraftPlayerState == 4)
            {
                aircraftText.text = "TOUCHDOWN";
                return;
            }

            switch (ecsSnapshot.AircraftPhase)
            {
                case 1:
                    aircraftText.text = "INITIAL AIRCRAFT  ·  PASS " +
                        ecsSnapshot.AircraftPassSequence + "  ·  " + FormatTime(ecsSnapshot.AircraftJumpWindowRemaining);
                    break;
                case 2:
                    aircraftText.text = ecsSnapshot.MatchState == 2
                        ? "NEXT AIRCRAFT  ·  " + FormatTime(ecsSnapshot.NextAircraftRemaining)
                        : "AIRCRAFT INSERTION COMPLETE";
                    break;
                case 3:
                    aircraftText.text = "REDEPLOYMENT AIRCRAFT  ·  PASS " +
                        ecsSnapshot.AircraftPassSequence + "  ·  " + FormatTime(ecsSnapshot.AircraftJumpWindowRemaining);
                    break;
                case 4:
                    aircraftText.text = "AIRCRAFT REDEPLOYMENT CLOSED";
                    break;
                default:
                    aircraftText.text = ecsSnapshot.MatchState == 1
                        ? "WAITING FOR AIRCRAFT"
                        : string.Empty;
                    break;
            }
        }

        private void BuildHealingRing(RectTransform root)
        {
            for (int i = 0; i < healingRingSegments.Length; i++)
            {
                GameObject segment = new GameObject("HealingProgressSegment" + i, typeof(RectTransform), typeof(Image));
                segment.transform.SetParent(root, false);
                RectTransform rect = segment.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0f);
                rect.anchorMax = new Vector2(0.5f, 0f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                float angle = i * (360f / healingRingSegments.Length);
                float radians = angle * Mathf.Deg2Rad;
                rect.anchoredPosition = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians)) * 29f + new Vector2(0f, 315f);
                rect.sizeDelta = new Vector2(4f, 10f);
                rect.localRotation = Quaternion.Euler(0f, 0f, -angle);
                Image image = segment.GetComponent<Image>();
                image.color = new Color(0.35f, 1f, 0.58f, 0f);
                image.raycastTarget = false;
                healingRingSegments[i] = image;
            }
        }

        private void UpdateHealingRing(bool active, float progress)
        {
            int filled = active ? Mathf.CeilToInt(Mathf.Clamp01(progress) * healingRingSegments.Length) : 0;
            for (int i = 0; i < healingRingSegments.Length; i++)
            {
                if (healingRingSegments[i] == null) continue;
                healingRingSegments[i].color = i < filled ? new Color(0.35f, 1f, 0.58f, 1f) : new Color(1f, 1f, 1f, active ? 0.18f : 0f);
            }
        }
        private void BuildCrosshair(RectTransform root)
        {
            for (int i = 0; i < crosshairSegments.Length; i++)
            {
                GameObject segment = new GameObject("CrosshairSegment" + i,
                    typeof(RectTransform), typeof(Image));
                segment.transform.SetParent(root, false);
                RectTransform rect = segment.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(i < 2 ? 2f : 3f, i < 2 ? 3f : 2f);
                Image image = segment.GetComponent<Image>();
                image.color = new Color(1f, 1f, 1f, 0.9f);
                image.raycastTarget = false;
                crosshairSegments[i] = image;
            }
        }

        private void UpdateCrosshair(float recoilPitch, bool aiming, int optic)
        {
            if (crosshairSegments[0] == null) return;
            float bloom = Mathf.Clamp(recoilPitch * crosshairBloomScale, 0f, 34f);
            float gap = crosshairBaseGap + bloom;
            if (aiming && optic == 2) gap = Mathf.Max(2f, gap * 0.28f);
            else if (aiming && optic == 1) gap *= 0.55f;

            SetCrosshairSegment(0, new Vector2(0f, gap));
            SetCrosshairSegment(1, new Vector2(0f, -gap));
            SetCrosshairSegment(2, new Vector2(-gap, 0f));
            SetCrosshairSegment(3, new Vector2(gap, 0f));
        }

        private void SetCrosshairSegment(int index, Vector2 position)
        {
            RectTransform rect = crosshairSegments[index].rectTransform;
            rect.anchoredPosition = position;
        }

        private static string BuildKeycardLine(int mask)
        {
            string cards = string.Empty;
            if ((mask & 1) != 0) cards += "BLUE ";
            if ((mask & 2) != 0) cards += "RED ";
            if ((mask & 4) != 0) cards += "GOLD ";
            return string.IsNullOrEmpty(cards) ? "NONE" : cards.TrimEnd();
        }

        private static int GetSelectedWeaponType(RECONClientHudSnapshot snapshot)
        {
            switch (snapshot.SelectedWeaponSlot)
            {
                case 1: return snapshot.Slot1WeaponType;
                case 2: return snapshot.Slot2WeaponType;
                default: return snapshot.Slot0WeaponType;
            }
        }

        private static string BuildAttachmentLine(RECONClientHudSnapshot snapshot)
        {
            return "ATTACHMENTS  OPT " + AttachmentLabel(snapshot.SelectedOptic) +
                   "  BAR " + AttachmentLabel(snapshot.SelectedBarrel) +
                   "  MAG " + AttachmentLabel(snapshot.SelectedMagazineAttachment) +
                   "  GRIP " + AttachmentLabel(snapshot.SelectedGrip);
        }

        private static string AttachmentLabel(int id)
        {
            return id == 0 ? "-" : id == 1 ? "I" : id == 2 ? "II" : "?";
        }

        private static string BuildSlotLine(RECONClientHudSnapshot snapshot)
        {
            return "[1] " + WeaponLabel(snapshot.Slot0WeaponType) + "   [2] " + WeaponLabel(snapshot.Slot1WeaponType) + "   [3] " + WeaponLabel(snapshot.Slot2WeaponType);
        }

        private static string WeaponLabel(int weaponType)
        {
            switch (weaponType)
            {
                case 1: return "AR";
                case 2: return "SMG";
                case 3: return "SHOTGUN";
                case 4: return "SNIPER";
                case 5: return "PISTOL";
                default: return "EMPTY";
            }
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        }
    }
}
