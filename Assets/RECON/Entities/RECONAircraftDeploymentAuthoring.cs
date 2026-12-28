using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>Server-read aircraft route and redeployment schedule, baked as a SubScene singleton.</summary>
    public struct RECONAircraftDeploymentConfig : IComponentData
    {
        public float3 RouteStart;
        public float3 RouteEnd;
        public float Altitude;
        public float SpeedMetersPerSecond;
        public float RedeploymentIntervalSeconds;
        public float FinalRedeploymentCutoffSeconds;
        public float3 LandingCenter;
        public float LandingRadius;
        public float ParachuteOpenHeight;
    }

    [DisallowMultipleComponent]
    public sealed class RECONAircraftDeploymentAuthoring : MonoBehaviour
    {
        [Header("Route")]
        [SerializeField] private Transform routeStart;
        [SerializeField] private Transform routeEnd;
        [SerializeField, Min(100f)] private float altitude = 450f;
        [SerializeField, Min(1f)] private float speedMetersPerSecond = 65f;
        [SerializeField, Min(10f)] private float parachuteOpenHeight = 120f;

        [Header("Safe landing boundary")]
        [SerializeField] private Transform landingCenter;
        [SerializeField, Min(100f)] private float landingRadius = 1800f;

        [Header("Schedule")]
        [SerializeField, Min(30f)] private float redeploymentIntervalSeconds = 180f;
        [SerializeField, Min(0f)] private float finalRedeploymentCutoffSeconds = 120f;

        private sealed class Baker : Unity.Entities.Baker<RECONAircraftDeploymentAuthoring>
        {
            public override void Bake(RECONAircraftDeploymentAuthoring authoring)
            {
                if (authoring.routeStart == null || authoring.routeEnd == null)
                {
                    Debug.LogError("RECON Aircraft: assign both route endpoint transforms before baking.", authoring);
                    return;
                }

                float3 start = authoring.routeStart.position;
                float3 end = authoring.routeEnd.position;
                start.y = 0f;
                end.y = 0f;
                if (math.distance(start, end) < 100f)
                {
                    Debug.LogError("RECON Aircraft: route endpoints must be at least 100 metres apart.", authoring);
                    return;
                }

                float3 landing = authoring.landingCenter != null
                    ? authoring.landingCenter.position
                    : (start + end) * 0.5f;
                landing.y = 0f;
                AddComponent(GetEntity(TransformUsageFlags.None), new RECONAircraftDeploymentConfig
                {
                    RouteStart = start,
                    RouteEnd = end,
                    Altitude = Mathf.Max(100f, authoring.altitude),
                    SpeedMetersPerSecond = Mathf.Max(1f, authoring.speedMetersPerSecond),
                    RedeploymentIntervalSeconds = Mathf.Max(30f, authoring.redeploymentIntervalSeconds),
                    FinalRedeploymentCutoffSeconds = Mathf.Max(0f, authoring.finalRedeploymentCutoffSeconds),
                    LandingCenter = landing,
                    LandingRadius = Mathf.Max(100f, authoring.landingRadius),
                    ParachuteOpenHeight = Mathf.Clamp(authoring.parachuteOpenHeight, 10f, Mathf.Max(10f, authoring.altitude - 5f))
                });
            }
        }
    }
}