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
- This is a basic kinematic arcade controller, not a wheel/tyre simulation.
- It does not yet implement physics collision response, suspension, traction, slope handling, damage-driven performance, passenger camera transitions or client-side vehicle HUD.
- The player seat-follow system and vehicle transform update order still need validation in Unity.
- No Unity compile, prefab bake, runtime, Android or multiplayer test has been run.
