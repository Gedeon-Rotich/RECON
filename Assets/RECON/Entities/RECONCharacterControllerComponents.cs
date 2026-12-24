using System;
using Unity.Entities;
using Unity.Mathematics;
using Unity.CharacterController;

namespace RECON.Entities
{
    public struct RECONCharacterControllerTag : IComponentData { }

    [Serializable]
    public struct RECONCharacterControllerSettings : IComponentData
    {
        public float RotationSharpness;
        public float GroundMaxSpeed;
        public float SprintSpeedMultiplier;
        public float CrouchSpeedMultiplier;
        public float GroundedMovementSharpness;
        public float AirAcceleration;
        public float AirMaxSpeed;
        public float AirDrag;
        public float JumpSpeed;
        public float3 Gravity;
        public bool PreventAirAccelerationAgainstUngroundedHits;
        public BasicStepAndSlopeHandlingParameters StepAndSlopeHandling;

        public static RECONCharacterControllerSettings GetDefault()
        {
            return new RECONCharacterControllerSettings
            {
                RotationSharpness = 25f,
                GroundMaxSpeed = 4f,
                SprintSpeedMultiplier = 1.75f,
                CrouchSpeedMultiplier = 0.55f,
                GroundedMovementSharpness = 15f,
                AirAcceleration = 50f,
                AirMaxSpeed = 4f,
                AirDrag = 0f,
                JumpSpeed = 6f,
                Gravity = math.up() * -20f,
                PreventAirAccelerationAgainstUngroundedHits = true,
                StepAndSlopeHandling = BasicStepAndSlopeHandlingParameters.GetDefault()
            };
        }
    }

    public struct RECONCharacterControllerControl : IComponentData
    {
        public float3 MoveVector;
        public bool Jump;
        public bool Sprint;
        public bool Crouch;
    }
}
