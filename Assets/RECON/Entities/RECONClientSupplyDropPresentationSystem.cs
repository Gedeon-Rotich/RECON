using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>One-shot local aircraft, beacon and crate interaction presentation.</summary>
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
                var position = transform.ValueRO.Position;
                Vector3 worldPosition = new Vector3(position.x, position.y, position.z);
                if (!aircraft.ClientPresentedFlyoverAudio)
                {
                    aircraft.ClientPresentedFlyoverAudio = true;
                    aircraftRef.ValueRW = aircraft;
                    RECONWorldAudioEmitter.PlaySupplyAircraftAt(worldPosition);
                }
                else
                {
                    // Keep the one-shot flyover voice spatially attached as the Ghost moves.
                    RECONWorldAudioEmitter.UpdateSupplyAircraftAudioAt(worldPosition);
                }
            }

            foreach (var (dropRef, transform) in
                     SystemAPI.Query<RefRW<RECONSupplyDrop>, RefRO<LocalTransform>>())
            {
                var drop = dropRef.ValueRW;
                var p = transform.ValueRO.Position;
                Vector3 worldPosition = new Vector3(p.x, p.y, p.z);

                // Establish a baseline on first observation so late joiners do not replay
                // an opening, contest or reveal event that happened before they saw this Ghost.
                if (!drop.ClientPresentationInitialized)
                {
                    drop.ClientPresentedOpening = drop.IsOpening;
                    drop.ClientPresentedOpened = drop.IsOpened;
                    drop.ClientPresentedContest = drop.IsContested;
                    drop.ClientPresentationInitialized = true;
                }

                if (drop.IsLanded && !drop.ClientPresentedBeacon)
                {
                    drop.ClientPresentedBeacon = true;
                    RECONWorldAudioEmitter.PlaySupplyBeaconAt(worldPosition);
                }

                if (drop.IsOpening && !drop.ClientPresentedOpening)
                {
                    drop.ClientPresentedOpening = true;
                    RECONWorldAudioEmitter.PlaySupplyCrateOpeningAt(worldPosition);
                }
                else if (!drop.IsOpening)
                {
                    drop.ClientPresentedOpening = false;
                }

                if (drop.IsContested && !drop.ClientPresentedContest)
                {
                    drop.ClientPresentedContest = true;
                    RECONWorldAudioEmitter.PlaySupplyCrateContestedAt(worldPosition);
                }
                else if (!drop.IsContested)
                {
                    drop.ClientPresentedContest = false;
                }

                if (drop.IsOpened && !drop.ClientPresentedOpened)
                {
                    drop.ClientPresentedOpened = true;
                    RECONWorldAudioEmitter.PlaySupplyCrateRevealAt(worldPosition);
                }

                dropRef.ValueRW = drop;
            }
        }
    }
}