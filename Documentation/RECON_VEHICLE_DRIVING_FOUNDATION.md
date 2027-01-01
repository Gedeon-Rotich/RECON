# RECON server vehicle driving foundation

## Controls
- The existing movement stick/WASD vertical axis is throttle forward and reverse.
- The existing horizontal axis steers.
- The existing Sprint control acts as a handbrake while seated; it remains sprint outside vehicles.
- Pressing the opposite movement direction applies service braking until speed reaches zero; reverse/forward acceleration begins on a subsequent simulation tick. Releasing the movement control applies coast deceleration.
- Vehicle interaction remains the enter/exit request.

## Server authority
- Only a player with a server-assigned driver link can control a vehicle.
- The driver network ID must match the vehicle's server-owned driver seat.
- Destroyed vehicles ignore drive input.
- Vehicle transform, speed and steering input are written by the server.
- The vehicle Ghost variation includes the complete current replicated vehicle snapshot: damage, puncture/destruction, horn event data, speed, steering, ground contact, ground normal and slope angle.

## Wheel suspension telemetry
- Each wheel contact sample stores current and previous compression, compression velocity, and an estimated support load.
- Estimated support load is calculated as max(0, spring stiffness × compression + damper strength × compression velocity). Positive compression velocity means the suspension is compressing.
- This is a diagnostic estimate only. It is not applied to a rigid body and does not represent a validated physical suspension force.

## Dynamic-body readiness gate
- Every baked vehicle root receives a server-maintained `RECONVehiclePhysicsReadiness` component and an explicit `RECONVehicleMotionAuthorityState`.
- The server checks for `PhysicsMass`, `PhysicsVelocity` and `PhysicsCollider` on that same root entity.
- `MissingRequirements` bit flags: bit 0 = missing mass; bit 1 = missing velocity; bit 2 = missing collider component; bit 3 = non-dynamic or invalid mass/inertia (non-positive/non-finite inverse mass, or negative/non-finite inverse inertia); bit 4 = collider blob is not created; bit 5 = non-finite linear or angular velocity.
- `IsReady` becomes true only when all six checks pass. The handoff state then moves from `Kinematic` to `ReadyInactive`; it does not activate a dynamic controller.
- The checker also rejects non-finite initial velocity and invalid mass/inertia values before the handoff. This is still a preflight, not proof that collider geometry is sensible, that the entity participates in the intended physics world, or that Ghost/physics system ordering is correct. Those require Unity prefab and runtime validation.
- No components are added automatically by the checker. This prevents silently converting the current kinematic vehicle into a partially configured rigid body.

## Drive tuning validation
The vehicle baker validates every serialized drive-tuning value before the server controller can use it. The status component groups invalid values into eight bit flags: bit 0 = forward/reverse speed; bit 1 = acceleration, service braking, handbrake braking and coasting; bit 2 = steering rate; bit 3 = obstacle probe settings; bit 4 = ground probe settings; bit 5 = slope threshold and speed multiplier; bit 6 = speed-sensitive steering multipliers; bit 7 = contact-aware acceleration and chassis-stability assistance settings. Non-finite and out-of-range values mark the configuration invalid. Safe fallback values are still baked to prevent NaN/Infinity from entering the component, but the server drive system refuses to move a vehicle whose validation status is false. Inspector attributes alone are not treated as runtime validation.

## Contact-aware acceleration assistance
- When a vehicle has a valid four-wheel authoring layout and exactly four wheel contact samples, the server counts grounded wheels from the latest completed contact-sampling tick.
- The acceleration multiplier is linearly interpolated from the configured minimum (default 0.4) at zero grounded wheels to 1.0 at four grounded wheels. One, two and three grounded wheels receive proportional intermediate values. This avoids granting full acceleration when the wheel probes report limited ground contact.
- The multiplier is applied only to positive/negative throttle acceleration toward the requested target speed. Service braking, handbrake braking and coasting are not weakened by this assist.
- If wheel setup is absent, invalid or incomplete, this assist is not applied and the existing acceleration setting is used. That is a deliberate fallback, not a claim that the vehicle has grip.
- This is a coarse contact-aware arcade acceleration cap. It does not calculate tyre slip, per-wheel torque, friction coefficients, load transfer, wheel spin or actual traction forces. The contact sample is one simulation tick behind the drive update because the wheel sampler runs after the drive system.

## Chassis tilt and stability assistance
- When ground probes find at least one valid surface, the server compares the vehicle's local up vector with the averaged ground normal. The resulting angle is a coarse chassis-to-ground tilt magnitude that combines pitch and roll; it is not a pure roll measurement and should not be presented as one.
- Default assistance begins reducing the permitted speed above 18 degrees of chassis-to-ground tilt and reaches its strongest cap at 55 degrees. At maximum risk, the permitted speed is 35% of the configured maximum forward/reverse speed. The cap is approached using service-brake deceleration rather than snapping the vehicle's speed.
- This is conservative kinematic handling assistance only. It does not apply anti-roll torque, suspension forces, wheel forces or automatic vehicle righting. It also cannot reliably classify airborne attitude because the assistance is inactive without ground-probe hits.
- The tilt thresholds and minimum speed multiplier are validated with the other contact-assist settings under drive-config status bit 7. Invalid values make the vehicle drive configuration invalid, so the server refuses to drive it.

