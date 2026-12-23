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
        [Min(0)] [SerializeField] private int maximumLootCount = 30;
        [SerializeField] private bool spawnOnStart = true;

        [Header("Rarity Weights")]
        [Min(0)] [SerializeField] private int commonWeight = 50;
        [Min(0)] [SerializeField] private int uncommonWeight = 25;
        [Min(0)] [SerializeField] private int rareWeight = 15;
        [Min(0)] [SerializeField] private int epicWeight = 8;
        [Min(0)] [SerializeField] private int legendaryWeight = 2;

        private readonly List<GameObject> spawnedLoot = new List<GameObject>();
        private readonly Dictionary<LootRarity, List<GameObject>> prefabsByRarity =
            new Dictionary<LootRarity, List<GameObject>>();

        private readonly List<LootRarity> availableRarities =
            new List<LootRarity>();

        private void Start()
        {
            if (spawnOnStart)
                SpawnLoot();
        }

        private void OnValidate()
        {
            maximumLootCount = Mathf.Max(0, maximumLootCount);
            commonWeight = Mathf.Max(0, commonWeight);
            uncommonWeight = Mathf.Max(0, uncommonWeight);
            rareWeight = Mathf.Max(0, rareWeight);
            epicWeight = Mathf.Max(0, epicWeight);
            legendaryWeight = Mathf.Max(0, legendaryWeight);
        }

        public void SpawnLoot()
        {
            ClearLoot();

            if (!BuildPrefabCache())
            {
                Debug.LogWarning(
                    "LootSpawner: No valid LootItem prefabs with positive rarity weights.",
                    this);
                return;
            }

            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                Debug.LogWarning("LootSpawner: No spawn points assigned.", this);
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
                    prefab, point.position, point.rotation, transform);

                spawnedLoot.Add(item);
            }

            Debug.Log("Spawned " + spawnedLoot.Count + " loot items.", this);
        }

        private bool BuildPrefabCache()
        {
            prefabsByRarity.Clear();
            availableRarities.Clear();

            if (lootPrefabs == null)
                return false;

            foreach (GameObject prefab in lootPrefabs)
            {
                if (prefab == null)
                    continue;

                LootItem lootItem = prefab.GetComponent<LootItem>();

                if (lootItem == null)
                    continue;

                LootRarity rarity = lootItem.Rarity;

                if (GetWeight(rarity) <= 0)
                    continue;

                if (!prefabsByRarity.TryGetValue(rarity, out List<GameObject> list))
                {
                    list = new List<GameObject>();
                    prefabsByRarity.Add(rarity, list);
                    availableRarities.Add(rarity);
                }

                list.Add(prefab);
            }

            return availableRarities.Count > 0;
        }

        private GameObject SelectLootPrefab()
        {
            int totalWeight = 0;

            foreach (LootRarity rarity in availableRarities)
                totalWeight += GetWeight(rarity);

            if (totalWeight <= 0)
                return null;

            int roll = Random.Range(0, totalWeight);

            foreach (LootRarity rarity in availableRarities)
            {
                roll -= GetWeight(rarity);

                if (roll < 0)
                {
                    List<GameObject> matchingPrefabs =
                        prefabsByRarity[rarity];

                    return matchingPrefabs[
                        Random.Range(0, matchingPrefabs.Count)];
                }
            }

            return null;
        }

        private int GetWeight(LootRarity rarity)
        {
            switch (rarity)
            {
                case LootRarity.Common:
                    return commonWeight;
                case LootRarity.Uncommon:
                    return uncommonWeight;
                case LootRarity.Rare:
                    return rareWeight;
                case LootRarity.Epic:
                    return epicWeight;
                case LootRarity.Legendary:
                    return legendaryWeight;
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

        private void OnDestroy()
        {
            ClearLoot();
        }

        // Prototype spawning is local. In multiplayer, the server must own
        // spawn decisions and replicate spawned loot to connected clients.
    }
}