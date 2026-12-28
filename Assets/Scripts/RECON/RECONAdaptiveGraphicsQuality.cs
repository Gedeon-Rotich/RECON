using UnityEngine;
using UnityEngine.Rendering;

namespace RECON
{
    /// Runtime quality governor. Keeps visual quality configurable without making the
    /// dedicated server or gameplay simulation depend on rendering settings.
    [DisallowMultipleComponent]
    public sealed class RECONAdaptiveGraphicsQuality : MonoBehaviour
    {
        public enum QualityTier { BatterySaver, Balanced, High, Ultra }

        [Header("Selection")]
        [SerializeField] private bool autoSelectOnStart=true;
        [SerializeField] private QualityTier initialTier=QualityTier.Balanced;
        [SerializeField] private bool adaptivePerformance=true;
        [SerializeField, Range(30,60)] private int targetFrameRate=60;

        [Header("Adaptive thresholds")]
        [SerializeField, Range(0.5f,10f)] private float degradeAfterSeconds=3f;
        [SerializeField, Range(1f,20f)] private float recoverAfterSeconds=8f;
        [SerializeField, Range(20f,50f)] private float slowFrameMilliseconds=24f;
        [SerializeField, Range(10f,35f)] private float fastFrameMilliseconds=18f;

        private QualityTier currentTier;
        private float slowDuration, fastDuration, sampleDuration, sampledFrameMs;
        private int sampleCount;
        private bool initialized;

        public QualityTier CurrentTier => currentTier;

        private void Awake()
        {
            if (Application.isBatchMode) { enabled=false; return; }
            QualityTier selected=autoSelectOnStart?DetectTier():initialTier;
            ApplyTier(selected);
        }

        private void Update()
        {
            if (!adaptivePerformance || !initialized || !Application.isMobilePlatform) return;
            float dt=Time.unscaledDeltaTime;
            if (dt<=0f || dt>0.25f) return;
            sampleDuration+=dt;
            sampledFrameMs+=dt*1000f;
            sampleCount++;
            if(sampleDuration<1f)return;

            float averageMs=sampledFrameMs/Mathf.Max(1,sampleCount);
            if(averageMs>slowFrameMilliseconds)
            {
                slowDuration+=sampleDuration;
                fastDuration=0f;
            }
            else if(averageMs<fastFrameMilliseconds)
            {
                fastDuration+=sampleDuration;
                slowDuration=0f;
            }
            else
            {
                slowDuration=0f;
                fastDuration=0f;
            }

            sampleDuration=0f;sampledFrameMs=0f;sampleCount=0;
            if(slowDuration>=degradeAfterSeconds)
            {
                slowDuration=0f;
                ApplyTier((QualityTier)Mathf.Max((int)QualityTier.BatterySaver,(int)currentTier-1));
            }
            else if(fastDuration>=recoverAfterSeconds)
            {
                fastDuration=0f;
                QualityTier ceiling=Application.isMobilePlatform?QualityTier.High:QualityTier.Ultra;
                ApplyTier((QualityTier)Mathf.Min((int)ceiling,(int)currentTier+1));
            }
        }

        public void SetTier(QualityTier tier) => ApplyTier(tier);

        private QualityTier DetectTier()
        {
            if(!Application.isMobilePlatform)return QualityTier.High;
            int memory=SystemInfo.systemMemorySize;
            int gpuMemory=SystemInfo.graphicsMemorySize;
            int cores=SystemInfo.processorCount;
            if(memory<3000||gpuMemory<1500||cores<6)return QualityTier.BatterySaver;
            if(memory<5000||gpuMemory<3000||cores<8)return QualityTier.Balanced;
            return QualityTier.High;
        }

        private void ApplyTier(QualityTier tier)
        {
            currentTier=tier;
            initialized=true;
            int fps=tier==QualityTier.BatterySaver?30:
                tier==QualityTier.Balanced?45:Mathf.Clamp(targetFrameRate,30,60);
            Application.targetFrameRate=fps;
            QualitySettings.vSyncCount=0;
            QualitySettings.lodBias=tier==QualityTier.BatterySaver?0.8f:
                tier==QualityTier.Balanced?1.0f:tier==QualityTier.High?1.5f:2.0f;
            QualitySettings.maximumLODLevel=tier==QualityTier.BatterySaver?1:0;
            QualitySettings.shadowDistance=tier==QualityTier.BatterySaver?18f:
                tier==QualityTier.Balanced?35f:tier==QualityTier.High?65f:90f;
            QualitySettings.shadowResolution=tier==QualityTier.BatterySaver?ShadowResolution.Low:
                tier==QualityTier.Balanced?ShadowResolution.Medium:
                tier==QualityTier.High?ShadowResolution.High:ShadowResolution.VeryHigh;
            QualitySettings.shadowCascades=tier==QualityTier.BatterySaver?0:
                tier==QualityTier.Balanced?2:4;
            QualitySettings.antiAliasing=tier==QualityTier.BatterySaver?0:
                tier==QualityTier.Balanced?2:4;
            QualitySettings.anisotropicFiltering=tier==QualityTier.BatterySaver
                ?AnisotropicFiltering.Disable:AnisotropicFiltering.Enable;
            QualitySettings.softParticles=(int)tier>=(int)QualityTier.High;
            QualitySettings.realtimeReflectionProbes=(int)tier>=(int)QualityTier.High;
            QualitySettings.streamingMipmapsActive=true;
            QualitySettings.streamingMipmapsMemoryBudget=tier==QualityTier.BatterySaver?256f:
                tier==QualityTier.Balanced?384f:tier==QualityTier.High?512f:768f;
            QualitySettings.particleRaycastBudget=tier==QualityTier.BatterySaver?32:
                tier==QualityTier.Balanced?64:128;
            if(Camera.main!=null)
            {
                Camera.main.allowHDR=(int)tier>=(int)QualityTier.High;
                Camera.main.allowMSAA=(int)tier>=(int)QualityTier.Balanced;
            }
            Debug.Log("RECON graphics tier: "+tier+" ("+fps+" FPS target)");
        }
    }
}
