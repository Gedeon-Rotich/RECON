# RECON Battle Royale Aircraft Deployment and Paid Redeployment

## Approved gameplay direction

Battle Royale uses a transport aircraft for initial insertion and scheduled redeployment passes. Players choose when to jump and steer their parachutes toward a landing area. Eliminated players may purchase one return to the match with in-match cash, then wait for the next eligible aircraft pass.

The aircraft and every gameplay decision around it are server-authoritative. The plane's route, pass schedule, boarding manifest, purchase validation, jump eligibility, parachute state, landing validation, and redeployment count must never be trusted from client-submitted coordinates or local UI state.

## Initial insertion

1. Once the admitted roster is ready, the server starts the match's initial deployment phase.
2. A transport plane follows a configured route across the map at a configured altitude and speed.
3. All admitted players begin aboard or in an aircraft staging state; no player is ground-spawned at the temporary network-ID grid position.
4. Each player can request a jump while the plane is in the valid jump corridor.
5. The server accepts the jump request once, detaches that player from the aircraft, and starts the parachute descent state.
6. The player steers horizontally while the server simulates/validates the descent and landing.
7. A landing is accepted only at a valid, collision-safe position within the configured map bounds. The server applies the normal player spawn/loadout state at touchdown.

A player who does not jump before the aircraft exits the corridor needs an explicit server-defined resolution (for example, automatic jump at the route end); do not silently place them at an arbitrary world coordinate.

## Scheduled aircraft passes

- The first aircraft pass is the initial insertion.
- After the match begins, redeployment aircraft pass on a configurable interval.
- Initial tuning proposal: one pass every 180 seconds (3 minutes), with the interval exposed in match configuration.
- A pass has a bounded jump/boarding window and a server-generated pass sequence number.
- The server publishes the next pass countdown and current aircraft/deployment phase to clients.
- A redeployment pass does not pause the safe zone or match clock.
- Stop accepting redeployment purchases when the match is completed, the final redeployment cutoff is reached, or no valid redeployment window remains.

The 180-second interval is a proposed starting value for playtesting, not a final balance decision.

## Paid redeployment economy

- Currency display name: **Cash** (in-match currency; not premium-money or real-money currency).
- Proposed first redeployment price: **12,000 Cash**.
- One paid redeployment per player per match in the initial ruleset.
- A player can purchase only while eliminated, while the match is active, before the final redeployment cutoff, and while at least one future aircraft pass is scheduled.
- The purchase is a server-side atomic transaction: validate identity/state/balance, debit exactly once, record the redeployment entitlement, and enqueue the player for the next eligible pass.
- Repeated requests, reconnects, retries, or duplicated RPCs must not debit twice or grant multiple seats.
- If the purchase cannot be committed, do not debit. If a committed purchase cannot be fulfilled because the match ends or the aircraft schedule is cancelled, the server must apply a documented refund policy.
- Clients may request a purchase but may never submit the balance or price as authoritative values.

The current ECS project does not yet contain a unified authoritative cash wallet/economy. Therefore, the 12,000 Cash price is a configurable design target and must not be wired to a fabricated or client-owned balance. The economy foundation (server-owned wallet, cash pickup/earning sources, replication, persistence/round reset, and anti-duplicate transaction ledger) is a prerequisite for enabling paid redeployment.

## Redeployment flow

1. An eliminated player sees a **REDEPLOY — 12,000 CASH** option while eligible.
2. Server validates the eliminated player's authenticated roster identity, match state, redeploy allowance, cutoff, and wallet balance.
3. Server commits the debit and entitlement exactly once.
4. Player enters a **WAITING FOR AIRCRAFT** state and sees the next pass countdown.
5. At the next scheduled pass, the server includes that player in the redeployment manifest.
6. Player boards the aircraft staging state, chooses when to jump, and parachutes toward a chosen landing location.
7. On valid touchdown, the server restores the player to active status with the defined redeployment loadout and resets the per-life combat state as specified by match rules.
8. The player's redeployment entitlement is consumed. The same player cannot buy another return in this match.

Redeployed players must not retain an eliminated Ghost as an active combatant, and the server must prevent two live player Ghosts for the same authenticated player identity.

## Parachute and landing rules

- Aircraft position and velocity are generated by the server from the configured route.
- Jump requests are accepted only inside the current aircraft jump window.
- Parachute steering input is bounded and server-simulated.
- Descent speed, horizontal steering speed, minimum deployment altitude, and landing animation are configurable.
- The server checks map bounds, valid terrain/ground, collision clearance, and proximity to other players before finalizing touchdown.
- If a requested landing location is unsafe, the player continues descending and the server chooses a nearby safe fallback; never teleport to an unchecked client-provided point.
- Parachuting players remain vulnerable only according to an explicit game rule. Initial recommendation: no weapon firing while in aircraft/parachute state; define whether incoming damage is enabled during descent before implementation.

## Squad and anti-abuse rules

- Redeployment preserves the original squad assignment.
- A squad member's purchase does not pay for another member unless a future explicit squad purchase feature is designed.
- Cash debit and entitlement are keyed to the authenticated player ID and match ID, not transient Netcode NetworkId.
- Redeployment is disabled after match completion and at a configurable final-zone cutoff.
- Server validates that the player was eliminated in this match and has not already used redeployment.
- Reconnects must recover the server-side purchase/queue state; client PlayerPrefs are never proof of payment.

## Implementation sequence

1. Build the authoritative Cash economy: wallet component, replicated balance, cash pickups/earning, server-side transactions and anti-duplicate ledger.
2. Add match configuration for plane route, altitude, speed, pass interval, jump window, redeploy price, per-player limit, and final cutoff.
3. Add ECS aircraft and deployment state with server-owned route progression and replicated HUD snapshot.
4. Add jump request RPC and server-controlled parachute movement/landing.
5. Add paid redeployment request, wallet debit, entitlement queue, aircraft manifest and one-life-per-match enforcement.
6. Add visuals/audio, plane animation, parachute animation, map route indicator, jump prompt, countdown and redeploy UI.
7. Validate in Unity with dedicated server and multiple clients, then profile 100-player server load and Android performance.

## Current implementation status

This document records the approved design only. The current spawn code still uses a temporary network-ID grid for new players, and there is no authoritative cash wallet, aircraft ECS, parachute controller, or paid redeployment transaction yet. Those must be implemented and tested before the feature can be called playable.
