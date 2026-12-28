# RECON Battle Royale Aircraft Deployment and Paid Redeployment

## Approved gameplay direction

Battle Royale uses a transport aircraft for initial insertion and scheduled redeployment passes. Players choose when to jump and steer their parachutes toward a landing area. Eliminated players cannot purchase their own return. In Duo/Team modes, only a living teammate from their original squad can sponsor their redeployment using that teammate's match-earned gameplay Cash. After validation and payment, the eliminated player immediately drops from the sky at a server-selected point slightly below aircraft altitude, directly above the sponsor's current location; no aircraft pass is required. In Solo mode, the player receives one free redeployment on the next incoming aircraft. If eliminated again, they are sent to **Recommission**.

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
- The match must be active and before the final redeployment cutoff. A future aircraft pass is not required for a teammate-sponsored Duo/Team drop because it is an immediate skyfall. Solo's one free redeployment does require the next scheduled aircraft pass.
- The purchase is a server-side atomic transaction: validate sponsor identity and squad membership, target elimination and redeploy eligibility, match state, and sponsor's match-wallet balance; debit the sponsor exactly 4,000 once; record the target's entitlement; and enqueue the target for the next eligible pass.
- Repeated requests, reconnects, retries, or duplicated RPCs must not debit twice or grant multiple seats.
- If the purchase cannot be committed, do not debit. If a committed purchase cannot be fulfilled because the match ends or the aircraft schedule is cancelled, the server must apply a documented refund policy.
- Clients may request a purchase but may never submit the balance or price as authoritative values.

The ECS player Ghost now has a replicated `MatchCash` wallet field. A dedicated server pickup kind credits it from world cash pickups, and the gameplay HUD displays `MATCH CASH` from the replicated snapshot. The wallet starts at zero on a fresh player Ghost and is part of the existing authoritative player recovery snapshot. It is not read from or synchronized with lobby/account currency. To add the pickup in Unity, create a networked Ghost prefab with `RECONLootItemAuthoring`, select `MatchCash`, set its `Amount` to the desired pickup value, then add that prefab to the `RECONLootSpawnerAuthoring` weighted loot table and assign spawn points. The code does not invent or automatically create art/prefabs. Cash pickup prefabs still need to be authored and added to the weighted loot table in the Unity project. The atomic teammate redeployment debit/entitlement ledger is not yet implemented.

## Redeployment flow

1. A living teammate sees the eliminated squadmate in the squad status panel and can select **REDEPLOY TEAMMATE — 4,000 MATCH CASH**.
2. Server validates the sponsor's authenticated roster identity, original squad membership, living status, and match-wallet balance; it also validates the target's eliminated status, squad membership, redeploy allowance, match state, and cutoff.
3. Server debits exactly 4,000 from the living sponsor's match wallet and records the target's entitlement exactly once. The eliminated player pays nothing.
4. Server places the target into an immediate skyfall state at a safe point slightly below aircraft altitude and directly above the sponsor's live server-authoritative position.
5. The server controls the fall, landing validation, and return to active status. No aircraft is involved in teammate-sponsored redeployment.
6. The entitlement is consumed. The same target cannot be sponsored again in the initial ruleset.

Redeployed players must not retain an eliminated Ghost as an active combatant, and the server must prevent two live player Ghosts for the same authenticated player identity.

## Squad wipe, Solo redeployment, and Recommission

- In Duo and Team modes, the server counts living members by the trusted Matchmaker squad ID. When a squad has no living members, that squad is eliminated as a unit and all its members are returned to the lobby. Other squads continue playing.
- If all squads are eliminated, the match ends with no winner. Otherwise, the match ends when one squad remains; the surviving squad is the winner.
- A living teammate can only sponsor an eliminated member while at least one squadmate remains alive. Once the whole squad is wiped, no sponsorship can revive that squad.
- In Solo mode, the player's first elimination grants one free redeployment from the next scheduled incoming aircraft.
- If that player is eliminated again after using the free aircraft redeployment, they enter **Recommission**: a dedicated 1v1 jail-style arena. The opponent must be another eliminated Solo player; never pair members of the same squad/team. Pairing is server-authoritative.
- If the player wins Recommission, they return to the Battle Royale by skyfalling from an altitude slightly above the current aircraft altitude and also above their recorded elimination position. They may steer/glide toward a landing location of their choice; the server validates and simulates the descent and landing.
- If the player loses Recommission, or is eliminated during that duel, they are permanently eliminated for that match and returned to the lobby. There is no second Recommission attempt.
- After returning from a Recommission win, another elimination sends the Solo player directly to the lobby. Recommission is a one-time last chance.
- **Recommission** is the feature name replacing the Warzone Gulag reference; it is not called Gulag anywhere in RECON's player-facing UI.

## Recommission jail arena authoring

