using Unity.Entities;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Bakes four wheel-hub anchors and suspension tuning onto the vehicle root.
    /// Anchors should be child transforms positioned at each wheel hub's nominal ride height.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONVehicleWheelAuthoring : MonoBehaviour
    {
        [Header("Wheel hub anchors: front-left, front-right, rear-left, rear-right")]
        [SerializeField] private Transform[] wheelAnchors = new Transform[4];
        [Header("Wheel and suspension reference values")]
        [SerializeField, Min(0.1f)] private float wheelRadius = 0.36f;
        [SerializeField, Min(0.05f)] private float suspensionRestLength = 0.32f;
        [SerializeField, Min(0.01f)] private float suspensionTravel = 0.22f;
        [SerializeField, Min(0f)] private float springStiffness = 28000f;
        [SerializeField, Min(0f)] private float damperStrength = 3200f;

        private sealed class Baker : Baker<RECONVehicleWheelAuthoring>
        {
            public override void Bake(RECONVehicleWheelAuthoring authoring)
            {
                Entity vehicle = GetEntity(TransformUsageFlags.Dynamic);
                DynamicBuffer<RECONVehicleWheelContact> wheels =
                    AddBuffer<RECONVehicleWheelContact>(vehicle);
                if (authoring.wheelAnchors == null)
                    return;

                int count = Mathf.Min(authoring.wheelAnchors.Length, 4);
                for (int i = 0; i < count; i++)
                {
                    Transform anchor = authoring.wheelAnchors[i];
                    if (anchor == null)
                        continue;

                    wheels.Add(new RECONVehicleWheelContact
                    {
                        AnchorEntity = GetEntity(anchor, TransformUsageFlags.Dynamic),
                        WheelIndex = (byte)i,
                        Radius = Mathf.Max(0.1f, authoring.wheelRadius),
                        SuspensionRestLength = Mathf.Max(0.05f, authoring.suspensionRestLength),
                        SuspensionTravel = Mathf.Max(0.01f, authoring.suspensionTravel),
                        SpringStiffness = Mathf.Max(0f, authoring.springStiffness),
                        DamperStrength = Mathf.Max(0f, authoring.damperStrength),
                        Compression = 0f,
                        IsGrounded = false,
                        GroundNormal = Vector3.up
                    });
                }
            }
        }
    }
}
