using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Client-scene registry for render-only operator prefabs. Each binding maps the stable
    /// catalog item ID to an imported visual prefab. Prefabs must contain presentation only:
    /// no gameplay colliders, Netcode components, or authoritative scripts.
    /// </summary>
    public sealed class RECONCosmeticGhostPresentationRegistry : MonoBehaviour
    {
        [Serializable]
        public sealed class Binding
        {
            public string itemId;
            public GameObject visualPrefab;
        }

        private sealed class Instance
        {
            public GameObject root;
            public GameObject model;
            public int cosmeticId;
        }

        [SerializeField] private GameObject defaultOperatorPrefab;
        [SerializeField] private Binding[] operatorSkins = Array.Empty<Binding>();
        private readonly Dictionary<Entity, Instance> instances = new Dictionary<Entity, Instance>();

        public void Synchronize(Entity player, int operatorSkinId, float3 position, quaternion rotation, float scale)
        {
            var prefab = ResolveOperatorPrefab(operatorSkinId);
            if (prefab == null)
            {
                Remove(player);
                return;
            }

            if (!instances.TryGetValue(player, out var instance))
            {
                var root = new GameObject("RECON_PlayerVisual_" + player.Index);
                instance = new Instance { root = root, cosmeticId = int.MinValue };
                instances.Add(player, instance);
            }

            if (instance.model == null || instance.cosmeticId != operatorSkinId)
            {
                if (instance.model != null) Destroy(instance.model);
                instance.model = Instantiate(prefab, instance.root.transform, false);
                instance.model.name = prefab.name;
                instance.cosmeticId = operatorSkinId;
            }

            instance.root.transform.SetPositionAndRotation(
                new Vector3(position.x, position.y, position.z),
                new Quaternion(rotation.value.x, rotation.value.y, rotation.value.z, rotation.value.w));
            float safeScale = math.isfinite(scale) && scale > 0.01f ? scale : 1f;
            instance.root.transform.localScale = Vector3.one * safeScale;
        }

        public void RemoveMissing(HashSet<Entity> livePlayers)
        {
            var stale = new List<Entity>();
            foreach (var pair in instances)
                if (!livePlayers.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (var entity in stale) Remove(entity);
        }

        public void ClearAll()
        {
            foreach (var pair in instances)
                if (pair.Value.root != null) Destroy(pair.Value.root);
            instances.Clear();
        }

        private void Remove(Entity player)
        {
            if (!instances.TryGetValue(player, out var instance)) return;
            if (instance.root != null) Destroy(instance.root);
            instances.Remove(player);
        }

        private GameObject ResolveOperatorPrefab(int cosmeticId)
        {
            if (cosmeticId != 0 && operatorSkins != null)
            {
                foreach (var binding in operatorSkins)
                    if (binding != null && binding.visualPrefab != null &&
                        RECON.Entities.RECONCosmeticId.Hash(binding.itemId) == cosmeticId)
                        return binding.visualPrefab;
            }
            return defaultOperatorPrefab;
        }

        private void OnDestroy() => ClearAll();
    }
}
