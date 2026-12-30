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
- Vehicle transform, speed and steering input are written by the server.
- The vehicle Ghost variation includes the complete current replicated vehicle snapshot: damage, puncture/destruction, horn event data, speed, steering, ground contact, ground normal and slope angle.

## Tuning
Each vehicle root authoring component exposes forward/reverse speed, acceleration, braking/coasting, steering, obstacle-probe dimensions and ground-probe dimensions. Four downward probes (front-left, front-right, rear-left, rear-right) estimate ground contact and an averaged surface normal. Above the configured driveable-slope angle, the controller caps speed using the configured steep-slope multiplier.

## Limitations
- Three forward/reverse physics-world ray probes (left, centre, right) cap movement before obstacles using a configurable safety margin.
- Four chassis ground probes provide coarse contact/slope telemetry and a conservative speed cap only. A separate optional wheel-authoring component bakes up to four wheel-hub anchors, and a server system samples each wheel independently to estimate contact, surface normal and suspension compression. Spring/damper values are stored as tuning references only; no suspension force is applied.
- The controller remains kinematic: per-wheel contact/compression is telemetry, not a physical suspension. There is still no dynamic rigid body, wheel collider, spring/damper force integration, tyre friction, rollover simulation or physically accurate slope traction.
- A usable Unity Physics collision world and colliders on environment geometry are required for both probe sets; if the singleton is unavailable, the controller falls back to unobstructed kinematic movement and reports no ground contact.
- Wheel anchors must be assigned in front-left, front-right, rear-left, rear-right order and positioned at nominal wheel-hub ride height. Probe placement must be tuned so the rays begin outside the vehicle's own collision geometry. The current self-filter excludes the vehicle root entity; child collider filtering and compound-collider behaviour still require validation in Unity.
- Damage-driven performance, passenger camera transitions and client-side vehicle HUD remain outstanding.
- The player seat-follow system and vehicle transform update order still need validation in Unity.
- No Unity compile, prefab bake, runtime, Android or multiplayer test has been run.
