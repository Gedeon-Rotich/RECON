using Unity.Entities;
using Unity.Netcode;
using Unity.Mathematics;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Identifies an ECS player entity spawned by the dedicated server.
    /// </summary>
    public struct RECONPlayerTag : IComponentData
    {
    }

    /// <summary>
    /// Replicated vitals. Only server gameplay systems should modify these values.
    /// </summary>
    public struct RECONPlayerVitals : IComponentData
    {
        [GhostField] public int Health;
        [GhostField] public int Armor;
    }

    /// <summary>
    /// Predicted input collected locally and synchronized through Netcode's command stream.
    /// Keep this payload compact because it is sent every simulation tick.
    /// </summary>
    [GhostComponent(PrefabType = GhostPrefabType.AllPredicted)]
    public struct RECONPlayerInput : IInputComponentData
    {
        public float2 Move;
        public float LookYaw;
        public InputEvent Jump;
        public bool Sprint;
        public bool Crouch;
    }

    /// <summary>
    /// Replicated movement state. Transform position/rotation are synchronized by Ghost authoring.
    /// </summary>
    public struct RECONPlayerMovementState : IComponentData
    {
        [GhostField] public float VerticalVelocity;
        [GhostField] public bool IsGrounded;
        [GhostField] public bool IsCrouching;
    }

    /// <summary>
    /// Shared movement tuning baked onto the player Ghost.
    /// </summary>
    public struct RECONPlayerMovementConfig : IComponentData
    {
        public float WalkSpeed;
        public float SprintSpeed;
        public float CrouchSpeed;
        public float JumpHeight;
        public float Gravity;
        public float GroundHeight;
        public float LookSensitivity;
    }

    [DisallowMultipleComponent]
    public sealed class RECONPlayerAuthoring : MonoBehaviour
    {
        [Header("Vitals")]
        [SerializeField, Min(1)] private int startingHealth = 200;
        [SerializeField, Min(0)] private int startingArmor = 0;

        [Header("Movement")]
        [SerializeField, Min(0f)] private float walkSpeed = 4f;
        [SerializeField, Min(0f)] private float sprintSpeed = 7f;
        [SerializeField, Min(0f)] private float crouchSpeed = 2.2f;
        [SerializeField, Min(0f)] private float jumpHeight = 1.5f;
        [SerializeField, Min(0f)] private float gravity = 20f;
        [SerializeField] private float groundHeight = 1f;
        [SerializeField, Min(0f)] private float lookSensitivity = 1f;

        private sealed class Baker : Unity.Entities.Baker<RECONPlayerAuthoring>
        {
            public override void Bake(RECONPlayerAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);

                AddComponent<RECONPlayerTag>(entity);
                AddComponent(entity, new RECONPlayerVitals
                {
                    Health = Mathf.Max(1, authoring.startingHealth),
                    Armor = Mathf.Max(0, authoring.startingArmor)
                });
                AddComponent<RECONPlayerInput>(entity);
                AddComponent(entity, new RECONPlayerMovementState
                {
                    VerticalVelocity = 0f,
                    IsGrounded = true,
                    IsCrouching = false
                });
                AddComponent(entity, new RECONPlayerMovementConfig
                {
                    WalkSpeed = Mathf.Max(0f, authoring.walkSpeed),
                    SprintSpeed = Mathf.Max(0f, authoring.sprintSpeed),
                    CrouchSpeed = Mathf.Max(0f, authoring.crouchSpeed),
                    JumpHeight = Mathf.Max(0f, authoring.jumpHeight),
                    Gravity = Mathf.Max(0f, authoring.gravity),
                    GroundHeight = authoring.groundHeight,
                    LookSensitivity = Mathf.Max(0f, authoring.lookSensitivity)
                });
            }
        }
    }
}