## Kinematic braking response
- Opposite-direction throttle input does not immediately command reverse/forward speed. While the current speed and throttle have opposite signs, the server reduces speed toward zero using `BrakeDeceleration`; acceleration in the requested direction begins only after the vehicle reaches zero.
- Releasing throttle uses `CoastDeceleration` to approach zero. The seated Sprint input uses the separately tuned, stronger `HandbrakeDeceleration`.
- The handbrake value is validated as finite and within 0.1–180 m/s²; service brake and coast values retain their existing ranges. Invalid braking/coasting authoring invalidates the whole drive configuration, so the server refuses to move that vehicle.
- This is a scalar arcade/kinematic speed model. It does not model front/rear brake bias, wheel lock, ABS, tyre friction, traction control or physical braking forces.

## Speed-sensitive steering response
The kinematic controller now interpolates between configurable low-speed and high-speed steering multipliers. The low-speed value preserves manoeuvrability in tight spaces, while the high-speed value reduces yaw sensitivity as vehicle speed rises. Reverse movement reverses yaw direction. The high-speed multiplier must not exceed the low-speed multiplier. This remains an arcade/kinematic steering model; it is not front-axle wheel steering geometry and does not simulate tyre slip or lateral grip.

## Tuning and wheel-layout validation
Each vehicle root authoring component exposes forward/reverse speed, acceleration, braking/coasting, steering, obstacle-probe dimensions and ground-probe dimensions. Four downward probes (front-left, front-right, rear-left, rear-right) estimate ground contact and an averaged surface normal. Above the configured driveable-slope angle, the controller caps speed using the configured steep-slope multiplier.

The wheel authoring baker now validates the four wheel anchors as a complete set before adding wheel contact entries. It records missing-anchor and duplicate-anchor masks (bits 0..3 = front-left, front-right, rear-left, rear-right), and rejects non-finite or out-of-range radius, suspension rest length, suspension travel, spring stiffness or damper strength. If any check fails, the wheel buffer remains empty and the server contact sampler skips that vehicle rather than sampling a partial or duplicated suspension layout. This is bake-time source validation; the actual anchor positions, left/right orientation, scale and collider clearance still require inspection in Unity.

## Unity Physics package resolution
- The project Editor version recorded in `ProjectSettings/ProjectVersion.txt` is Unity 6000.7.0f1.
- Unity's 6000.7 documentation lists Unity Physics as a Core package and states Core package versions are fixed to a single version matching the Editor version. Do not guess a package version or manually pin an older release in `Packages/manifest.json`.
- In the matching Unity Editor, open Window > Package Management > Package Manager, select Unity Registry, locate Unity Physics (`com.unity.physics`), and install the Editor-provided version. Commit the resulting manifest and generated package lock file from that same Editor session.
- If Unity Physics is already available through the Editor's core package set, verify the resolved version and lockfile instead of adding a duplicate dependency.
- The repository currently has no `Packages/packages-lock.json` and its manifest does not list `com.unity.physics`. The GitHub snapshot alone cannot prove which packages are actually resolved on a developer machine.
- After resolution, verify the Entities/Netcode dependency graph and compile before implementing dynamic body authoring. The package installation step has not been performed from this GitHub-only workflow.

## Limitations and next physics prerequisites
- Three forward/reverse physics-world ray probes (left, centre, right) cap movement before obstacles using a configurable safety margin.
- Four chassis ground probes provide coarse contact/slope telemetry and a conservative speed cap only.
- The current kinematic drive system now writes transforms only while the explicit authority state is `Kinematic`. Passing the dynamic-body readiness gate changes the state to `ReadyInactive`, so kinematic writes stop. If a previously accepted body becomes invalid, the state becomes `Faulted` and both movement paths remain disabled. This prevents the transform-writing controller from fighting Unity Physics once a valid dynamic body is baked. Until a physics-driven drive system is added, a vehicle that passes the gate will not move; this is an intentional safe handoff, not completed dynamic driving.
- The controller remains kinematic: per-wheel contact/compression and estimated support load are telemetry, not a physical suspension. Contact-aware acceleration assistance is a grounded-wheel-count speed cap only, not physical traction control. Braking is scalar speed control; there is no physical brake torque, brake bias, ABS or traction-control model. Speed-sensitive yaw is an arcade handling aid, not front/rear axle steering or physical traction. There is still no dynamic rigid body, wheel collider, spring/damper force integration, tyre friction, physical anti-roll/rollover simulation or physically accurate slope traction. The new chassis-tilt speed cap is an arcade safety aid, not rollover physics.
- The repository manifest does not explicitly declare `com.unity.physics`, and no `Packages/packages-lock.json` is present. Existing Unity Physics references do not establish a resolved package version.
- Before applying forces, explicitly pin/resolve a compatible Unity Physics package and validate its API, then add and validate a dynamic body (mass, inertia, collider and physics-world participation) on the vehicle Ghost root. Do not combine kinematic transform writes with dynamic physics.
- Wheel anchors must be assigned in front-left, front-right, rear-left, rear-right order and positioned at nominal wheel-hub ride height. Probe placement must be tuned so rays begin outside the vehicle's own collision geometry. Child collider filtering and compound-collider behaviour still require validation in Unity.
- Damage-driven performance, passenger camera transitions and client-side vehicle HUD remain outstanding.
- The player seat-follow system and vehicle transform update order still need validation in Unity.
- No Unity compile, prefab bake, runtime, Android or multiplayer test has been run.
