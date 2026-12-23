
using System;
using UnityEngine;

namespace RECON
{
    public class SafeZoneController : MonoBehaviour
    {
        [Header("Required Manager")]
        [SerializeField] private MatchManager matchManager;

        [Header("Safe Zone Settings")]
        [SerializeField] private Transform zoneCenter;
        [SerializeField] private Transform zoneVisual;

        [SerializeField] private float startingRadius = 1500f;
        [SerializeField] private float finalRadius = 50f;

        [Header("Shrinking Schedule")]
        [SerializeField] private float initialShrinkDelay = 90f;
        [SerializeField] private float waitBetweenShrinks = 60f;
        [SerializeField] private float shrinkDuration = 120f;
        [SerializeField] private int totalShrinkPhases = 5;
        [SerializeField] private float countdownDuration = 10f;

        [Header("Damage Settings")]
        [SerializeField] private float damagePerTick = 5f;
        [SerializeField] private float damageInterval = 1f;

        private float currentRadius;
        private float phaseStartRadius;
        private float phaseTimer;
        private float waitTimer;
        private float damageTimer;

        private int currentPhaseIndex;
        private int lastCountdownValue = -1;

        private bool zoneActive;
        private bool isShrinking;
        private bool isWaiting;

        public float CurrentRadius => currentRadius;
        public bool ZoneActive => zoneActive;
        public int CurrentPhase => currentPhaseIndex + 1;
        public int TotalPhases => totalShrinkPhases;

        public event Action<float> OnZoneRadiusChanged;
        public event Action<int, float> OnZonePhaseChanged;
        public event Action<bool, int> OnZoneCountdownChanged;

        private void Awake()
        {
            startingRadius = Mathf.Max(1f, startingRadius);

            finalRadius = Mathf.Clamp(
                finalRadius, 1f, startingRadius
            );

            initialShrinkDelay = Mathf.Max(0f, initialShrinkDelay);
            waitBetweenShrinks = Mathf.Max(0f, waitBetweenShrinks);
            shrinkDuration = Mathf.Max(1f, shrinkDuration);
            totalShrinkPhases = Mathf.Max(1, totalShrinkPhases);
            countdownDuration = Mathf.Clamp(
                countdownDuration, 1f, waitBetweenShrinks
            );

            damagePerTick = Mathf.Max(0f, damagePerTick);
            damageInterval = Mathf.Max(0.1f, damageInterval);

            currentRadius = startingRadius;

            UpdateZoneVisual();
        }

        private void OnEnable()
        {
            if (matchManager != null)
            {
                matchManager.OnMatchStarted += HandleMatchStarted;
                matchManager.OnMatchCompleted += StopZone;
            }
        }

        private void Start()
        {
            if (matchManager == null)
            {
                Debug.LogError(
                    "SafeZoneController requires a MatchManager."
                );
                return;
            }

            // Handle a match that started before this component subscribed.
            if (matchManager.CurrentMatchState == MatchState.InProgress)
            {
                HandleMatchStarted();
            }
        }

        private void OnDisable()
        {
            if (matchManager != null)
            {
                matchManager.OnMatchStarted -= HandleMatchStarted;
                matchManager.OnMatchCompleted -= StopZone;
            }

            HideCountdown();
        }

        private void HandleMatchStarted()
        {
            if (matchManager == null ||
                matchManager.CurrentGameMode != GameMode.BattleRoyale)
                return;

            currentRadius = startingRadius;
            currentPhaseIndex = 0;

            phaseTimer = 0f;
            damageTimer = 0f;
            waitTimer = initialShrinkDelay;

            zoneActive = true;
            isShrinking = false;
            isWaiting = true;

            UpdateZoneVisual();

            OnZonePhaseChanged?.Invoke(0, currentRadius);

            HideCountdown();

            Debug.Log(
                "RECON safe zone activated. Initial radius: " +
                startingRadius + " metres."
            );
        }

        private void Update()
        {
            if (!zoneActive)
                return;

            if (isWaiting)
            {
                UpdateWaitingPeriod();
            }
            else if (isShrinking)
            {
                UpdateShrinking();
            }

            UpdateZoneDamage();
        }

