using Unity.Entities;
using Unity.CharacterController;
using UnityEngine;

namespace RECON.Entities
{
    [DisallowMultipleComponent]
    public sealed class RECONCharacterControllerAuthoring : MonoBehaviour
    {
        [SerializeField]
        private AuthoringKinematicCharacterProperties characterProperties =
            AuthoringKinematicCharacterProperties.GetDefault();

        [SerializeField]
        private RECONCharacterControllerSettings characterSettings =
            RECONCharacterControllerSettings.GetDefault();

        private sealed class Baker : Baker<RECONCharacterControllerAuthoring>
        {
            public override void Bake(RECONCharacterControllerAuthoring authoring)
            {
                // A PhysicsShapeAuthoring capsule must also be present on this GameObject.
                KinematicCharacterUtilities.BakeCharacter(
                    this, authoring, authoring.characterProperties);

                Entity entity = GetEntity(TransformUsageFlags.Dynamic | TransformUsageFlags.WorldSpace);
                AddComponent<RECONCharacterControllerTag>(entity);
                AddComponent(entity, authoring.characterSettings);
                AddComponent<RECONCharacterControllerControl>(entity);
            }
        }
    }
}
