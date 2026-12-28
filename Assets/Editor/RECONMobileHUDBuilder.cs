#if UNITY_EDITOR
using RECON;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RECON.EditorTools
{
    /// <summary>
    /// Generates a reusable touch HUD prefab and places it in the active scene.
    /// The HUD is a local-input prototype and is not a production UI skin.
    /// </summary>
    public static class RECONMobileHUDBuilder
    {
        private const string PrefabPath = "Assets/Prefabs/RECON_MobileHUD.prefab";

        [MenuItem("RECON/UI/Create Mobile HUD")]
        public static void CreateMobileHud()
        {
            EnsureFolder("Assets", "Prefabs");

            GameObject canvasObject = new GameObject(
                "RECON_MobileHUD",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = false;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            RectTransform lookRect = CreateRect("CameraLookArea", canvasObject.transform);
            Stretch(lookRect, new Vector2(0.38f, 0f), Vector2.one);
            Image lookImage = lookRect.gameObject.AddComponent<Image>();
            lookImage.color = new Color(1f, 1f, 1f, 0.01f);
            lookImage.raycastTarget = true;
            lookRect.gameObject.AddComponent<MobileLookArea>();

            CreateJoystick(canvasObject.transform);

            CreateControl(canvasObject.transform, "FIRE", MobileControlAction.Fire,
                new Vector2(1f, 0f), new Vector2(-175f, 270f), new Vector2(150f, 150f));
            CreateControl(canvasObject.transform, "AIM", MobileControlAction.Aim,
                new Vector2(1f, 0f), new Vector2(-330f, 350f), new Vector2(105f, 105f));
            CreateControl(canvasObject.transform, "JUMP", MobileControlAction.Jump,
                new Vector2(1f, 0f), new Vector2(-105f, 115f), new Vector2(105f, 105f));
            CreateControl(canvasObject.transform, "SPRINT", MobileControlAction.Sprint,
                new Vector2(0.5f, 0f), new Vector2(185f, 115f), new Vector2(110f, 90f));
            CreateControl(canvasObject.transform, "CROUCH", MobileControlAction.Crouch,
                new Vector2(1f, 0f), new Vector2(-500f, 115f), new Vector2(105f, 95f));
            CreateControl(canvasObject.transform, "COVER", MobileControlAction.CoverToggle,
                new Vector2(1f, 0f), new Vector2(-620f, 235f), new Vector2(100f, 82f));
            CreateControl(canvasObject.transform, "LEAN L", MobileControlAction.LeanLeft,
                new Vector2(1f, 0f), new Vector2(-620f, 355f), new Vector2(100f, 82f));
            CreateControl(canvasObject.transform, "LEAN R", MobileControlAction.LeanRight,
                new Vector2(1f, 0f), new Vector2(-510f, 355f), new Vector2(100f, 82f));
            CreateControl(canvasObject.transform, "RELOAD", MobileControlAction.Reload,
                new Vector2(1f, 0f), new Vector2(-345f, 205f), new Vector2(95f, 85f));
            CreateControl(canvasObject.transform, "PICKUP", MobileControlAction.Pickup,
                new Vector2(1f, 0f), new Vector2(-480f, 250f), new Vector2(100f, 85f));
            CreateControl(canvasObject.transform, "DOOR", MobileControlAction.DoorInteract,
                new Vector2(1f, 0f), new Vector2(-230f, 205f), new Vector2(95f, 80f));
            CreateControl(canvasObject.transform, "DROP", MobileControlAction.DropWeapon,
                new Vector2(1f, 0f), new Vector2(-480f, 350f), new Vector2(100f, 80f));

            CreateControl(canvasObject.transform, "1", MobileControlAction.WeaponSlot,
                new Vector2(1f, 1f), new Vector2(-115f, -100f), new Vector2(75f, 70f), 0);
            CreateControl(canvasObject.transform, "2", MobileControlAction.WeaponSlot,
                new Vector2(1f, 1f), new Vector2(-205f, -100f), new Vector2(75f, 70f), 1);
            CreateControl(canvasObject.transform, "3", MobileControlAction.WeaponSlot,
                new Vector2(1f, 1f), new Vector2(-295f, -100f), new Vector2(75f, 70f), 2);

            // Add runtime information and navigation overlays to the HUD canvas.
            canvasObject.AddComponent<RECONGameplayHUD>();
            canvasObject.AddComponent<RECONNavigationHUD>();
            canvasObject.AddComponent<RECONKillFeedHUD>();
            canvasObject.AddComponent<RECONEliminationHUD>();
            canvasObject.AddComponent<RECONMatchResultsHUD>();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(canvasObject, PrefabPath);
            Object.DestroyImmediate(canvasObject);

            EnsureEventSystem();

            GameObject existing = GameObject.Find("RECON_MobileHUD");
            if (existing != null)
                Object.DestroyImmediate(existing);

            if (prefab != null)
                PrefabUtility.InstantiatePrefab(prefab);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorUtility.DisplayDialog(
                "RECON mobile HUD created",
                "Created Assets/Prefabs/RECON_MobileHUD.prefab and added it to the active scene.\n\n" +
                "This is a functional prototype layout. Test multi-touch and adjust positions " +
                "for your target device before production.",
                "OK");
        }

        private static void CreateJoystick(Transform parent)
        {
            RectTransform area = CreateRect("MovementJoystick", parent);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.zero;
            area.pivot = Vector2.zero;
            area.anchoredPosition = new Vector2(75f, 75f);
            area.sizeDelta = new Vector2(270f, 270f);

            Image background = area.gameObject.AddComponent<Image>();
            background.color = new Color(0.08f, 0.12f, 0.18f, 0.48f);
            background.raycastTarget = true;

            RectTransform handle = CreateRect("Handle", area);
            handle.anchorMin = new Vector2(0.5f, 0.5f);
            handle.anchorMax = new Vector2(0.5f, 0.5f);
            handle.pivot = new Vector2(0.5f, 0.5f);
            handle.sizeDelta = new Vector2(105f, 105f);

            Image handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = new Color(0.65f, 0.82f, 1f, 0.8f);
            handleImage.raycastTarget = false;

            MobileJoystick joystick = area.gameObject.AddComponent<MobileJoystick>();
            SerializedObject serialized = new SerializedObject(joystick);
            serialized.FindProperty("joystickArea").objectReferenceValue = area;
            serialized.FindProperty("handle").objectReferenceValue = handle;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void CreateControl(
            Transform parent, string label, MobileControlAction action,
            Vector2 anchor, Vector2 position, Vector2 size, int slotIndex = 0)
        {
            RectTransform rect = CreateRect(label, parent);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            Image image = rect.gameObject.AddComponent<Image>();
            image.color = action == MobileControlAction.Fire
                ? new Color(0.72f, 0.16f, 0.12f, 0.78f)
                : new Color(0.08f, 0.16f, 0.25f, 0.72f);
            image.raycastTarget = true;

            MobileControlButton control = rect.gameObject.AddComponent<MobileControlButton>();
            SerializedObject serialized = new SerializedObject(control);
            serialized.FindProperty("action").enumValueIndex = (int)action;
            serialized.FindProperty("weaponSlotIndex").intValue = slotIndex;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            GameObject textObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(rect, false);

            RectTransform textRect = textObject.GetComponent<RectTransform>();
            Stretch(textRect, Vector2.zero, Vector2.one);

            Text text = textObject.GetComponent<Text>();
            text.text = label;
            text.alignment = TextAnchor.MiddleCenter;
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = label.Length > 5 ? 19 : 24;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.raycastTarget = false;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            return child.GetComponent<RectTransform>();
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null)
                return;

            GameObject eventSystem = new GameObject(
                "EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            Undo.RegisterCreatedObjectUndo(eventSystem, "Create RECON EventSystem");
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
