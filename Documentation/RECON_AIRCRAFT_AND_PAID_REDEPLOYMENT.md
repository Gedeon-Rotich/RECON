# RECON aircraft insertion and redeployment rules

## Aircraft insertion

- Initial deployment begins after the trusted match roster is ready.
- Players board the server-controlled aircraft, choose when to jump, and steer their parachutes.
- Later aircraft passes are scheduled at the configured interval (default 180 seconds) until the final redeployment cutoff.
- Players still aboard when a pass ends are automatically dropped.
- The server owns pass timing, boarding eligibility, jump acceptance and deployment state.

## Elimination rules

- Solo first elimination: one free redeployment on the next scheduled aircraft.
- Solo second elimination: enter Recommission, a 1v1 arena against an eliminated player from a different squad.
- Recommission win: immediate skyfall; the server chooses an altitude above both the aircraft altitude and the player's recorded elimination position.
- Recommission loss, or another elimination after winning Recommission: return to lobby.
- Duo/squad: if every member is eliminated, the whole squad returns to lobby.
- If a squad still has a living member, that member may sponsor an eliminated teammate.

## Teammate-sponsored redeployment

- Fixed cost: **4,000 Cash**.
- Cash is earned and stored only in the live match wallet. Lobby/account balance, premium currency and real-money purchases are not consulted.
- Only a living, active player may sponsor a teammate in the same server-assigned squad.
- The target must be eliminated, waiting for sponsorship, and must not have used a sponsored redeployment earlier in the match.
- The dedicated server validates the match state, sponsor life state, squad identity, target state, one-use flag and match Cash balance.
- The server deducts exactly 4,000 and grants the target entitlement in one server simulation transition. Duplicate/replayed requests fail after the target state changes.
- The revived teammate starts an immediate freefall at the sponsor's XZ position, above the sponsor and below aircraft altitude when the configured aircraft altitude permits. They do not wait for a scheduled pass.
- The revived player receives full health and zero armor; they keep their squad assignment and existing inventory.

## Current source implementation

- `RECONServerTeammateRedeploymentSystem.cs` performs the server-side validation, debit and immediate skyfall.
- `RECONPlayerInput` carries the selected teammate NetworkId and one-shot sponsor request through Netcode input.
- `MobileInput.SelectSponsorRedeployTarget(int)` is the integration hook for the squad roster UI to select an eliminated teammate.
- `RECONGameplayHUD.SelectTeammateForRedeployment(int)` exposes the same selection hook; the 4,000-Cash button appears when a target is selected and the local replicated state permits a request.
- The server treats the submitted NetworkId as an untrusted selector only. It independently verifies the target against the authoritative Ghost owner, squad ID, elimination state and one-use flag.

## Scene and UI integration still required

The current gameplay HUD has the purchase button and a public target-selection hook, but a full squad roster panel that lists eligible eliminated teammates and calls `SelectTeammateForRedeployment` still needs to be connected. Until that panel is integrated, the button cannot independently discover or select a teammate. A failed request does not debit Cash.

## Validation boundaries

GitHub CI checks source contracts and Cloud Code JavaScript syntax. It does not compile C#, bake Entities, run the Unity Editor, validate the mobile layout, or run a live dedicated-server/multi-client match. Detailed terrain, water, slope and landing obstruction checks also remain outstanding.
