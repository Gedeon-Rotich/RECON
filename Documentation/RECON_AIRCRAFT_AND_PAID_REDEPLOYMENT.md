# RECON Battle Royale Aircraft Deployment and Paid Redeployment

## Approved gameplay direction

Battle Royale uses a transport aircraft for initial insertion and scheduled redeployment passes. Players choose when to jump and steer their parachutes toward a landing area. Eliminated players cannot purchase their own return. Only a living teammate from their original squad can sponsor their redeployment, using that teammate's match-earned gameplay Cash. The eliminated player then waits for the next eligible aircraft pass.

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
- Redeployment price: **4,000 match Cash** per eliminated teammate.
- Only a living teammate in the eliminated player's original squad can initiate and pay for the redeployment. The eliminated player cannot buy their own return, and players from other squads cannot sponsor it.
- The 4,000 Cash must come from the sponsoring teammate's **gameplay-earned match wallet**: for example, Cash collected or earned during that Battle Royale match. Lobby currency, account-wide balances, premium currency, purchases, and cash carried from previous matches are never eligible.
- Match Cash starts fresh for each match and is kept separate from lobby/account currency.
- One redeployment per eliminated player per match in the initial ruleset. The sponsor must be alive, have at least 4,000 available match Cash, and the target must be an eligible eliminated squadmate.
- The match must be active, before the final redeployment cutoff, and have at least one future aircraft pass scheduled.
- The purchase is a server-side atomic transaction: validate sponsor identity and squad membership, target elimination and redeploy eligibility, match state, and sponsor's match-wallet balance; debit the sponsor exactly 4,000 once; record the target's entitlement; and enqueue the target for the next eligible pass.
- Repeated requests, reconnects, retries, or duplicated RPCs must not debit twice or grant multiple seats.
- If the purchase cannot be committed, do not debit. If a committed purchase cannot be fulfilled because the match ends or the aircraft schedule is cancelled, the server must apply a documented refund policy.
- Clients may request a purchase but may never submit the balance or price as authoritative values.

The current ECS project does not yet contain a unified authoritative match-cash wallet/economy. The 4,000 Cash price must not be wired to a fabricated, lobby, account-wide, or client-owned balance. The economy foundation must provide a server-owned per-match wallet, gameplay Cash pickup/earning sources, replicated match balance, match-start reset, separation from lobby currency, and an anti-duplicate transaction ledger before paid redeployment can be enabled.

## Redeployment flow

1. A living teammate sees the eliminated squadmate in the squad status panel and can select **REDEPLOY TEAMMATE — 4,000 MATCH CASH**.
2. Server validates the sponsor's authenticated roster identity, original squad membership, living status, and match-wallet balance; it also validates the target's eliminated status, squad membership, redeploy allowance, match state, and cutoff.
3. Server debits exactly 4,000 from the living sponsor's match wallet and records the target's entitlement exactly once. The eliminated player pays nothing.
4. The eliminated player enters a **TEAMMATE REDEPLOYED — WAITING FOR AIRCRAFT** state and sees the next pass countdown.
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
- Only a living member of the eliminated player's original squad may sponsor them. No self-purchase, cross-squad sponsorship, or lobby-to-match transfer is allowed.
- The sponsor's match Cash is debited; the target's balance is not charged.
- Cash debit and entitlement are keyed to the authenticated sponsor/target player IDs and match ID, not transient Netcode NetworkIds.
- Redeployment is disabled after match completion and at a configurable final-zone cutoff.
- Server validates that the player was eliminated in this match and has not already used redeployment.
- Reconnects must recover the server-side purchase/queue state; client PlayerPrefs are never proof of payment.

## Implementation sequence

1. Build the authoritative **match-only Cash economy**: separate wallet component, replicated match balance, gameplay cash pickups/earning, fresh balance each match, no lobby currency access, server-side transactions and anti-duplicate ledger.
2. Add match configuration for plane route, altitude, speed, pass interval, jump window, redeploy price, per-player limit, and final cutoff.
3. Add ECS aircraft and deployment state with server-owned route progression and replicated HUD snapshot.
4. Add jump request RPC and server-controlled parachute movement/landing.
5. Add paid redeployment request, wallet debit, entitlement queue, aircraft manifest and one-life-per-match enforcement.
6. Add visuals/audio, plane animation, parachute animation, map route indicator, jump prompt, countdown and redeploy UI.
7. Validate in Unity with dedicated server and multiple clients, then profile 100-player server load and Android performance.

## Current implementation status

This document records the approved design only. The redeployment sponsor is a living squadmate, and the 4,000 cost comes only from that sponsor's gameplay-earned Cash in the current match—not lobby currency. The current spawn code still uses a temporary network-ID grid for new players, and there is no authoritative cash wallet, aircraft ECS, parachute controller, or paid redeployment transaction yet. Those must be implemented and tested before the feature can be called playable.
