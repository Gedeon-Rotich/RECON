# RECON Cover Animation Setup

The ECS player movement state replicates crouch, cover, and a corner-transition sequence.
The visual animation controller exposes configurable Animator parameters:

- `Crouched` — bool; true while crouched.
- `InCover` — bool; true while attached to a validated cover surface.
- `CoverTransition` — trigger; fired when a corner transition is accepted.

## Unity setup

1. Add `CharacterAnimationController` and `RECONEntityAnimationBridge` to the locally
   controlled player visual GameObject (the same object as its Animator).
2. Add the three parameters above to the Animator Controller.
3. Blend standing/crouch locomotion using `Crouched`; blend cover idle/movement using
   `InCover`; use `CoverTransition` for a short corner-turn animation.
4. Keep root motion disabled: ECS Character Controller remains authoritative for movement.

The bridge currently drives the locally owned avatar only. Remote avatar binding still needs
a stable Ghost-to-visual-proxy owner/entity mapping. Animation clips and Animator Controller
assets are not included. Unity compilation and runtime validation have not been performed.
