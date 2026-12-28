#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RECON.EditorTools
{
    /// <summary>Builds modular, enterable multi-floor room shells from user-supplied licensed prefabs.</summary>
    public sealed class RECONBuildingInteriorGenerator : EditorWindow
    {
        [System.Serializable] private sealed class PropEntry { public GameObject prefab; public int count = 2; }
        private GameObject floorPrefab, wallPrefab, ceilingPrefab, doorPrefab, windowPrefab, stairPrefab;
        private readonly List<PropEntry> furniture = new List<PropEntry>();
        private Vector2 roomSize = new Vector2(12f, 10f);
        private float wallHeight = 3.2f, wallThickness = 0.22f, floorHeight = 3.35f;
        private int floors = 2, wallSegments = 6, windowEvery = 2, seed = 130707;
        private bool generateCeilings = true, replacePrevious;
        private string buildingName = "RECON_Enterable_Building";

        [MenuItem("RECON/World/Generate Enterable Building")]
        private static void Open()
        {
            var window = GetWindow<RECONBuildingInteriorGenerator>("RECON Building Builder");
            window.minSize = new Vector2(380f, 520f);
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Modular enterable building", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Assign modular prefabs sized to the dimensions below. Door prefabs should carry RECONDestructibleAuthoring (Kind 2) and a baked collider/Ghost setup if they are to be server-interactive.", MessageType.Info);
            buildingName = EditorGUILayout.TextField("Building root name", buildingName);
            floorPrefab = (GameObject)EditorGUILayout.ObjectField("Floor slab prefab", floorPrefab, typeof(GameObject), false);
            wallPrefab = (GameObject)EditorGUILayout.ObjectField("Wall segment prefab", wallPrefab, typeof(GameObject), false);
            ceilingPrefab = (GameObject)EditorGUILayout.ObjectField("Ceiling prefab", ceilingPrefab, typeof(GameObject), false);
            doorPrefab = (GameObject)EditorGUILayout.ObjectField("Door prefab", doorPrefab, typeof(GameObject), false);
            windowPrefab = (GameObject)EditorGUILayout.ObjectField("Window segment prefab", windowPrefab, typeof(GameObject), false);
            stairPrefab = (GameObject)EditorGUILayout.ObjectField("Stair prefab", stairPrefab, typeof(GameObject), false);
            EditorGUILayout.Space(6);
            roomSize = EditorGUILayout.Vector2Field("Room footprint (X/Z)", roomSize);
            wallHeight = EditorGUILayout.Slider("Wall height", wallHeight, 2.4f, 5f);
            wallThickness = EditorGUILayout.Slider("Wall thickness", wallThickness, 0.08f, 0.5f);
            floorHeight = EditorGUILayout.Slider("Floor-to-floor height", floorHeight, 2.8f, 5.5f);
            floors = EditorGUILayout.IntSlider("Number of floors", floors, 1, 5);
            wallSegments = EditorGUILayout.IntSlider("Wall segments per side", wallSegments, 3, 12);
            windowEvery = EditorGUILayout.IntSlider("Window frequency", windowEvery, 0, 5);
            seed = EditorGUILayout.IntField("Furniture seed", seed);
            generateCeilings = EditorGUILayout.Toggle("Generate ceilings", generateCeilings);
            replacePrevious = EditorGUILayout.Toggle("Replace same-named building", replacePrevious);
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Interior furniture prefabs", EditorStyles.boldLabel);
            for (int i = 0; i < furniture.Count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    furniture[i].prefab = (GameObject)EditorGUILayout.ObjectField(furniture[i].prefab, typeof(GameObject), false);
                    furniture[i].count = EditorGUILayout.IntSlider(furniture[i].count, 0, 12);
                    if (GUILayout.Button("−", GUILayout.Width(24))) { furniture.RemoveAt(i); i--; }
                }
            }
            if (GUILayout.Button("Add furniture prefab")) furniture.Add(new PropEntry());
            EditorGUILayout.Space(8);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                if (GUILayout.Button("GENERATE BUILDING INTERIOR", GUILayout.Height(38))) Generate();
        }

        private void Generate()
        {
            if (floorPrefab == null || wallPrefab == null || doorPrefab == null)
            {
                EditorUtility.DisplayDialog("Missing modular prefabs", "Floor, wall and door prefabs are required. Window, ceiling, stairs and furniture are optional.", "OK");
                return;
            }
            if (roomSize.x < 4f || roomSize.y < 4f || string.IsNullOrWhiteSpace(buildingName)) return;
            var existing = GameObject.Find(buildingName);
            if (existing != null && !replacePrevious)
            {
                EditorUtility.DisplayDialog("Building exists", "Enable Replace same-named building to rebuild it.", "OK");
                return;
            }
            if (existing != null) Undo.DestroyObjectImmediate(existing);

            Transform anchor = Selection.activeTransform;
            Vector3 origin = anchor != null && anchor.name.StartsWith("POI_") ? anchor.position : Vector3.zero;
            var root = new GameObject(buildingName);
            Undo.RegisterCreatedObjectUndo(root, "Generate RECON building");
            root.transform.position = origin;
            var shell = new GameObject("Shell_and_Floors").transform;
            shell.SetParent(root.transform, false);
            var interior = new GameObject("Interior_Props").transform;
            interior.SetParent(root.transform, false);
            var savedRandom = Random.state;
            Random.InitState(seed);
            try
            {
                for (int level = 0; level < floors; level++)
                {
                    float y = level * floorHeight;
                    Place(floorPrefab, shell, new Vector3(0f, y, 0f), Quaternion.identity, "Floor_" + level);
                    if (generateCeilings && ceilingPrefab != null && level < floors - 1)
                        Place(ceilingPrefab, shell, new Vector3(0f, y + wallHeight, 0f), Quaternion.identity, "Ceiling_" + level);
                    BuildPerimeter(shell, level, y);
                    PlaceFurniture(interior, y, level);
                    if (level < floors - 1 && stairPrefab != null)
                        Place(stairPrefab, interior, new Vector3(-roomSize.x * 0.32f, y, -roomSize.y * 0.28f), Quaternion.identity, "Stairs_" + level);
                }
            }
            finally { Random.state = savedRandom; }

            var entry = new GameObject("Entry_Interaction_Anchor");
            entry.transform.SetParent(root.transform, false);
            entry.transform.localPosition = new Vector3(0f, 0f, -roomSize.y * 0.5f - 1f);
            entry.transform.localRotation = Quaternion.identity;
            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorUtility.DisplayDialog("Building generated", "Review prefab pivots, wall thickness, openings, collision and navmesh. Confirm the door prefab is configured for server-authoritative interaction before using it in online matches.", "OK");
        }

        private void BuildPerimeter(Transform parent, int floor, float y)
        {
            // Four complete sides. The entrance opening is centered on the south/front side.
            for (int side = 0; side < 4; side++)
            {
                bool runsAlongX = side < 2;
                float length = runsAlongX ? roomSize.x : roomSize.y;
                float segmentLength = length / wallSegments;
                for (int i = 0; i < wallSegments; i++)
                {
                    bool frontEntrance = side == 0 && i == wallSegments / 2;
                    bool windowSlot = !frontEntrance && windowPrefab != null && windowEvery > 0 &&
                        i > 0 && i < wallSegments - 1 && i % windowEvery == 0;
                    Vector3 position;
                    Quaternion rotation;
                    if (runsAlongX)
                    {
                        float z = side == 0 ? -roomSize.y * 0.5f : roomSize.y * 0.5f;
                        float x = -roomSize.x * 0.5f + (i + 0.5f) * segmentLength;
                        position = new Vector3(x, y, z);
                        rotation = Quaternion.identity;
                    }
                    else
                    {
                        float x = side == 2 ? -roomSize.x * 0.5f : roomSize.x * 0.5f;
                        float z = -roomSize.y * 0.5f + (i + 0.5f) * segmentLength;
                        position = new Vector3(x, y, z);
                        rotation = Quaternion.Euler(0f, 90f, 0f);
                    }

                    if (frontEntrance)
                        Place(doorPrefab, parent, position, rotation, "Door_F" + floor);
                    else
                    {
                        GameObject prefab = windowSlot ? windowPrefab : wallPrefab;
                        Place(prefab, parent, position, rotation,
                            (windowSlot ? "Window" : "Wall") + "_S" + side + "_F" + floor + "_" + i);
                    }
                }
            }
        }

        private void PlaceFurniture(Transform parent, float floorY, int floor)
        {
            foreach (var entry in furniture)
            {
                if (entry.prefab == null) continue;
                for (int i = 0; i < entry.count; i++)
                {
                    float x = Random.Range(-roomSize.x * 0.34f, roomSize.x * 0.34f);
                    float z = Random.Range(-roomSize.y * 0.30f, roomSize.y * 0.30f);
                    Place(entry.prefab, parent, new Vector3(x, floorY, z),
                        Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), "Furniture_F" + floor);
                }
            }
        }

        private static void Place(GameObject prefab, Transform parent, Vector3 localPosition, Quaternion localRotation, string label)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.gameObject.scene);
            if (instance == null) return;
            Undo.RegisterCreatedObjectUndo(instance, "Place RECON " + label);
            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = localPosition;
            instance.transform.localRotation = localRotation;
            instance.name = "RECON_" + label;
        }
    }
}
#endif
