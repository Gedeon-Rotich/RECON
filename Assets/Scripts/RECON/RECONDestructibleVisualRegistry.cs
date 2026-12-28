using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

namespace RECON
{
    [Serializable]
    public sealed class RECONDestructibleVisualBinding
    {
        [Range(1, 4)] public int kind = 1;
        [Tooltip("Complete intact visual mesh prefab. Use a logic-only Ghost prefab when this proxy renderer is enabled.")]
        public GameObject intactVisualPrefab;
        [Tooltip("Complete replacement meshes for light, heavy and critical damage, in that order.")]
        public GameObject[] damageStageVisualPrefabs = new GameObject[3];
        [Tooltip("Complete broken mesh. Model a real opening in the geometry for breached walls or shattered windows.")]
        public GameObject destroyedVisualPrefab;
        public Vector3 localOffset;
        public Vector3 localEulerAngles;
    }

    /// <summary>
    /// Client-only mesh-state proxy for destructible Ghosts. The Ghost remains authoritative
    /// for health and collision; this registry renders the supplied visual prefab for each state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONDestructibleVisualRegistry : MonoBehaviour
    {
        [SerializeField] private RECONDestructibleVisualBinding[] bindings =
            Array.Empty<RECONDestructibleVisualBinding>();
        [SerializeField, Range(1, 512)] private int maximumActiveVisuals = 256;

        private readonly Dictionary<int, RECONDestructibleVisualBinding> bindingByKind =
            new Dictionary<int, RECONDestructibleVisualBinding>();
        private readonly Dictionary<Entity, GameObject> activeVisuals =
            new Dictionary<Entity, GameObject>();
        private readonly Dictionary<Entity, int> activeStages =
            new Dictionary<Entity, int>();
        private readonly HashSet<Entity> seenEntities = new HashSet<Entity>();
        private readonly List<Entity> staleEntities = new List<Entity>();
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
            foreach (var pair in activeVisuals)
                if (pair.Value != null) Destroy(pair.Value);
            activeVisuals.Clear();
            activeStages.Clear();
            seenEntities.Clear();
            staleEntities.Clear();
        }

        public static void PresentInitial(Entity entity, int kind, int damageStage,
            bool destroyed, Vector3 position, Quaternion rotation, float scale)
        {
            if (instance == null) return;
            instance.PresentState(entity, kind, destroyed ? 4 : Mathf.Clamp(damageStage, 0, 3),
                position, rotation, scale);
        }

        public static void PresentDamage(Entity entity, int kind, int stage,
            Vector3 position, Quaternion rotation, float scale)
        {
            if (instance == null || stage <= 0) return;
            instance.PresentState(entity, kind, Mathf.Clamp(stage, 1, 3),
                position, rotation, scale);
        }

        public static void PresentDestroyed(Entity entity, int kind,
            Vector3 position, Quaternion rotation, float scale)
        {
            if (instance == null) return;
            instance.PresentState(entity, kind, 4, position, rotation, scale);
        }

        public static void BeginFrame()
        {
            if (instance != null) instance.seenEntities.Clear();
        }

        public static void MarkSeen(Entity entity)
        {
            if (instance != null) instance.seenEntities.Add(entity);
        }

        public static void EndFrame()
        {
            if (instance == null) return;
            var owner = instance;
            owner.staleEntities.Clear();
            foreach (var pair in owner.activeVisuals)
                if (!owner.seenEntities.Contains(pair.Key)) owner.staleEntities.Add(pair.Key);
            foreach (var entity in owner.staleEntities) owner.RemoveVisual(entity);
        }

        private void PresentState(Entity entity, int kind, int stage,
            Vector3 position, Quaternion rotation, float scale)
        {
            if (!bindingByKind.TryGetValue(kind, out var binding)) return;
            if (activeStages.TryGetValue(entity, out int currentStage) && currentStage == stage &&
                activeVisuals.TryGetValue(entity, out var currentVisual) && currentVisual != null)
            {
                currentVisual.transform.SetPositionAndRotation(
                    position + rotation * (binding.localOffset * scale),
                    rotation * Quaternion.Euler(binding.localEulerAngles));
                currentVisual.transform.localScale = Vector3.one * Mathf.Max(0.01f, scale);
                return;
            }

            GameObject prefab = stage == 4 ? binding.destroyedVisualPrefab :
                stage == 0 ? binding.intactVisualPrefab :
                binding.damageStageVisualPrefabs != null &&
                stage - 1 < binding.damageStageVisualPrefabs.Length
                    ? binding.damageStageVisualPrefabs[stage - 1] : null;

            // Missing stage art falls back to the nearest supplied lower stage, then intact art.
            if (prefab == null && stage >= 3 && binding.damageStageVisualPrefabs != null &&
                binding.damageStageVisualPrefabs.Length > 0)
                prefab = binding.damageStageVisualPrefabs[Mathf.Min(2, binding.damageStageVisualPrefabs.Length - 1)];
            if (prefab == null && stage >= 1) prefab = binding.intactVisualPrefab;
            if (prefab == null)
            {
                RemoveVisual(entity);
                return;
            }

            RemoveVisual(entity);
            if (activeVisuals.Count >= Mathf.Clamp(maximumActiveVisuals, 1, 512)) return;

            GameObject visual = Instantiate(prefab,
                position + rotation * (binding.localOffset * scale),
                rotation * Quaternion.Euler(binding.localEulerAngles));
            visual.name = $"RECON Destructible {kind} Visual Stage {stage}";
            visual.transform.localScale = Vector3.one * Mathf.Max(0.01f, scale);

            // These are render-only proxies, never physics or gameplay objects.
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            foreach (var body in visual.GetComponentsInChildren<Rigidbody>(true))
                body.isKinematic = true;

            activeVisuals[entity] = visual;
            activeStages[entity] = stage;
        }

        private void Update()
        {
            staleEntities.Clear();
            foreach (var pair in activeVisuals)
                if (pair.Value == null) staleEntities.Add(pair.Key);
            foreach (var entity in staleEntities) RemoveVisual(entity);
        }

        private void RemoveVisual(Entity entity)
        {
            if (activeVisuals.TryGetValue(entity, out var visual) && visual != null)
                Destroy(visual);
            activeVisuals.Remove(entity);
            activeStages.Remove(entity);
        }
    }
}
