using UnityEngine;
using UnityEngine.Rendering;

namespace RECON
{
    /// Scene-level physically grounded lighting baseline. It deliberately preserves
    /// the assigned skybox and does not fabricate materials, textures or environment art.
    [DisallowMultipleComponent]
    public sealed class RECONVisualEnvironmentProfile : MonoBehaviour
    {
        [Header("Scene references")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Light sun;

        [Header("Camera")]
        [SerializeField, Min(0.01f)] private float nearClip=0.03f;
        [SerializeField, Min(100f)] private float farClip=1800f;
        [SerializeField] private bool useOcclusionCulling=true;

        [Header("Natural ambient lighting")]
        [SerializeField] private Color skyAmbient=new Color(0.48f,0.58f,0.72f,1f);
        [SerializeField] private Color horizonAmbient=new Color(0.34f,0.36f,0.38f,1f);
        [SerializeField] private Color groundAmbient=new Color(0.16f,0.15f,0.13f,1f);
        [SerializeField, Range(0f,2f)] private float ambientIntensity=1f;
        [SerializeField] private bool enableFog=true;
        [SerializeField] private Color fogColor=new Color(0.58f,0.64f,0.70f,1f);
        [SerializeField, Range(0.0001f,0.02f)] private float fogDensity=0.0018f;

        [Header("Sun and reflections")]
        [SerializeField, Range(0f,1f)] private float sunShadowStrength=0.88f;
        [SerializeField, Min(0f)] private float reflectionIntensity=0.9f;

        private void Awake() => ApplyProfile();

        [ContextMenu("Apply RECON Realism Environment")]
        public void ApplyProfile()
        {
            if(targetCamera==null)targetCamera=Camera.main;
            if(sun==null)
            {
                foreach(var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if(light.type==LightType.Directional){sun=light;break;}
            }

            if(targetCamera!=null)
            {
                targetCamera.nearClipPlane=nearClip;
                targetCamera.farClipPlane=farClip;
                targetCamera.useOcclusionCulling=useOcclusionCulling;
            }

            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=skyAmbient;
            RenderSettings.ambientEquatorColor=horizonAmbient;
            RenderSettings.ambientGroundColor=groundAmbient;
            RenderSettings.ambientIntensity=ambientIntensity;
            RenderSettings.fog=enableFog;
            RenderSettings.fogMode=FogMode.Exponential;
            RenderSettings.fogColor=fogColor;
            RenderSettings.fogDensity=fogDensity;
            RenderSettings.reflectionIntensity=reflectionIntensity;
            RenderSettings.reflectionBounces=1;

            if(sun!=null)
            {
                sun.type=LightType.Directional;
                sun.useColorTemperature=true;
                sun.colorTemperature=5600f;
                sun.intensity=1.1f;
                sun.shadows=LightShadows.Soft;
                sun.shadowStrength=sunShadowStrength;
                sun.shadowBias=0.05f;
                sun.shadowNormalBias=0.35f;
                sun.shadowNearPlane=0.2f;
            }
        }
    }
}
