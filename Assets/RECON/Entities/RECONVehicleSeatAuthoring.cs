using Unity.Entities;
using UnityEngine;

namespace RECON.Entities
{
    /// <summary>
    /// Adds up to four child seat anchors to the vehicle Ghost root.
    /// Assign driver, front passenger, rear-left, then rear-right.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONVehicleSeatAuthoring : MonoBehaviour
    {
        [SerializeField] private Transform driverSeatAnchor;
        [SerializeField] private Transform frontPassengerSeatAnchor;
        [SerializeField] private Transform rearLeftPassengerSeatAnchor;
        [SerializeField] private Transform rearRightPassengerSeatAnchor;

        private sealed class Baker : Baker<RECONVehicleSeatAuthoring>
        {
            public override void Bake(RECONVehicleSeatAuthoring authoring)
            {
                Entity vehicle = GetEntity(TransformUsageFlags.Dynamic);
                DynamicBuffer<RECONVehicleSeatSlot> seats = AddBuffer<RECONVehicleSeatSlot>(vehicle);
                Transform[] anchors = { authoring.driverSeatAnchor, authoring.frontPassengerSeatAnchor,
                    authoring.rearLeftPassengerSeatAnchor, authoring.rearRightPassengerSeatAnchor };
                for (byte i = 0; i < anchors.Length; i++)
                {
                    if (anchors[i] == null) continue;
                    seats.Add(new RECONVehicleSeatSlot {
                        AnchorEntity = GetEntity(anchors[i], TransformUsageFlags.Dynamic),
                        OccupantNetworkId = 0,
                        SeatIndex = i
                    });
                }
            }
        }
    }
}