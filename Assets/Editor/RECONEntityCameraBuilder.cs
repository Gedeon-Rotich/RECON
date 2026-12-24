#if UNITY_EDITOR
using RECON;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RECON.EditorTools
{
    public static class RECONEntityCameraBuilder
    {
        [MenuItem("RECON/ECS/Create Local Third-Person Camera")]
        public static void CreateLocalThirdPersonCamera()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                GameObject cameraObject = new GameObject("RECON_MainCamera");
                Undo.RegisterCreatedObjectUndo(cameraObject, "Create RECON ECS Camera");
                cameraObject.tag = "MainCamera";
                camera = Undo.AddComponent<Camera>(cameraObject);
                Undo.AddComponent<AudioListener>(cameraObject);
            }

            if (camera.GetComponent<AudioListener>() == null)
                Undo.AddComponent<AudioListener>(camera.gameObject);

            // Do not let the legacy MonoBehaviour camera and ECS camera write
            // to the same Transform during LateUpdate.
            CameraPerspectiveController prototypeCamera =
                camera.GetComponent<CameraPerspectiveController>();
            if (prototypeCamera != null && prototypeCamera.enabled)
            {
                Undo.RecordObject(prototypeCamera, "Disable Prototype Camera Controller");
                prototypeCamera.enabled = false;
                EditorUtility.SetDirty(prototypeCamera);
            }

            if (camera.GetComponent<RECONEntityThirdPersonCamera>() == null)
                Undo.AddComponent<RECONEntityThirdPersonCamera>(camera.gameObject);

            Selection.activeGameObject = camera.gameObject;
            EditorSceneManager.MarkSceneDirty(camera.gameObject.scene);

            EditorUtility.DisplayDialog(
                "RECON ECS camera ready",
                "Added RECONEntityThirdPersonCamera to the Main Camera.\n\n" +
                "Keep this camera GameObject in the regular client scene, outside the Entities SubScene. " +
                "The camera follows the locally owned RECON player Ghost when the client world is running.",
                "OK");
        }
    }
}
#endif
