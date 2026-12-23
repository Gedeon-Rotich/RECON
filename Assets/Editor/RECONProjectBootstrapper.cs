#if UNITY_EDITOR
using System.IO;
using RECON;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RECON.EditorTools
{
    /// <summary>
    /// Generates a minimal, clearly-labelled local prototype scene and player prefab.
    /// This is an Editor utility; it does not create network-authoritative gameplay.
    /// </summary>
    public static class RECONProjectBootstrapper
    {
        private const string SceneFolder = "Assets/Scenes";
        private const string PrefabFolder = "Assets/Prefabs";
        private const string PlayerPrefabPath = PrefabFolder + "/RECON_Player_Prototype.prefab";
        private const string ScenePath = SceneFolder + "/RECON_Bootstrap.unity";

        [MenuItem("RECON/Setup/Create Bootstrap Scene and Player Prefab")]
        public static void CreateBootstrapProject()
        {
            EnsureFolder("Assets", "Scenes");
            EnsureFolder("Assets", "Prefabs");
            EnsureFolder("Assets", "Settings");
            EnsureFolder("Assets", "UI");

            GameObject player = CreatePlayerPrefab();
            CreateBootstrapScene(player);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorUtility.DisplayDialog(
                "RECON bootstrap created",
                "Created RECON_Player_Prototype.prefab and RECON_Bootstrap.unity.\n\n" +
                "This is a local prototype setup. Network ownership, ECS Ghosts, " +
                "mobile HUD and production assets are not configured yet.",
                "OK");
        }

        private static GameObject CreatePlayerPrefab()
        {
            GameObject root = new GameObject("RECON_Player_Prototype");
            root.tag = "Player";
            root.transform.position = Vector3.zero;

            CharacterController characterController = root.AddComponent<CharacterController>();
            characterController.height = 1.8f;
            characterController.radius = 0.35f;
            characterController.center = new Vector3(0f, 0.9f, 0f);
            characterController.stepOffset = 0.3f;
            characterController.slopeLimit = 45f;

            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            visual.name = "PlayerVisual";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            visual.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            Collider visualCollider = visual.GetComponent<Collider>();
            if (visualCollider != null)
                Object.DestroyImmediate(visualCollider);

            root.AddComponent<CharacterAnimationController>();
            PlayerMotor motor = root.AddComponent<PlayerMotor>();
            root.AddComponent<PlayerHealth>();
            root.AddComponent<WeaponInventory>();
            GameObject weaponObject = new GameObject("Prototype_AR01");
            weaponObject.transform.SetParent(root.transform, false);
            WeaponController weapon = weaponObject.AddComponent<WeaponController>();
            root.AddComponent<PlayerRespawnController>();

            GameObject cameraObject = new GameObject("PlayerCamera");
            cameraObject.transform.SetParent(root.transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 1.55f, 0f);
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            cameraObject.AddComponent<AudioListener>();
            CameraPerspectiveController perspective =
                cameraObject.AddComponent<CameraPerspectiveController>();

            GameObject eyeAnchor = new GameObject("FirstPersonAnchor");
            eyeAnchor.transform.SetParent(root.transform, false);
            eyeAnchor.transform.localPosition = new Vector3(0f, 1.62f, 0.08f);

            SetObjectReference(perspective, "playerRoot", root.transform);
            SetObjectReference(perspective, "playerVisualRoot", visual.transform);
            SetObjectReference(perspective, "firstPersonAnchor", eyeAnchor.transform);
            SetObjectReference(weapon, "playerCamera", camera);
            SetArrayElementReference(root.GetComponent<WeaponInventory>(), "weapons", 0, weapon);
            motor.cameraTransform = cameraObject.transform;

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);
            return AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        }

        private static void CreateBootstrapScene(GameObject playerPrefab)
        {
            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Prototype_Ground";
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = new Vector3(20f, 1f, 20f);

            GameObject lightObject = new GameObject("Directional Light");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            GameObject matchObject = new GameObject("MatchManager");
            matchObject.AddComponent<MatchManager>();
            // Clears one-frame touch requests after gameplay Update methods run.
            matchObject.AddComponent<MobileInputUpdater>();

            GameObject spawnObject = new GameObject("PlayerSpawnPoint");
            spawnObject.transform.position = new Vector3(0f, 0.1f, 0f);

            if (playerPrefab != null)
            {
                GameObject playerInstance = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
                PlayerRespawnController respawn = playerInstance.GetComponent<PlayerRespawnController>();
                if (respawn != null)
                {
                    SetObjectReference(respawn, "matchManager", matchObject.GetComponent<MatchManager>());
                    SetArrayElementReference(respawn, "spawnPoints", 0, spawnObject.transform);
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };
        }

        private static void SetObjectReference(
            Object target,
            string propertyName,
            Object value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property == null)
            {
                Debug.LogWarning("Could not find serialized field: " + propertyName);
                return;
            }

            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArrayElementReference(
            Object target,
            string propertyName,
            int index,
            Object value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty array = serialized.FindProperty(propertyName);
            if (array == null || !array.isArray || index < 0)
            {
                Debug.LogWarning("Could not assign array field: " + propertyName);
                return;
            }

            if (index >= array.arraySize)
                array.arraySize = index + 1;

            array.GetArrayElementAtIndex(index).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string parent, string child)
        {
            string path = parent + "/" + child;
            if (!AssetDatabase.IsValidFolder(path))
                AssetDatabase.CreateFolder(parent, child);
        }
    }
}
#endif
