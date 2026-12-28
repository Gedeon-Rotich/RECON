#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RECON.EditorTools
{
    /// <summary>
    /// Generates a deterministic, editable terrain and road/POI blockout.
    /// It intentionally uses no third-party assets; art dressing is a separate pass.
    /// </summary>
    public sealed class RECONWorldBlockoutGenerator : EditorWindow
    {
        private int seed = 130707;
        private int resolution = 513;
        private float worldSize = 2000f;
        private float maxElevation = 180f;
        private float baseFrequency = 2.2f;
        private float roadWidth = 12f;
        private bool createPoiAnchors = true;
        private bool replacePreviousGeneratedWorld;

        [MenuItem("RECON/World/Generate Terrain and Road Blockout")]
        private static void Open()
        {
            var window = GetWindow<RECONWorldBlockoutGenerator>("RECON World Builder");
            window.minSize = new Vector2(360f, 330f);
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("RECON World Blockout", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Creates an editable 2 km-class terrain, one terrain-following road and named POI anchors. This is a gameplay blockout, not finished photorealistic art.", MessageType.Info);
            seed = EditorGUILayout.IntField("Deterministic seed", seed);
            resolution = EditorGUILayout.IntPopup("Heightmap resolution", resolution,
                new[] { "257", "513", "1025" }, new[] { 257, 513, 1025 });
            worldSize = EditorGUILayout.Slider("World width / depth (m)", worldSize, 800f, 4000f);
            maxElevation = EditorGUILayout.Slider("Maximum elevation (m)", maxElevation, 60f, 400f);
            baseFrequency = EditorGUILayout.Slider("Terrain frequency", baseFrequency, 0.5f, 5f);
            roadWidth = EditorGUILayout.Slider("Main road width (m)", roadWidth, 6f, 24f);
            createPoiAnchors = EditorGUILayout.Toggle("Create POI anchors", createPoiAnchors);
            replacePreviousGeneratedWorld = EditorGUILayout.Toggle("Replace previous generated world", replacePreviousGeneratedWorld);
            EditorGUILayout.Space(10);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
            {
                if (GUILayout.Button("GENERATE WORLD BLOCKOUT", GUILayout.Height(38)))
                    Generate();
            }
            EditorGUILayout.HelpBox("Generated assets are stored under Assets/RECONGenerated/World. Save the scene after reviewing the result.", MessageType.None);
        }

        private void Generate()
        {
            const string root = "Assets/RECONGenerated";
            const string folder = root + "/World";
            EnsureFolder(root);
            EnsureFolder(folder);

            var existing = GameObject.Find("RECON_Generated_World");
            if (existing != null && !replacePreviousGeneratedWorld)
            {
                EditorUtility.DisplayDialog("World already exists",
                    "A RECON_Generated_World root already exists. Enable Replace previous generated world to rebuild it.", "OK");
                return;
            }
            if (existing != null) Undo.DestroyObjectImmediate(existing);

            var data = new TerrainData
            {
                heightmapResolution = resolution,
                size = new Vector3(worldSize, maxElevation, worldSize)
            };
            data.SetHeights(0, 0, BuildHeights(resolution, seed, baseFrequency));
            string terrainPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/RECON_Terrain.asset");
            AssetDatabase.CreateAsset(data, terrainPath);

            var rootObject = new GameObject("RECON_Generated_World");
            Undo.RegisterCreatedObjectUndo(rootObject, "Generate RECON world");
            var terrainObject = Terrain.CreateTerrainGameObject(data);
            terrainObject.name = "RECON_Main_Terrain";
            terrainObject.transform.SetParent(rootObject.transform, false);
            terrainObject.transform.position = new Vector3(-worldSize * 0.5f, 0f, -worldSize * 0.5f);
            var terrain = terrainObject.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 5f;
            terrain.basemapDistance = 1000f;

            CreateMainRoad(rootObject.transform, terrain, data, folder, roadWidth);
            if (createPoiAnchors) CreatePoiAnchors(rootObject.transform, terrain, data);
            Selection.activeGameObject = rootObject;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            EditorUtility.DisplayDialog("RECON world generated",
                "Terrain, road mesh and POI anchors have been created. Add licensed terrain layers, foliage, buildings, water, colliders and lighting before calling the map production-ready.", "OK");
        }

        private static float[,] BuildHeights(int size, int seedValue, float frequency)
        {
            var heights = new float[size, size];
            float offsetX = seedValue * 0.0137f;
            float offsetZ = seedValue * 0.0271f;
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)(size - 1);
                float v = z / (float)(size - 1);
                float broad = Fractal(u * frequency + offsetX, v * frequency + offsetZ, 5, 2.0f, 0.52f);
                float detail = Fractal(u * frequency * 4.3f + offsetZ, v * frequency * 4.3f + offsetX, 4, 2.1f, 0.48f);
                float ridgeNoise = 1f - Mathf.Abs(Fractal(u * frequency * 1.7f + 17.3f + offsetX,
                    v * frequency * 1.7f + 9.1f + offsetZ, 4, 2f, 0.5f) * 2f - 1f);
                float ridge = Mathf.Pow(Mathf.Clamp01(ridgeNoise), 2.2f);
                float edgeFade = Mathf.SmoothStep(0f, 0.12f, Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v)));
                float elevation = 0.08f + broad * 0.48f + detail * 0.12f + ridge * 0.22f;
                heights[z, x] = Mathf.Clamp01(elevation * edgeFade + 0.035f);
            }
            return heights;
        }

        private static float Fractal(float x, float z, int octaves, float lacunarity, float persistence)
        {
            float sum = 0f, amplitude = 1f, total = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Mathf.PerlinNoise(x, z) * amplitude;
                total += amplitude;
                amplitude *= persistence;
                x *= lacunarity;
                z *= lacunarity;
            }
            return total > 0f ? sum / total : 0f;
        }

        private static void CreateMainRoad(Transform parent, Terrain terrain, TerrainData data, string folder, float width)
        {
            const int segments = 320;
            var vertices = new Vector3[(segments + 1) * 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[segments * 6];
            float size = data.size.x;
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float x = Mathf.Lerp(size * 0.035f, size * 0.965f, t);
                float z = size * (0.5f + Mathf.Sin(t * Mathf.PI * 2f) * 0.105f + Mathf.Sin(t * Mathf.PI * 5f) * 0.025f);
                float dx = size * 0.93f;
                float dz = size * (0.105f * Mathf.PI * 2f * Mathf.Cos(t * Mathf.PI * 2f) +
                    0.025f * Mathf.PI * 5f * Mathf.Cos(t * Mathf.PI * 5f));
                Vector2 side = new Vector2(-dz, dx).normalized * (width * 0.5f);
                for (int edge = 0; edge < 2; edge++)
                {
                    float sign = edge == 0 ? -1f : 1f;
                    float px = Mathf.Clamp(x + side.x * sign, 1f, size - 1f);
                    float pz = Mathf.Clamp(z + side.y * sign, 1f, size - 1f);
                    float height = data.GetInterpolatedHeight(px / size, pz / size) + 0.22f;
                    int index = i * 2 + edge;
                    vertices[index] = new Vector3(px, height, pz);
                    uv[index] = new Vector2(t * 30f, edge);
                }
                if (i < segments)
                {
                    int a = i * 2;
                    int b = a + 1;
                    int c = a + 2;
                    int d = a + 3;
                    int tri = i * 6;
                    triangles[tri] = a; triangles[tri + 1] = c; triangles[tri + 2] = b;
                    triangles[tri + 3] = b; triangles[tri + 4] = c; triangles[tri + 5] = d;
                }
            }

            var mesh = new Mesh { name = "RECON_MainRoad_Mesh", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            string meshPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/RECON_MainRoad.asset");
            AssetDatabase.CreateAsset(mesh, meshPath);

            var road = new GameObject("RECON_Main_Road");
            road.transform.SetParent(parent, false);
            var filter = road.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = road.AddComponent<MeshRenderer>();
            var collider = road.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ??
                Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            if (shader != null)
            {
                var material = new Material(shader) { name = "RECON_Road_Blockout_Material" };
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", new Color(0.12f, 0.13f, 0.14f));
                if (material.HasProperty("_Color")) material.SetColor("_Color", new Color(0.12f, 0.13f, 0.14f));
                string materialPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/RECON_Road_Blockout.mat");
                AssetDatabase.CreateAsset(material, materialPath);
                renderer.sharedMaterial = material;
            }
            else Debug.LogWarning("RECON road mesh was created without a material. Assign one compatible with the active render pipeline.");
        }

        private static void CreatePoiAnchors(Transform parent, Terrain terrain, TerrainData data)
        {
            string[] names = { "North Ridge", "East Settlement", "South Quarry", "West Outpost" };
            Vector2[] positions = { new Vector2(0.5f, 0.84f), new Vector2(0.82f, 0.52f),
                new Vector2(0.5f, 0.17f), new Vector2(0.18f, 0.48f) };
            for (int i = 0; i < names.Length; i++)
            {
                float x = positions[i].x * data.size.x;
                float z = positions[i].y * data.size.z;
                float y = data.GetInterpolatedHeight(positions[i].x, positions[i].y);
                var marker = new GameObject("POI_" + names[i].Replace(" ", "_"));
                marker.transform.SetParent(parent, false);
                marker.transform.localPosition = new Vector3(x, y, z);
                marker.tag = "Untagged";
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace("\\", "/");
            string name = System.IO.Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
#endif
