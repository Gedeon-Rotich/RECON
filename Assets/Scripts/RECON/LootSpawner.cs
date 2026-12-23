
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

        [Header("Rarity Weights")]
        [SerializeField] private int commonWeight = 50;
        [SerializeField] private int uncommonWeight = 25;
        [SerializeField] private int rareWeight = 15;
        [SerializeField] private int epicWeight = 8;
        [SerializeField] private int legendaryWeight = 2;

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

                GameObject prefab = SelectLootPrefab();

                if (prefab == null)
                    continue;

                GameObject item = Instantiate(
                    prefab,
                    point.position,
                    point.rotation
                );

                spawnedLoot.Add(item);
            }

            Debug.Log("Spawned " + spawnedLoot.Count + " loot items.");
        }

        private GameObject SelectLootPrefab()
        {
            List<GameObject> availablePrefabs =
                new List<GameObject>();

            foreach (GameObject prefab in lootPrefabs)
            {
                if (prefab == null)
                    continue;

                if (prefab.GetComponent<LootItem>() != null)
                    availablePrefabs.Add(prefab);
            }

            if (availablePrefabs.Count == 0)
            {
                Debug.LogWarning(
                    "LootSpawner: No valid LootItem prefabs found."
                );
                return null;
            }

            List<LootRarity> availableRarities =
                new List<LootRarity>();

            foreach (GameObject prefab in availablePrefabs)
            {
                LootRarity rarity =
                    prefab.GetComponent<LootItem>().Rarity;

                if (!availableRarities.Contains(rarity))
                    availableRarities.Add(rarity);
            }

            int totalWeight = 0;

            foreach (LootRarity rarity in availableRarities)
                totalWeight += GetWeight(rarity);

            if (totalWeight <= 0)
                return availablePrefabs[
                    Random.Range(0, availablePrefabs.Count)
                ];

            int roll = Random.Range(0, totalWeight);
            LootRarity selectedRarity = availableRarities[0];

            foreach (LootRarity rarity in availableRarities)
            {
                roll -= GetWeight(rarity);

                if (roll < 0)
                {
                    selectedRarity = rarity;
                    break;
                }
            }

            List<GameObject> matchingPrefabs =
                new List<GameObject>();

            foreach (GameObject prefab in availablePrefabs)
            {
                if (prefab.GetComponent<LootItem>().Rarity ==
                    selectedRarity)
                {
                    matchingPrefabs.Add(prefab);
                }
            }

            return matchingPrefabs[
                Random.Range(0, matchingPrefabs.Count)
            ];
        }

        private int GetWeight(LootRarity rarity)
        {
            switch (rarity)
            {
                case LootRarity.Common:
                    return Mathf.Max(0, commonWeight);

                case LootRarity.Uncommon:
                    return Mathf.Max(0, uncommonWeight);

                case LootRarity.Rare:
                    return Mathf.Max(0, rareWeight);

                case LootRarity.Epic:
                    return Mathf.Max(0, epicWeight);

                case LootRarity.Legendary:
                    return Mathf.Max(0, legendaryWeight);

                default:
                    return 0;
            }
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
