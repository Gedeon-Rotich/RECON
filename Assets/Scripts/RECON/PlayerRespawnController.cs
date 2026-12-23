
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

        private PlayerHealth playerHealth;
        private CharacterController characterController;
        private Coroutine respawnRoutine;

        private void Awake()
        {
            playerHealth = GetComponent<PlayerHealth>();
            characterController = GetComponent<CharacterController>();

            if (playerHealth == null)
            {
                Debug.LogError("PlayerRespawnController requires PlayerHealth!");
            }

            if (characterController == null)
            {
                Debug.LogWarning("No CharacterController found on player.");
            }
        }

        private void OnEnable()
        {
            if (playerHealth != null)
            {
                playerHealth.OnPlayerEliminated += HandlePlayerEliminated;
            }
        }

        private void OnDisable()
        {
            if (playerHealth != null)
            {
                playerHealth.OnPlayerEliminated -= HandlePlayerEliminated;
            }

            if (respawnRoutine != null)
            {
                StopCoroutine(respawnRoutine);
                respawnRoutine = null;
            }
        }

        private void HandlePlayerEliminated()
        {
            if (respawnRoutine == null)
            {
                respawnRoutine = StartCoroutine(RespawnAfterDelay());
            }
        }

        private IEnumerator RespawnAfterDelay()
        {
            yield return new WaitForSeconds(respawnDelay);

            Transform spawnPoint = GetSpawnPoint();

            if (spawnPoint == null)
            {
                Debug.LogWarning(
                    "No valid spawn point assigned. Respawning at current position."
                );
            }
            else
            {
                if (characterController != null)
                {
                    characterController.enabled = false;
                }

                transform.SetPositionAndRotation(
                    spawnPoint.position,
                    spawnPoint.rotation
                );

                if (characterController != null)
                {
                    characterController.enabled = true;
                }
            }

            if (playerHealth != null)
            {
                playerHealth.Respawn();
            }

            respawnRoutine = null;
        }

        private Transform GetSpawnPoint()
        {
            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                return null;
            }

            List<Transform> validSpawnPoints = new List<Transform>();

            foreach (Transform point in spawnPoints)
            {
                if (point != null)
                {
                    validSpawnPoints.Add(point);
                }
            }

            if (validSpawnPoints.Count == 0)
            {
                return null;
            }

            if (chooseRandomSpawnPoint)
            {
                int index = Random.Range(0, validSpawnPoints.Count);
                return validSpawnPoints[index];
            }

            return validSpawnPoints[0];
        }
    }
}
