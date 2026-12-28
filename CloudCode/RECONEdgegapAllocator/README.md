# RECON Edgegap Matchmaker allocator module

This is a Unity Cloud Code **module** for Matchmaker's hosting-provider integration. It is separate from the existing Cloud Code JavaScript matchmaking ticket script.

## Functions

- `Matchmaker_AllocateServer`: receives authoritative Matchmaker match properties, extracts valid public IPv4 `player_ip` placement hints, and creates one Edgegap deployment.
- `Matchmaker_PollAllocation`: polls the exact Edgegap request ID and returns `pending`, `allocated` with the external IP/port, or `error`.

The implementation follows Unity's official Cloud Code Matchmaker allocator contract and Edgegap's documented v2 deployment/v1 status API.

## Required Unity Secret Manager secrets

- `EDGEGAP_API_TOKEN` — Edgegap API token.
- `RECON_EDGEGAP_APPLICATION` — exact Edgegap application name.
- `RECON_EDGEGAP_VERSION` — exact deployed version.
- `RECON_EDGEGAP_PORT_NAME` — exact Edgegap UDP port mapping name, usually `gameport`.

Grant this Cloud Code module access to these secrets. Never place them in the client, game repo runtime assets, or server container.

## Matchmaker configuration

Configure the RECON Battle Royale queue's pool with **Hosting via Cloud Code**, module name matching the deployed module, allocation function `Matchmaker_AllocateServer`, and polling function `Matchmaker_PollAllocation`. Configure a direct-IP network connection for dedicated server hosting.

The Matchmaker ticket's player custom data must contain `player_ip` for each player. **The current `CloudCode/RECONMatchmaking/RECONPartyMatchmaking.js` does not populate this field yet**, so the allocator deliberately fails closed until a trusted placement-input path is implemented and connected. Do not enable this allocator in the live pool yet. These values are placement hints only; they are not identity or admission proof. The module rejects missing/invalid placement inputs instead of silently deploying to a hard-coded dummy region. The dedicated server must still validate RECON's signed admission credential and expected roster.

## Important integration boundaries

- This allocator returns connection IP/port through Matchmaker's allocation response; Matchmaker then updates the matched tickets. It does not publish the endpoint through the party-session properties in `RECONMultiplayerServicesBridge`. The client flow must use the assigned Matchmaker result or a separately authenticated server-to-server bridge.
- The current RECON party Cloud Code JS flow creates a party group ticket. Before production, confirm its ticket queue is configured to use this allocator and verify that the Matchmaker results expose the complete party-expanded roster.
- This module does not implement durable allocation idempotency/reconciliation for an ambiguous Edgegap create timeout. An ambiguous create outcome must be reconciled operationally; do not blindly invoke a second allocation.
- The coordinator's existing recovery deployment path remains separate and unchanged.
- This source has not yet been exercised against an Edgegap account or deployed Cloud Code module. The first CI build exposed an invalid factory-interface member; that compile issue has been corrected. Deploy and test in a non-production app first.

## References

- Unity Matchmaker ticket allocation flow: https://docs.unity.com/en-us/mps-sdk/matchmaking/mm-ticket-flow
- Unity official Edgegap allocator sample: https://github.com/Unity-Technologies/matchmaker-hosting-providers/tree/main/modules/EdgegapAllocator
- Edgegap deployment API: https://docs.edgegap.com/docs/api/dedicated-servers
