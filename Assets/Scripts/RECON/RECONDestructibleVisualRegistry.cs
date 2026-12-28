using System;
using Unity.Entities;
using UnityEngine;

namespace RECON
{
    [Serializable]
    public sealed class RECONDestructibleVisualBinding
    {
        [Range(1, 4)] public int kind = 1;
        [Tooltip("Stage 1, 2 and 3 overlay prefabs, in that order.")]
        public GameObject[] damageStagePrefabs = new GameObject[3];
        [Tooltip("Optional broken-state overlay, such as a shattered window frame or fractured wall face.")]
        public GameObject destroyedOverlayPrefab;
        public Vector3 localOffset;
        public Vector3 localEulerAngles;
    }

    /// <summary>
    /// Client-only visual overlays for destructible Ghosts. Server health, collision and
    /// destruction remain authoritative in ECS.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONDestructibleVisualRegistry : MonoBehaviour
    {
        [SerializeField] private RECONDestructibleVisualBinding[] bindings =
            Array.Empty<RECONDestructibleVisualBinding>();
        [SerializeField, Min(0.1f)] private float damageOverlayLifetime = 10f;
        [SerializeField, Min(0.1f)] private float destroyedOverlayLifetime = 20f;
        [SerializeField, Range(1, 128)] private int maximumActiveOverlays = 64;

        private readonly Dictionary<int, RECONDestructibleVisualBinding> bindingByKind =
            new Dictionary<int, RECONDestructibleVisualBinding>();
        private readonly Dictionary<Entity, GameObject> activeOverlays =
            new Dictionary<Entity, GameObject>();
        private static RECONDestructibleVisualRegistry instance;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogWarning("Duplicate RECONDestructibleVisualRegistry; disabling the newer instance.");
                enabled = false;
                return;
            }

            instance = this;
            bindingByKind.Clear();
            if (bindings == null) return;
            foreach (var binding in bindings)
            {
                if (binding == null || binding.kind < 1 || binding.kind > 4) continue;
                bindingByKind[binding.kind] = binding;
            }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            foreach (var pair in activeOverlays)
                if (pair.Value != null) Destroy(pair.Value);
            activeOverlays.Clear();
        }

        public static void PresentDamage(Entity entity, int kind, int stage,
            Vector3 position, Quaternion rotation, float scale)
        {
            if (instance == null || stage <= 0) return;
            var owner = instance;
            if (!owner.bindingByKind.TryGetValue(kind, out var binding) ||
                binding.damageStagePrefabs == null) return;

            int index = Mathf.Clamp(stage, 1, 3) - 1;
            if (index >= binding.damageStagePrefabs.Length ||
                binding.damageStagePrefabs[index] == null) return;

            owner.ReplaceOverlay(entity, binding.damageStagePrefabs[index],
                position, rotation, scale, owner.damageOverlayLifetime, binding);
        }

        public static void PresentDestroyed(Entity entity, int kind,
            Vector3 position, Quaternion rotation, float scale)
        {
            if (instance == null) return;
            var owner = instance;
            if (!owner.bindingByKind.TryGetValue(kind, out var binding) ||
                binding.destroyedOverlayPrefab == null)
            {
                owner.RemoveOverlay(entity);
                return;
            }

            owner.ReplaceOverlay(entity, binding.destroyedOverlayPrefab,
                position, rotation, scale, owner.destroyedOverlayLifetime, binding);
        }

        private void Update()
        {
            // Destroyed Unity objects compare equal to null; prune their entity keys so
            // timed-out overlays cannot permanently consume the scene-wide visual budget.
            var remove = new List<Entity>();
            foreach (var pair in activeOverlays)
                if (pair.Value == null) remove.Add(pair.Key);
            foreach (var entity in remove) activeOverlays.Remove(entity);
        }

        private void ReplaceOverlay(Entity entity, GameObject prefab, Vector3 position,
            Quaternion rotation, float scale, float lifetime, RECONDestructibleVisualBinding binding)
        {
            RemoveOverlay(entity);
            if (activeOverlays.Count >= Mathf.Clamp(maximumActiveOverlays, 1, 128) ||
                prefab == null) return;

            Quaternion localRotation = Quaternion.Euler(binding.localEulerAngles);
            Vector3 worldPosition = position + rotation * (binding.localOffset * scale);
            GameObject visual = Instantiate(prefab, worldPosition, rotation * localRotation);
            visual.name = "RECON Destructible Visual Overlay";
            visual.transform.localScale *= Mathf.Max(0.01f, scale);
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;

            activeOverlays[entity] = visual;
            if (lifetime > 0f) Destroy(visual, lifetime);
        }

        private void RemoveOverlay(Entity entity)
        {
            if (!activeOverlays.TryGetValue(entity, out var visual)) return;
            activeOverlays.Remove(entity);
            if (visual != null) Destroy(visual);
        }
    }
}
