#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RECON.EditorTools
{
    /// <summary>Prefab-driven environment dressing. Uses Terrain tree instances for scalable vegetation.</summary>
    public sealed class RECONEnvironmentDressingTool : EditorWindow
    {
        private GameObject treePrefab;
        private GameObject rockPrefab;
        private GameObject buildingPrefab;
        private int seed = 130707;
        private int treeCount = 1800;
        private int rockCount = 90;
        private float roadClearance = 28f;
        private float poiClearance = 95f;
        private float maxTreeSlope = 32f;
        private bool clearExistingTrees;
        private bool replaceExistingDressing;

        [MenuItem("RECON/World/Dress Terrain with Prefabs")]
        private static void Open()
        {
            var window = GetWindow<RECONEnvironmentDressingTool>("RECON World Dressing");
            window.minSize = new Vector2(360f, 360f);
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Prefab-driven world dressing", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Assign licensed, optimized assets. Trees use Unity Terrain tree instances; rocks and POI buildings use prefab instances. No placeholder trees are fabricated.", MessageType.Info);
            treePrefab = (GameObject)EditorGUILayout.ObjectField("Tree prefab", treePrefab, typeof(GameObject), false);
            rockPrefab = (GameObject)EditorGUILayout.ObjectField("Rock prefab", rockPrefab, typeof(GameObject), false);
            buildingPrefab = (GameObject)EditorGUILayout.ObjectField("POI building prefab", buildingPrefab, typeof(GameObject), false);
            EditorGUILayout.Space(6);
            seed = EditorGUILayout.IntField("Deterministic seed", seed);
            treeCount = EditorGUILayout.IntSlider("Tree instances", treeCount, 0, 12000);
            rockCount = EditorGUILayout.IntSlider("Rock instances", rockCount, 0, 500);
            roadClearance = EditorGUILayout.Slider("Road clearance (m)", roadClearance, 8f, 80f);
            poiClearance = EditorGUILayout.Slider("POI clearance (m)", poiClearance, 30f, 220f);
            maxTreeSlope = EditorGUILayout.Slider("Maximum tree slope", maxTreeSlope, 5f, 50f);
            clearExistingTrees = EditorGUILayout.Toggle("Clear existing terrain trees", clearExistingTrees);
            replaceExistingDressing = EditorGUILayout.Toggle("Replace previous generated dressing", replaceExistingDressing);
            EditorGUILayout.Space(8);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                if (GUILayout.Button("GENERATE ENVIRONMENT DRESSING", GUILayout.Height(38))) Generate();
            EditorGUILayout.HelpBox("Run after generating terrain. Missing prefab slots are skipped. Test density, LODs and draw calls on the target Android phone.", MessageType.None);
        }

        private void Generate()
        {
            var terrain = FindObjectOfType<Terrain>();
            if (terrain == null || terrain.terrainData == null)
            {
                EditorUtility.DisplayDialog("Terrain not found", "Generate the RECON terrain first.", "OK");
                return;
            }
            const string rootName = "RECON_Environment_Dressing";
            var oldRoot = GameObject.Find(rootName);
            if (oldRoot != null && !replaceExistingDressing)
            {
                EditorUtility.DisplayDialog("Dressing already exists", "Enable Replace previous generated dressing to rebuild rock and building instances.", "OK");
                return;
            }
            if (oldRoot != null) Undo.DestroyObjectImmediate(oldRoot);
            var root = new GameObject(rootName);
            Undo.RegisterCreatedObjectUndo(root, "Generate RECON environment dressing");
            root.transform.SetParent(terrain.transform.parent, false);

            var data = terrain.terrainData;
            var savedRandom = Random.state;
            Random.InitState(seed);
            try
            {
                if (treePrefab != null && treeCount > 0) ScatterTrees(terrain, data);
                if (rockPrefab != null && rockCount > 0) ScatterRocks(terrain, data, root.transform);
                if (buildingPrefab != null) PlacePoiBuildings(terrain, data, root.transform);
            }
            finally { Random.state = savedRandom; }

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorUtility.DisplayDialog("Environment dressing generated",
                "Prefab-based dressing is placed. Assign high-quality PBR assets, verify scale/colliders/LODs, and profile mobile performance.", "OK");
        }

        private void ScatterTrees(Terrain terrain, TerrainData data)
        {
            var prototypes = new List<TreePrototype>(data.treePrototypes);
            int prototypeIndex = prototypes.FindIndex(p => p.prefab == treePrefab);
            if (prototypeIndex < 0)
            {
                prototypeIndex = prototypes.Count;
                prototypes.Add(new TreePrototype { prefab = treePrefab, bendFactor = 0.15f });
                data.treePrototypes = prototypes.ToArray();
            }
            var instances = new List<TreeInstance>();
            if (!clearExistingTrees) instances.AddRange(data.treeInstances);
            int accepted = 0, attempts = Mathf.Max(treeCount * 8, 100);
            Vector3 size = data.size;
            for (int i = 0; i < attempts && accepted < treeCount; i++)
            {
                float u = Random.Range(0.015f, 0.985f);
                float v = Random.Range(0.015f, 0.985f);
                float slope = data.GetSteepness(u, v);
                if (slope > maxTreeSlope || NearRoad(u, v, size.x, roadClearance) || NearPoi(u, v, size.x, size.z, poiClearance)) continue;
                float height = data.GetInterpolatedHeight(u, v);
                if (height < 1.5f) continue;
                float scale = Random.Range(0.78f, 1.28f);
                instances.Add(new TreeInstance
                {
                    position = new Vector3(u, height / Mathf.Max(1f, size.y), v),
                    prototypeIndex = prototypeIndex,
                    widthScale = scale,
                    heightScale = scale * Random.Range(0.9f, 1.25f),
                    color = Color.white,
                    lightmapColor = Color.white,
                    rotation = Random.Range(0f, Mathf.PI * 2f)
                });
                accepted++;
            }
            data.SetTreeInstances(instances.ToArray(), true);
            data.RefreshPrototypes();
            EditorUtility.SetDirty(data);
            if (accepted < treeCount) Debug.LogWarning($"RECON: placed {accepted}/{treeCount} trees. Terrain slope/road/POI exclusions limited placement.");
        }

        private void ScatterRocks(Terrain terrain, TerrainData data, Transform parent)
        {
            var group = new GameObject("Generated_Rocks");
            group.transform.SetParent(parent, false);
            Vector3 size = data.size;
            int accepted = 0, attempts = Mathf.Max(rockCount * 10, 100);
            for (int i = 0; i < attempts && accepted < rockCount; i++)
            {
                float u = Random.Range(0.02f, 0.98f), v = Random.Range(0.02f, 0.98f);
                if (NearRoad(u, v, size.x, roadClearance * 0.65f) || NearPoi(u, v, size.x, size.z, poiClearance * 0.55f)) continue;
                float slope = data.GetSteepness(u, v);
                if (slope > 48f) continue;
                float y = data.GetInterpolatedHeight(u, v);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(rockPrefab, terrain.gameObject.scene);
                if (instance == null) continue;
                Undo.RegisterCreatedObjectUndo(instance, "Place RECON rock");
                instance.name = "RECON_Rock";
                instance.transform.SetParent(group.transform, true);
                instance.transform.position = terrain.transform.position + new Vector3(u * size.x, y, v * size.z);
                instance.transform.rotation = Quaternion.Euler(Random.Range(-8f, 8f), Random.Range(0f, 360f), Random.Range(-8f, 8f));
                float scale = Random.Range(0.65f, 1.5f);
                instance.transform.localScale *= scale;
                accepted++;
            }
        }

        private void PlacePoiBuildings(Terrain terrain, TerrainData data, Transform parent)
        {
            var anchors = GameObject.FindObjectsOfType<Transform>();
            foreach (var anchor in anchors)
            {
                if (!anchor.name.StartsWith("POI_")) continue;
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(buildingPrefab, terrain.gameObject.scene);
                if (instance == null) continue;
                Undo.RegisterCreatedObjectUndo(instance, "Place RECON POI building");
                instance.name = "RECON_Building_" + anchor.name.Substring(4);
                instance.transform.SetParent(parent, true);
                instance.transform.position = anchor.position;
                instance.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            }
        }

        private static bool NearRoad(float u, float v, float width, float clearance)
        {
            float best = float.MaxValue;
            for (int i = 0; i <= 100; i++)
            {
                float t = i / 100f;
                float roadU = Mathf.Lerp(0.035f, 0.965f, t);
                float roadV = 0.5f + Mathf.Sin(t * Mathf.PI * 2f) * 0.105f + Mathf.Sin(t * Mathf.PI * 5f) * 0.025f;
                float dx = (u - roadU) * width;
                float dz = (v - roadV) * width;
                best = Mathf.Min(best, dx * dx + dz * dz);
            }
            return best < clearance * clearance;
        }

        private static bool NearPoi(float u, float v, float width, float depth, float clearance)
        {
            Vector2[] points = { new Vector2(0.5f, 0.84f), new Vector2(0.82f, 0.52f),
                new Vector2(0.5f, 0.17f), new Vector2(0.18f, 0.48f) };
            foreach (var p in points)
            {
                float dx = (u - p.x) * width, dz = (v - p.y) * depth;
                if (dx * dx + dz * dz < clearance * clearance) return true;
            }
            return false;
        }
    }
}
#endif
