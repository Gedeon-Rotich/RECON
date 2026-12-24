using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>One-shot local aircraft audio and landing beacon for replicated supply drops.</summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct RECONClientSupplyDropPresentationSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            foreach (var (aircraftRef, transform) in
                     SystemAPI.Query<RefRW<RECONSupplyAircraft>, RefRO<LocalTransform>>())
            {
                var aircraft = aircraftRef.ValueRW;
                if (aircraft.ClientPresentedFlyoverAudio)
                    continue;

                aircraft.ClientPresentedFlyoverAudio = true;
                aircraftRef.ValueRW = aircraft;
                var position = transform.ValueRO.Position;
                RECONWorldAudioEmitter.PlaySupplyAircraftAt(
                    new Vector3(position.x, position.y, position.z));
            }

            foreach (var (dropRef, transform) in
                     SystemAPI.Query<RefRW<RECONSupplyDrop>, RefRO<LocalTransform>>())
            {
                var drop = dropRef.ValueRW;
                if (!drop.IsLanded || drop.ClientPresentedBeacon)
                    continue;

                drop.ClientPresentedBeacon = true;
                dropRef.ValueRW = drop;
                var position = transform.ValueRO.Position;
                RECONWorldAudioEmitter.PlaySupplyBeaconAt(
                    new Vector3(position.x, position.y, position.z));
            }
        }
    }
}
