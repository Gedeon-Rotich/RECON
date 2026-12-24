#if UNITY_EDITOR
using RECON;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RECON.EditorTools
{
    public static class RECONLobbyHUDBuilder
    {
        private const string PrefabPath = "Assets/Prefabs/RECON_LobbyHUD.prefab";

        [MenuItem("RECON/Lobby/Create Lobby UI")]
        public static void CreateLobbyUI()
        {
            EnsureFolder("Assets", "Prefabs");

            GameObject canvasObject = new GameObject(
                "RECON_LobbyHUD",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasObject.AddComponent<RECONLobbyHUD>();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(canvasObject, PrefabPath);
            Object.DestroyImmediate(canvasObject);

            RECONLobbyManager lobbyManager = Object.FindFirstObjectByType<RECONLobbyManager>();
            if (lobbyManager == null)
            {
                GameObject manager = new GameObject("RECON_LobbyManager");
                lobbyManager = manager.AddComponent<RECONLobbyManager>();
                Undo.RegisterCreatedObjectUndo(manager, "Create RECON Lobby Manager");
            }

            if (lobbyManager.GetComponent<RECONMultiplayerServicesBridge>() == null)
                Undo.AddComponent<RECONMultiplayerServicesBridge>(lobbyManager.gameObject);

            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                GameObject eventSystem = new GameObject(
                    "EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                Undo.RegisterCreatedObjectUndo(eventSystem, "Create RECON EventSystem");
            }

            GameObject existing = GameObject.Find("RECON_LobbyHUD");
            if (existing != null)
                Object.DestroyImmediate(existing);

            if (prefab != null)
                PrefabUtility.InstantiatePrefab(prefab);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorUtility.DisplayDialog(
                "RECON lobby UI created",
                "Created Assets/Prefabs/RECON_LobbyHUD.prefab and added it to the active scene.\n\n" +
                "Assign and configure CharacterSelectionManager and its operator prefabs " +
                "on the lobby manager before testing operator previews.",
                "OK");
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
