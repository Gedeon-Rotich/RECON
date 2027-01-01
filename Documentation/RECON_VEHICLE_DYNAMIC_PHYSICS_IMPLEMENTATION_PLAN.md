# RECON dynamic vehicle physics implementation plan

## Purpose

This document defines the next implementation boundary for moving RECON vehicles from the current server-authoritative kinematic controller to server-authoritative Unity Physics. It is a source-side design contract, not an assertion that dynamic driving is already implemented.

The project is being prepared in GitHub before the Unity Editor workflow begins. Therefore this milestone deliberately avoids adding package-dependent force APIs, physics authoring components or guessed package versions.

## Current source baseline

- Vehicle seat assignment and driver authorization are server-owned.
- The existing arcade drive system writes the vehicle root `LocalTransform` and replicates speed, steering and ground telemetry.
- Three obstacle rays constrain the kinematic movement; four chassis probes estimate ground contact and slope.
- Per-wheel anchors and suspension compression telemetry exist, but estimated support force is diagnostic only.
- `RECONVehiclePhysicsReadiness` checks for `PhysicsMass`, `PhysicsVelocity` and a created `PhysicsCollider`, including a positive inverse mass.
- `RECONVehicleMotionAuthorityState` now explicitly tracks Kinematic, ReadyInactive, Dynamic (reserved) and Faulted states; only Kinematic permits the arcade controller to write transforms.
- The kinematic drive system skips a vehicle once that readiness gate passes. This prevents competing transform writers, but also means the vehicle needs a physics-driven controller before it can move in that state.

## Authority and ownership contract

1. The dedicated server is the only authority that applies vehicle forces, impulses, braking, steering and damage-related physics changes.
2. A client can submit ordinary player input only. It cannot directly write a vehicle rigid-body state or claim a driver seat.
3. The server must validate the existing driver link against the vehicle's server-owned driver network ID before accepting control input.
4. Passenger input must never affect throttle, steering, braking or handbrake.
5. Replicated vehicle state is a presentation/gameplay snapshot. It must not become a second client-writable source of truth for rigid-body motion.
6. A vehicle must have exactly one active movement authority per simulation tick: the kinematic controller or the dynamic physics controller, never both.
7. When a vehicle is not ready for dynamic physics, retain the current kinematic path. When it is ready, the kinematic path must remain disabled and the dynamic path must own motion.

## Required dynamic-body setup

The vehicle root must be validated as a coherent dynamic body, not merely as an entity that happens to contain three components. Unity prefab/baking validation must confirm:

- A dynamic mass and inertia suitable for the vehicle's mass distribution.
- A valid collider blob with correct dimensions, orientation and collision filters.
- Physics-world participation on the intended server simulation world.
- A transform and physics body configuration compatible with the project's Entities and Netcode versions.
- A Ghost configuration that replicates the authoritative rigid-body transform without introducing client-side authority over the body.
- Wheel anchor entities are present, correctly ordered and positioned at nominal wheel-hub ride height.
- Child/compound collider layout does not cause suspension probes to hit the vehicle itself.

Do not infer that these requirements are satisfied from the existing readiness flags alone.

## Dynamic controller responsibilities

The future physics-driven controller should be implemented as separate, reviewable stages:

### 1. Input and authority

- Read the predicted/server-simulated driver input using the same validated seat ownership path as the current drive system.
- Clamp throttle, reverse, steering and brake inputs.
- Reject destroyed vehicles and stale or invalid driver links.
- Keep handbrake semantics explicit rather than overloading unrelated passenger controls.

### 2. Wheel contact and suspension

- Sample each wheel's contact independently using the resolved Unity Physics query APIs.
- Calculate suspension compression from wheel-anchor position, contact distance, rest length and travel limits.
- Calculate spring and damper response using compression and compression velocity.
- Apply equal-and-opposite support forces to the chassis at each wheel's contact/attachment location as appropriate for the chosen solver model.
- Clamp invalid, non-finite and extreme force values.
- Do not treat the existing estimated support-force telemetry as an applied force.

