using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace RECON.Entities
{
    /// <summary>
    /// Transfers the compact Netcode command payload into the Character Controller's
    /// fixed-step control component. It runs in prediction on the client and server.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedFixedStepSimulationSystemGroup), OrderFirst = true)]
    public partial struct RECONCharacterControllerInputSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RECONPlayerInput>();
        }

        public void OnUpdate(ref SystemState state)
        {
            foreach (var (input, control, transform) in
                     SystemAPI.Query<RefRO<RECONPlayerInput>, RefRW<RECONCharacterControllerControl>, RefRW<LocalTransform>>()
                         .WithAll<Simulate, RECONCharacterControllerTag>())
            {
                var command = input.ValueRO;
                var rotation = transform.ValueRO.Rotation;

                if (math.abs(command.LookYaw) > 0.0001f)
                {
                    rotation = math.normalize(math.mul(
                        rotation, quaternion.RotateY(math.radians(command.LookYaw))));
                    transform.ValueRW.Rotation = rotation;
                }

                float3 forward = math.mul(rotation, new float3(0f, 0f, 1f));
                float3 right = math.mul(rotation, new float3(1f, 0f, 0f));
                float3 move = forward * command.Move.y + right * command.Move.x;

                control.ValueRW.MoveVector = math.normalizesafe(math.clamp(move, -1f, 1f));
                control.ValueRW.Jump = command.Jump.IsSet;
                control.ValueRW.Sprint = command.Sprint;
                control.ValueRW.Crouch = command.Crouch;
            }
        }
    }
}
