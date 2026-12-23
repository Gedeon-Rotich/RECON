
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

        [SerializeField] private float startingRadius = 500f;
        [SerializeField] private float finalRadius = 30f;

        [Header("Shrinking Settings")]
        [SerializeField] private float shrinkDuration = 600f;
        [SerializeField] private float shrinkDelay = 30f;

        [Header("Damage Settings")]
        [SerializeField] private float damagePerTick = 5f;
        [SerializeField] private float damageInterval = 1f;

        private float currentRadius;
        private float shrinkTimer;
        private float damageTimer;

        private bool zoneActive;

        public float CurrentRadius => currentRadius;
        public bool ZoneActive => zoneActive;

        private void Awake()
        {
            startingRadius = Mathf.Max(1f, startingRadius);
            finalRadius = Mathf.Clamp(finalRadius, 1f, startingRadius);

            shrinkDuration = Mathf.Max(1f, shrinkDuration);
            shrinkDelay = Mathf.Max(0f, shrinkDelay);
            damageInterval = Mathf.Max(0.1f, damageInterval);
            damagePerTick = Mathf.Max(0f, damagePerTick);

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
            }
        }

        private void OnDisable()
        {
            if (matchManager != null)
            {
                matchManager.OnMatchStarted -= HandleMatchStarted;
                matchManager.OnMatchCompleted -= StopZone;
            }
        }

        private void HandleMatchStarted()
        {
            if (matchManager == null ||
                matchManager.CurrentGameMode != GameMode.BattleRoyale)
                return;

            currentRadius = startingRadius;
            shrinkTimer = 0f;
            damageTimer = 0f;

            zoneActive = true;

            UpdateZoneVisual();

            Debug.Log("RECON safe zone activated!");
        }

        private void Update()
        {
            if (!zoneActive)
                return;

            shrinkTimer += Time.deltaTime;

            if (shrinkTimer > shrinkDelay)
            {
                float elapsedShrinkTime = shrinkTimer - shrinkDelay;

                float progress = Mathf.Clamp01(
                    elapsedShrinkTime / shrinkDuration
                );

                currentRadius = Mathf.Lerp(
                    startingRadius,
                    finalRadius,
                    progress
                );

                UpdateZoneVisual();
            }

            damageTimer += Time.deltaTime;

            if (damageTimer >= damageInterval)
            {
                damageTimer = 0f;
                DamagePlayersOutsideZone();
            }
        }

        private void DamagePlayersOutsideZone()
        {
            if (zoneCenter == null)
                return;

            PlayerHealth[] players =
                FindObjectsOfType<PlayerHealth>();

            Vector3 center = zoneCenter.position;

            foreach (PlayerHealth player in players)
            {
                if (player == null || player.IsEliminated)
                    continue;

                Vector3 playerPosition = player.transform.position;

                float distance = Vector2.Distance(
                    new Vector2(playerPosition.x, playerPosition.z),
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

        public void StopZone()
        {
            zoneActive = false;
        }

        public void ResetZone()
        {
            zoneActive = false;

            currentRadius = startingRadius;
            shrinkTimer = 0f;
            damageTimer = 0f;

            UpdateZoneVisual();
        }
    }
}