### 3. Tyre forces and steering

- Derive longitudinal and lateral contact velocity at each wheel.
- Apply traction, braking and lateral grip with explicit friction limits.
- Reduce grip when airborne and avoid generating support force without valid contact.
- Implement steering angle only for steerable wheels; do not rotate the entire chassis directly.
- Include speed-sensitive steering and reverse behaviour without bypassing the rigid-body solver.

### 4. Stability and terrain

- Add anti-roll response only after per-wheel suspension is stable.
- Use the chassis centre of mass and inertia deliberately.
- Handle airborne state, steep slopes and rollover recovery as separate rules.
- Avoid artificial position snapping or direct transform writes while the dynamic body is active.

### 5. Replication and presentation

- Keep the server's physics body authoritative.
- Replicate the minimum required Ghost transform and gameplay snapshot.
- Build client-side wheel, steering and suspension visuals from replicated state/interpolation; visual wheel animation must not drive the server body.
- Keep audio and HUD presentation client-side while using server-confirmed gameplay events.

## Safe handoff state machine

The implementation must preserve an unambiguous transition:

- **Kinematic:** no valid dynamic-body readiness; current arcade movement owns the transform.
- **Ready but inactive:** body configuration has passed preflight, but the dynamic controller has not yet been enabled. This state should be treated as a configuration/development state, not a shippable gameplay state.
- **Dynamic:** validated physics body and controller are active; kinematic transform writes are disabled.
- **Faulted:** invalid body setup or runtime physics state; server records diagnostics and does not allow two controllers to fight over the entity.

The transition must not silently enable dynamic motion on a client or midway through a live match without a controlled server-side state change.

## Explicit movement-authority handoff
- Each vehicle root is baked with a server-owned `RECONVehicleMotionAuthorityState`, initially `Kinematic`.
- `Kinematic` is the only state in which the existing arcade controller may write `LocalTransform`.
- When the physics-readiness checks all pass, the readiness system changes the state to `ReadyInactive`. This is an intentional no-controller state: kinematic writes stop, but no dynamic forces are applied yet.
- `Dynamic` is reserved for a future server physics controller. No current system activates this state, and clients cannot request or assign it.
- If a body that had passed preflight later fails a readiness check, the state becomes `Faulted`. Both the kinematic and future dynamic paths must remain disabled until a deliberate server-side recovery/reset procedure is implemented.
- This state machine prevents an automatic fallback from partially configured or unstable physics back into kinematic transform writes. It is a source-level authority guard, not a completed dynamic vehicle controller.

## Validation gates before gameplay use

The first Unity Editor validation pass must cover:

1. Resolve Unity Physics from the matching Unity Editor package registry and commit the generated manifest/lockfile changes. Do not guess or manually pin a version.
2. Compile the full project with the resolved Entities, Netcode and Unity Physics dependency graph.
3. Bake a test vehicle and inspect the root body, mass, inertia, collider and wheel-anchor entities.
4. Confirm only the server dynamic controller writes the body during predicted server simulation.
5. Test flat-ground acceleration, reverse, braking and steering at low and high speed.
6. Test each wheel independently over bumps, curbs and uneven terrain.
7. Test slopes, airborne transitions, collisions and rollover behaviour.
8. Test driver disconnect, seat exit, vehicle destruction and invalid body setup.
9. Run a dedicated-server/client multiplayer test and verify Ghost interpolation and correction.
10. Profile physics cost with the intended number of vehicles and the 100-player match target.

A source commit, successful GitHub write or static code review is not a substitute for these checks.

## Current status

- This plan is committed as preparation while development is GitHub-first.
- No dynamic force integration is claimed. The explicit handoff state machine is implemented, but Dynamic activation and the physics-driven controller remain unimplemented.
- No Unity Physics package has been installed or resolved by this workflow.
- No Unity compile, bake, runtime, Android or multiplayer test has been run.
