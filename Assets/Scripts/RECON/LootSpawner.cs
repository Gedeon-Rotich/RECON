
using UnityEngine;
using System.Collections.Generic;

namespace RECON
{
    public class LootSpawner : MonoBehaviour
    {
        [Header("Loot Prefabs")]
        [SerializeField] private GameObject[] lootPrefabs;

        [Header("Spawn Points")]
        [SerializeField] private Transform[] spawnPoints;

        [Header("Spawn Settings")]
        [SerializeField] private int maximumLootCount = 30;
        [SerializeField] private bool spawnOnStart = true;

        private readonly List<GameObject> spawnedLoot =
            new List<GameObject>();

        private void Start()
        {
            if (spawnOnStart)
                SpawnLoot();
        }

        public void SpawnLoot()
        {
            ClearLoot();

            if (lootPrefabs == null || lootPrefabs.Length == 0)
            {
                Debug.LogWarning("LootSpawner: No loot prefabs assigned.");
                return;
            }

            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                Debug.LogWarning("LootSpawner: No spawn points assigned.");
                return;
            }

            int count = Mathf.Min(maximumLootCount, spawnPoints.Length);

            for (int i = 0; i < count; i++)
            {
                Transform point = spawnPoints[i];

                if (point == null)
                    continue;

                GameObject prefab = lootPrefabs[
                    Random.Range(0, lootPrefabs.Length)
                ];

                if (prefab == null)
                    continue;

                GameObject item = Instantiate(
                    prefab,
                    point.position,
                    point.rotation
                );

                spawnedLoot.Add(item);
            }

            Debug.Log("LootSpawner created " + spawnedLoot.Count + " loot items.");
        }

        public void ClearLoot()
        {
            foreach (GameObject item in spawnedLoot)
            {
                if (item != null)
                    Destroy(item);
            }

            spawnedLoot.Clear();
        }
    }
}
