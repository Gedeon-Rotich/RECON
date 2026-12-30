# RECON server vehicle driving foundation

## Controls
- The existing movement stick/WASD vertical axis is throttle forward and reverse.
- The existing horizontal axis steers.
- The existing Sprint control acts as a handbrake while seated; it remains sprint outside vehicles.
- Vehicle interaction remains the enter/exit request.

## Server authority
- Only a player with a server-assigned driver link can control a vehicle.
- The driver network ID must match the vehicle's server-owned driver seat.
- Destroyed vehicles ignore drive input.
- Vehicle transform, speed and steering input are written by the server and the replicated state carries speed/steering telemetry.

## Tuning
Each vehicle root authoring component now exposes forward/reverse speed, acceleration, brake deceleration, coast deceleration and steering rate.

## Limitations
- Three forward/reverse physics-world ray probes (left, centre, right) cap movement before obstacles using a configurable safety margin.
- The controller remains kinematic: it does not yet use a dynamic rigid body, wheel colliders, suspension forces, tyre friction, rollover simulation or slope-aware traction.
- A usable Unity Physics collision world and colliders on environment geometry are required for obstacle probes; if the singleton is unavailable, the controller falls back to its previous unobstructed kinematic movement.
- Damage-driven performance, passenger camera transitions and client-side vehicle HUD remain outstanding.
- The player seat-follow system and vehicle transform update order still need validation in Unity.
- No Unity compile, prefab bake, runtime, Android or multiplayer test has been run.