        private void UpdateWaitingPeriod()
        {
            waitTimer -= Time.deltaTime;

            if (waitTimer <= 0f)
            {
                waitTimer = 0f;

                HideCountdown();

                BeginShrink();

                return;
            }

            int countdown = Mathf.CeilToInt(waitTimer);

            if (waitTimer <= countdownDuration)
            {
                if (countdown != lastCountdownValue)
                {
                    lastCountdownValue = countdown;

                    OnZoneCountdownChanged?.Invoke(true, countdown);
                }
            }
        }

        private void BeginShrink()
        {
            if (currentPhaseIndex >= totalShrinkPhases)
                return;

            isWaiting = false;
            isShrinking = true;

            phaseTimer = 0f;
            phaseStartRadius = currentRadius;

            float targetRadius = GetTargetRadius(currentPhaseIndex);

            OnZonePhaseChanged?.Invoke(
                currentPhaseIndex + 1,
                targetRadius
            );

            Debug.Log(
                "Safe zone phase " +
                (currentPhaseIndex + 1) +
                " started. Target radius: " +
                targetRadius + " metres."
            );
        }

        private void UpdateShrinking()
        {
            phaseTimer += Time.deltaTime;

            float progress = Mathf.Clamp01(
                phaseTimer / shrinkDuration
            );

            float targetRadius = GetTargetRadius(currentPhaseIndex);

            currentRadius = Mathf.Lerp(
                phaseStartRadius,
                targetRadius,
                progress
            );

            UpdateZoneVisual();

            OnZoneRadiusChanged?.Invoke(currentRadius);

            if (progress >= 1f)
            {
                FinishShrink();
            }
        }

        private float GetTargetRadius(int phaseIndex)
        {
            // First phase: 1500m to 1100m.
            if (phaseIndex == 0)
            {
                return Mathf.Max(
                    finalRadius,
                    1100f
                );
            }

            // Four remaining phases: 1100m to 50m.
            float progress = (float)phaseIndex /
                (totalShrinkPhases - 1);

            return Mathf.Lerp(
                Mathf.Max(finalRadius, 1100f),
                finalRadius,
                progress
            );
        }

        private void FinishShrink()
        {
            currentRadius = GetTargetRadius(currentPhaseIndex);

            UpdateZoneVisual();

            OnZoneRadiusChanged?.Invoke(currentRadius);

            isShrinking = false;

            currentPhaseIndex++;

            Debug.Log(
                "Safe zone phase completed. Current radius: " +
                currentRadius + " metres."
            );

            // Start another waiting period if phases remain.
            if (currentPhaseIndex < totalShrinkPhases)
            {
                waitTimer = waitBetweenShrinks;
                isWaiting = true;

                lastCountdownValue = -1;
            }
            else
            {
                isWaiting = false;

                Debug.Log("RECON final safe zone reached!");
            }
        }

        private void UpdateZoneDamage()
        {
            damageTimer += Time.deltaTime;

            if (damageTimer < damageInterval)
                return;

            damageTimer -= damageInterval;

            if (zoneCenter == null)
                return;

            PlayerHealth[] players =
                FindObjectsOfType<PlayerHealth>();

            Vector3 center = zoneCenter.position;

            foreach (PlayerHealth player in players)
            {
                if (player == null || player.IsEliminated)
                    continue;

                Vector3 position = player.transform.position;

                float distance = Vector2.Distance(
                    new Vector2(position.x, position.z),
                    new Vector2(center.x, center.z)
                );

                if (distance > currentRadius)
                {
                    player.TakeDamage(damagePerTick);
                }
            }
        }

        private void UpdateZoneVisual()
        {
            if (zoneVisual == null)
                return;

            Vector3 scale = zoneVisual.localScale;

            scale.x = currentRadius * 2f;
            scale.z = currentRadius * 2f;

            zoneVisual.localScale = scale;
        }

        private void HideCountdown()
        {
            lastCountdownValue = -1;

            OnZoneCountdownChanged?.Invoke(false, 0);
        }

        public void StopZone()
        {
            zoneActive = false;
            isShrinking = false;
            isWaiting = false;

            HideCountdown();

            Debug.Log("RECON safe zone stopped.");
        }

        public void ResetZone()
        {
            zoneActive = false;
            isShrinking = false;
            isWaiting = false;

            currentRadius = startingRadius;
            currentPhaseIndex = 0;

            phaseTimer = 0f;
            waitTimer = 0f;
            damageTimer = 0f;

            UpdateZoneVisual();

            HideCountdown();

            OnZoneRadiusChanged?.Invoke(currentRadius);
        }
    }
}
