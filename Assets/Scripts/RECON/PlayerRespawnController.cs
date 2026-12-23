using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RECON
{
    [DisallowMultipleComponent]
    public class PlayerRespawnController : MonoBehaviour
    {
        [Header("Respawn Settings")]
        [SerializeField] private float respawnDelay = 4f;
        [SerializeField] private Transform[] spawnPoints;

        [Header("Spawn Selection")]
        [SerializeField] private bool chooseRandomSpawnPoint = true;

        [Header("Match Rules")]
        [SerializeField] private MatchManager matchManager;

        private PlayerHealth playerHealth;
        private CharacterController characterController;
        private Coroutine respawnRoutine;

        private void Awake()
        {
            playerHealth = GetComponent<PlayerHealth>();
            characterController = GetComponent<CharacterController>();
            respawnDelay = Mathf.Max(0f, respawnDelay);

            if (matchManager == null)
                matchManager = FindFirstObjectByType<MatchManager>();

            if (playerHealth == null)
                Debug.LogError("PlayerRespawnController requires PlayerHealth!", this);

            if (characterController == null)
                Debug.LogWarning("No CharacterController found on player.", this);

            if (matchManager == null)
                Debug.LogWarning(
                    "No MatchManager found. Automatic respawning will remain disabled.",
                    this
                );
        }

        private void OnEnable()
        {
            if (playerHealth != null)
                playerHealth.OnPlayerEliminated += HandlePlayerEliminated;
        }

        private void OnDisable()
        {
            if (playerHealth != null)
                playerHealth.OnPlayerEliminated -= HandlePlayerEliminated;

            if (respawnRoutine != null)
            {
                StopCoroutine(respawnRoutine);
                respawnRoutine = null;
            }
        }

        private void HandlePlayerEliminated()
        {
            // Battle Royale players stay eliminated. Respawning is only
            // permitted during an active Team Deathmatch.
            if (!CanRespawnInCurrentMatch())
                return;

            if (respawnRoutine == null)
                respawnRoutine = StartCoroutine(RespawnAfterDelay());
        }

        private bool CanRespawnInCurrentMatch()
        {
            return matchManager != null &&
                   matchManager.CurrentMatchState == MatchState.InProgress &&
                   matchManager.CurrentGameMode == GameMode.TeamDeathmatch;
        }

        private IEnumerator RespawnAfterDelay()
        {
            yield return new WaitForSeconds(respawnDelay);

            // The match may have ended while the respawn timer was running.
            if (!CanRespawnInCurrentMatch() ||
                playerHealth == null ||
                !playerHealth.IsEliminated)
            {
                respawnRoutine = null;
                yield break;
            }

            Transform spawnPoint = GetSpawnPoint();

            if (characterController != null)
                characterController.enabled = false;

            if (spawnPoint != null)
            {
                transform.SetPositionAndRotation(
                    spawnPoint.position,
                    spawnPoint.rotation
                );
            }
            else
            {
                Debug.LogWarning(
                    "No valid spawn point assigned. Respawning at current position.",
                    this
                );
            }

            if (characterController != null)
                characterController.enabled = true;

            playerHealth.Respawn();
            respawnRoutine = null;
        }

        private Transform GetSpawnPoint()
        {
            if (spawnPoints == null || spawnPoints.Length == 0)
                return null;

            List<Transform> validSpawnPoints = new List<Transform>();

            foreach (Transform point in spawnPoints)
            {
                if (point != null)
                    validSpawnPoints.Add(point);
            }

            if (validSpawnPoints.Count == 0)
                return null;

            if (chooseRandomSpawnPoint)
            {
                int index = Random.Range(0, validSpawnPoints.Count);
                return validSpawnPoints[index];
            }

            return validSpawnPoints[0];
        }
    }
}