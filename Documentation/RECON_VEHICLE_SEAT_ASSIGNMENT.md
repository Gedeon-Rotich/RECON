# RECON server vehicle seat assignment milestone

## Implemented
- Vehicle interaction is resolved only by the dedicated server during an active match.
- The server chooses the nearest eligible vehicle within 3.25 metres.
- The driver seat (index 0) is preferred when free; otherwise the first available passenger seat is used.
- Occupancy is stored in the vehicle seat buffer and mirrored by a server-owned player link.
- Only the driver receives the driver link and updates the existing driver authorization component used by the horn system.
- The server follows the authored seat anchor's world transform and replicates the seated player's Ghost transform.
- A replicated seated flag prevents ordinary predicted locomotion from moving the player out of the seat.

## Deliberate limitations
- Dismounting is not implemented. The project does not yet expose an ECS physics collision-world query, so safe exit placement cannot be guaranteed by a distance-only check.
- Vehicle movement, engine/steering controls, passenger weapon restrictions, and seat UI remain future work.
- Vehicle destruction is detected and releases the seat on the next player simulation tick. Disconnect cleanup still needs a dedicated lifecycle hook.
- Seat anchors must be assigned in the vehicle authoring component and baked as dynamic child transforms.

## Validation
Source changes only. Unity compilation, baking, runtime, Android and multiplayer tests have not been run.