The first Unity-side arena code is `RECONRecommissionArenaAuthoring.cs`. The server-side elimination flow is in `RECONServerEliminationFlowSystem.cs`: it records first/second/third Solo eliminations as aircraft pending, Recommission queue, and return-to-lobby; it marks multi-player squads for return together when no member remains alive. The state is attached to the player Ghost prefab by `RECONPlayerSpawnerAuthoring` and replicated for client presentation. Place one authoring GameObject in the dedicated-server Entities SubScene and assign:

- `Arena Center`: center point for the duel area.
- `Player One Spawn` and `Player Two Spawn`: separate duel start transforms. Baking rejects points that are too close together or outside the configured radius.
- `Arena Radius`: arena boundary radius (initial default 35 m).
- `Duel Time Limit`: initial default 90 seconds; duel timeout resolution still needs implementation.
- `Return Above Aircraft` and `Return Above Elimination`: minimum vertical offsets used by the future winning skyfall system. The winning player's actual return height must satisfy both constraints, not merely one.

The arena layout is baked. The server elimination tracker records Solo progression and multi-player squad wipes. `RECONServerRecommissionDuelSystem.cs` pairs two queued Solo players only when their trusted squad IDs differ, places them at the two baked arena spawns, restores duel health, enforces the arena radius and duel timer, and sets the winner to `ReturnSkyfall` and loser to `ReturnToLobby` (a timeout returns both to lobby). It runs one duel at a time in the configured arena. `RECONEliminationReturnController.cs` watches the local Ghost's server-replicated ReturnToLobby state and invokes the existing persistent party-return flow. The duel arena must prevent outside players and other active BR combatants from damaging participants.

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

1. Complete and validate Cash pickup prefab/loot-table authoring in Unity; add an atomic server-side teammate sponsorship transaction ledger.
2. Implement squad-wipe lobby return, Solo first-death aircraft redeployment, and the Recommission 1v1 queue, duel resolution, win skyfall, and loss-to-lobby lifecycle.
3. Add match configuration for plane route, altitude, speed, pass interval, jump window, redeploy price, per-player limit, and final cutoff.
4. Add ECS aircraft and deployment state with server-owned route progression and replicated HUD snapshot.
5. Add jump request RPC and server-controlled parachute movement/landing.
6. Add paid redeployment request, wallet debit, immediate teammate skyfall, aircraft manifest for Solo free redeployment, and per-mode limits.
7. Add visuals/audio, plane animation, parachute animation, map route indicator, jump prompt, countdown and redeploy UI.
8. Validate in Unity with dedicated server and multiple clients, then profile 100-player server load and Android performance.

## Current implementation status

Match-only wallet field, server pickup credit, and HUD display are implemented in source. The server-side state tracker and first Recommission queue/duel resolver are implemented in source. The client return controller connects ReturnToLobby state to the persistent party return coordinator. Still missing: actual aircraft insertion and Solo first redeployment, winner skyfall/glide from the required altitude, arena isolation from outside damage/players, multi-arena concurrency, atomic teammate sponsorship debit, and live Unity validation. The client return controller must be added to the gameplay scene and wired to the post-match return coordinator. Cash pickup prefabs and loot-table wiring still require Unity Editor setup. The current spawn code still uses a temporary network-ID grid for new players. None of these systems has been validated in Unity runtime.

## Aircraft route scheduler — first implementation stage

The first aircraft code stage is now represented by:
- `RECONAircraftDeploymentAuthoring.cs`: add one authoring object to the dedicated-server Entities SubScene, assign two route endpoint transforms, and configure altitude, speed, pass interval, and final redeployment cutoff.
- `RECONServerAircraftDeploymentSystem.cs`: server-only linear route scheduler. It starts the initial pass only after the trusted roster is ready, pauses match warmup until that initial pass finishes, then schedules repeat passes while the match is active and before the cutoff.
- `RECONMatchRuntime`: replicates aircraft phase, pass sequence, position, altitude, current pass timer, jump-window timer, and next-pass countdown to every player Ghost.
- `RECONGameplayHUD`: displays initial aircraft transit, next-pass countdown, active redeployment pass, and closed state.

Initial tuning defaults: altitude 450 m, speed 65 m/s, repeat interval 180 seconds, final cutoff 120 seconds. These are configuration starting points, not final balance values. Route endpoints are flattened to the map plane; aircraft altitude is applied separately.

**Important boundary:** this stage schedules and replicates an aircraft route only. It does not yet create a visible aircraft mesh, board players, process a jump request, attach a parachute, or move players through the air. The next aircraft stage must add the player boarding/manifest state and server-validated jump/parachute/landing pipeline. A SubScene must contain exactly one valid aircraft authoring object; without it, the initial aircraft phase remains unstarted and warmup does not advance.
