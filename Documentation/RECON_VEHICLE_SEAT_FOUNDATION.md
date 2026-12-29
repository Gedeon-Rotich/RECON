# RECON Vehicle Seat Foundation

## Seat request and authoring contract

- `RECONPlayerInput.VehicleInteract` is a one-shot Netcode input event.
- Mobile HUD calls `MobileInput.PressVehicleInteract()`; keyboard fallback is V.
- Add `RECONVehicleSeatAuthoring` to the same vehicle Ghost root as `RECONVehicleGhostAuthoring`.
- Assign up to four child Transform anchors: driver, front passenger, rear-left, rear-right.
- The baker creates a `RECONVehicleSeatSlot` buffer. Occupant IDs start at zero and are server-owned.
- `RECONVehicleOccupantLink` is server-only. Client input must never provide vehicle entities, seat indices, or occupant IDs.
- The existing `RECONVehicleDriverSeat` remains the horn authorization source. A future server seat system must update driver slot, `RECONVehicleDriverSeat`, and `RECONVehicleDriverLink` atomically.

## Next server milestone

1. Resolve the nearest eligible vehicle using authoritative transforms.
2. Validate match state, life/deployment state, range, vehicle condition, and seat availability.
3. Assign the first available passenger seat, preferring driver seat when empty; add driver link only for seat zero.
4. Position and immobilize seated players; suppress locomotion, firing, and weapon actions while seated.
5. Check deterministic exit candidates against the server Physics collision world; reject exit if none are clear.
6. Clear both sides on exit, destruction, elimination, disconnect, and despawn.

This commit adds the input and baked data contract only. It does not yet enter/exit vehicles, move vehicles, replicate occupant UI, or implement collision-safe dismounts. Prefabs still require Ghost setup, colliders, physics configuration, and assigned anchors. No Unity bake, compile, runtime, or multiplayer test is claimed.
