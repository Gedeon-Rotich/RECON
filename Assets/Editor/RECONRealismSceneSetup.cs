#if UNITY_EDITOR
using RECON;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RECON.EditorTools
{
    public static class RECONRealismSceneSetup
    {
        [MenuItem("RECON/Visuals/Install Realism Foundation")]
        public static void Install()
        {
            Camera camera=Camera.main;
            if(camera==null)
            {
                var cameraObject=new GameObject("RECON_MainCamera");
                cameraObject.tag="MainCamera";
                camera=cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
            }

            var environment=Object.FindFirstObjectByType<RECONVisualEnvironmentProfile>();
            if(environment==null)environment=new GameObject("RECON_VisualEnvironment").AddComponent<RECONVisualEnvironmentProfile>();

            var quality=Object.FindFirstObjectByType<RECONAdaptiveGraphicsQuality>();
            if(quality==null)quality=new GameObject("RECON_AdaptiveGraphics").AddComponent<RECONAdaptiveGraphicsQuality>();

            EditorUtility.SetDirty(environment);
            EditorUtility.SetDirty(quality);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorUtility.DisplayDialog("RECON visual foundation installed",
                "Added the environment profile and adaptive graphics governor. " +
                "Assign your directional sun and camera, then configure the rendering pipeline, " +
                "skybox, reflection probes, terrain, PBR materials and imported character/weapon assets.",
                "OK");
        }
    }
}
#endif
