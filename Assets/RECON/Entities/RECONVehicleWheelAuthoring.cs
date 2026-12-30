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

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private sealed class Baker : Baker<RECONVehicleWheelAuthoring>
        {
            public override void Bake(RECONVehicleWheelAuthoring authoring)
            {
                Entity vehicle = GetEntity(TransformUsageFlags.Dynamic);
                DynamicBuffer<RECONVehicleWheelContact> wheels =
                    AddBuffer<RECONVehicleWheelContact>(vehicle);

                byte missingMask = 0;
                byte duplicateMask = 0;
                bool invalidTuning =
                    !IsFinite(authoring.wheelRadius) || authoring.wheelRadius < 0.1f ||
                    !IsFinite(authoring.suspensionRestLength) || authoring.suspensionRestLength < 0.05f ||
                    !IsFinite(authoring.suspensionTravel) || authoring.suspensionTravel < 0.01f ||
                    !IsFinite(authoring.springStiffness) || authoring.springStiffness < 0f ||
                    !IsFinite(authoring.damperStrength) || authoring.damperStrength < 0f;

                if (authoring.wheelAnchors == null || authoring.wheelAnchors.Length != 4)
                {
                    missingMask = 15;
                }
                else
                {
                    for (int i = 0; i < 4; i++)
                    {
                        if (authoring.wheelAnchors[i] == null)
                        {
                            missingMask |= (byte)(1 << i);
                            continue;
                        }

                        for (int j = i + 1; j < 4; j++)
                        {
                            if (authoring.wheelAnchors[j] == authoring.wheelAnchors[i])
                            {
                                duplicateMask |= (byte)((1 << i) | (1 << j));
                            }
                        }
                    }
                }

                bool valid = missingMask == 0 && duplicateMask == 0 && !invalidTuning;
                AddComponent(vehicle, new RECONVehicleWheelSetupStatus
                {
                    MissingAnchorMask = missingMask,
                    DuplicateAnchorMask = duplicateMask,
                    InvalidTuning = invalidTuning,
                    IsValid = valid
                });

                if (!valid)
                    return;

                for (int i = 0; i < 4; i++)
                {
                    wheels.Add(new RECONVehicleWheelContact
                    {
                        AnchorEntity = GetEntity(authoring.wheelAnchors[i], TransformUsageFlags.Dynamic),
                        WheelIndex = (byte)i,
                        Radius = authoring.wheelRadius,
                        SuspensionRestLength = authoring.suspensionRestLength,
                        SuspensionTravel = authoring.suspensionTravel,
                        SpringStiffness = authoring.springStiffness,
                        DamperStrength = authoring.damperStrength,
                        Compression = 0f,
                        IsGrounded = false,
                        GroundNormal = Vector3.up
                    });
                }
            }
        }
    }
}
