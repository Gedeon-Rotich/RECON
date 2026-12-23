# RECON - Character Animation Setup

## 1. Purpose

This guide explains how to configure the character animation
system in Unity.

RECON will support:
- Idle
- Walking
- Running
- Jumping
- Falling
- Landing

## 2. Required Components

Each playable character should have:

- Animator
- CharacterController
- PlayerMotor
- CharacterAnimationController

## 3. Animator Parameters

Create these parameters in the Animator:

| Parameter | Type |
|---|---|
| MoveSpeed | Float |
| Grounded | Bool |
| Jump | Trigger |

These names must match the scripts.

## 4. Animation States

Create the following animation states:

1. Idle
2. Walk
3. Run
4. Jump
5. Fall
6. Land

## 5. Movement Transitions

Idle to Walk:
- MoveSpeed greater than 0.1

Walk to Run:
- MoveSpeed greater than 0.6

Movement to Idle:
- MoveSpeed less than 0.1

Jump:
- Jump trigger activated

Falling:
- Grounded is false and character is descending

Landing:
- Grounded becomes true after falling

## 6. Character Model Requirements

The character model should:

- Use a humanoid rig.
- Have correctly configured bones.
- Support Unity Humanoid retargeting.
- Have animations compatible with the rig.

## 7. Important Integration Note

PlayerMotor currently controls some Animator parameters directly.

CharacterAnimationController provides an additional
animation interface. Its methods must be connected to
the gameplay scripts during Unity integration.

Avoid having two scripts independently control the
same Animator parameters.

## 8. Future Improvements

- Weapon-holding animations
- Reload animations
- Aim and shooting animations
- Crouching
- Prone movement
- Sprinting
- Multiplayer animation synchronization
