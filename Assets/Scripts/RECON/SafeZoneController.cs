using System;
using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Controls the local prototype Battle Royale safe zone.
    /// For online matches, the server must own the schedule, radius and damage decisions.
    /// </summary>
    public class SafeZoneController : MonoBehaviour
    {
        [Header("Required Manager")]
        [SerializeField] private MatchManager matchManager;

        [Header("Safe Zone Settings")]
        [SerializeField] private Transform zoneCenter;
        [SerializeField] private Transform zoneVisual;
        [Min(1f)]
        [SerializeField] private float startingRadius = 1500f;
        [Min(1f)]
        [SerializeField] private float finalRadius = 50f;

        [Header("Shrinking Schedule")]
        [Min(0f)]
        [SerializeField] private float initialShrinkDelay = 90f;
        [Min(0f)]
        [SerializeField] private float waitBetweenShrinks = 60f;
        [Min(1f)]
        [SerializeField] private float shrinkDuration = 120f;
        [Min(1)]
        [SerializeField] private int totalShrinkPhases = 5;
        [Min(0f)]
        [SerializeField] private float countdownDuration = 10f;

        [Header("Damage Settings")]
        [Min(0f)]
        [SerializeField] private float damagePerTick = 5f;
        [Min(0.1f)]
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
        public float RemainingWaitTime => isWaiting ? waitTimer : 0f;

        public event Action<float> OnZoneRadiusChanged;
        public event Action<int, float> OnZonePhaseChanged;
        public event Action<bool, int> OnZoneCountdownChanged;

        private void Awake()
        {
            startingRadius = IsFinite(startingRadius) ? Mathf.Max(1f, startingRadius) : 1500f;
            finalRadius = IsFinite(finalRadius)
                ? Mathf.Clamp(finalRadius, 1f, startingRadius)
                : 50f;

            initialShrinkDelay = IsFinite(initialShrinkDelay)
                ? Mathf.Max(0f, initialShrinkDelay) : 90f;
            waitBetweenShrinks = IsFinite(waitBetweenShrinks)
                ? Mathf.Max(0f, waitBetweenShrinks) : 60f;
            shrinkDuration = IsFinite(shrinkDuration)
                ? Mathf.Max(1f, shrinkDuration) : 120f;
            totalShrinkPhases = Mathf.Max(1, totalShrinkPhases);
            countdownDuration = IsFinite(countdownDuration)
                ? Mathf.Clamp(countdownDuration, 0f, waitBetweenShrinks) : 10f;

            damagePerTick = IsFinite(damagePerTick)
                ? Mathf.Max(0f, damagePerTick) : 5f;
            damageInterval = IsFinite(damageInterval)
                ? Mathf.Max(0.1f, damageInterval) : 1f;

            if (matchManager == null)
                matchManager = FindFirstObjectByType<MatchManager>();

            currentRadius = startingRadius;
            UpdateZoneVisual();
        }

        private void OnEnable()
        {
            SubscribeToMatchEvents();

            // Covers enabling this component after a match has already started.
            if (matchManager != null &&
                matchManager.CurrentMatchState == MatchState.InProgress)
            {
                HandleMatchStarted();
            }
        }

        private void Start()
        {
            if (matchManager == null)
            {
                Debug.LogError("SafeZoneController requires a MatchManager.", this);
                return;
            }
        }

        private void OnDisable()
        {
            UnsubscribeFromMatchEvents();
            HideCountdown();
        }

        private void SubscribeToMatchEvents()
        {
            if (matchManager == null)
                return;

            matchManager.OnMatchStarted -= HandleMatchStarted;
            matchManager.OnMatchCompleted -= StopZone;
            matchManager.OnMatchStarted += HandleMatchStarted;
            matchManager.OnMatchCompleted += StopZone;
        }

        private void UnsubscribeFromMatchEvents()
        {
            if (matchManager == null)
                return;

            matchManager.OnMatchStarted -= HandleMatchStarted;
            matchManager.OnMatchCompleted -= StopZone;
        }

        private void HandleMatchStarted()
        {
            if (matchManager == null ||
                matchManager.CurrentGameMode != GameMode.BattleRoyale)
            {
                StopZone();
                return;
            }

            ResetZone();

            waitTimer = initialShrinkDelay;
            zoneActive = true;
            isWaiting = true;

            OnZonePhaseChanged?.Invoke(0, currentRadius);

            Debug.Log("RECON safe zone activated. Initial radius: " +
                      startingRadius + " metres.", this);
        }

        private void Update()
        {
            if (!zoneActive)
                return;

            if (isWaiting)
                UpdateWaitingPeriod();
            else if (isShrinking)
                UpdateShrinking();

            UpdateZoneDamage();
        }

        private void UpdateWaitingPeriod()
        {
            waitTimer = Mathf.Max(0f, waitTimer - Time.deltaTime);

            if (waitTimer <= 0f)
            {
                HideCountdown();
                BeginShrink();
                return;
            }

            if (waitTimer <= countdownDuration)
            {
                int countdown = Mathf.CeilToInt(waitTimer);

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
            OnZonePhaseChanged?.Invoke(currentPhaseIndex + 1, targetRadius);

            Debug.Log("Safe zone phase " + (currentPhaseIndex + 1) +
                      " started. Target radius: " + targetRadius + " metres.", this);
        }

        private void UpdateShrinking()
        {
            phaseTimer += Time.deltaTime;
            float progress = Mathf.Clamp01(phaseTimer / shrinkDuration);
            float targetRadius = GetTargetRadius(currentPhaseIndex);

            currentRadius = Mathf.Lerp(phaseStartRadius, targetRadius, progress);
            UpdateZoneVisual();
            OnZoneRadiusChanged?.Invoke(currentRadius);

            if (progress >= 1f)
                FinishShrink();
        }

        private float GetTargetRadius(int phaseIndex)
        {
            float firstTarget = Mathf.Clamp(1100f, finalRadius, startingRadius);

            if (totalShrinkPhases == 1)
                return finalRadius;

            if (phaseIndex <= 0)
                return firstTarget;

            // The four remaining phases evenly divide the distance from 1100m to finalRadius.
            float progress = Mathf.Clamp01((float)phaseIndex / (totalShrinkPhases - 1));
            return Mathf.Lerp(firstTarget, finalRadius, progress);
        }

        private void FinishShrink()
        {
            currentRadius = GetTargetRadius(currentPhaseIndex);
            UpdateZoneVisual();
            OnZoneRadiusChanged?.Invoke(currentRadius);

            isShrinking = false;
            currentPhaseIndex++;

            Debug.Log("Safe zone phase completed. Current radius: " +
                      currentRadius + " metres.", this);

            if (currentPhaseIndex < totalShrinkPhases)
            {
                waitTimer = waitBetweenShrinks;
                isWaiting = true;
                lastCountdownValue = -1;
            }
            else
            {
                isWaiting = false;
                Debug.Log("RECON final safe zone reached!", this);
            }
        }

        private void UpdateZoneDamage()
        {
            if (damagePerTick <= 0f || zoneCenter == null)
                return;

            damageTimer += Time.deltaTime;
            if (damageTimer < damageInterval)
                return;

            damageTimer %= damageInterval;

            PlayerHealth[] players = FindObjectsOfType<PlayerHealth>();
            Vector3 center = zoneCenter.position;
            float radiusSquared = currentRadius * currentRadius;

            foreach (PlayerHealth player in players)
            {
                if (player == null || player.IsEliminated)
                    continue;

                Vector3 position = player.transform.position;
                float dx = position.x - center.x;
                float dz = position.z - center.z;

                if ((dx * dx) + (dz * dz) > radiusSquared)
                    player.TakeDamage(damagePerTick);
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

            Debug.Log("RECON safe zone stopped.", this);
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
            phaseStartRadius = startingRadius;

            UpdateZoneVisual();
            HideCountdown();
            OnZoneRadiusChanged?.Invoke(currentRadius);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private void OnDestroy()
        {
            UnsubscribeFromMatchEvents();
            OnZoneRadiusChanged = null;
            OnZonePhaseChanged = null;
            OnZoneCountdownChanged = null;
        }
    }
}
