# RECON Edgegap Matchmaker allocator module

This is a Unity Cloud Code **module** for Matchmaker's hosting-provider integration. It is separate from the existing Cloud Code JavaScript matchmaking ticket script.

## Functions

- `Matchmaker_AllocateServer`: receives authoritative Matchmaker match properties, requires a valid public IPv4 `player_ip` hint for every player, preserves one Edgegap placement entry per player (including shared NAT addresses), and creates one deployment only for a complete roster.
- `Matchmaker_PollAllocation`: polls the exact Edgegap request ID and returns `pending`, `allocated` with the external IP/port, or `error`.

The implementation follows Unity's official Cloud Code Matchmaker allocator contract and Edgegap's documented v2 deployment/v1 status API.

## Required Unity Secret Manager secrets

- `EDGEGAP_API_TOKEN` — Edgegap API token.
- `RECON_EDGEGAP_JOURNAL_API_URL` — HTTPS base URL of the trusted RECON recovery coordinator.
- `RECON_EDGEGAP_JOURNAL_API_TOKEN` — bearer token matching the coordinator's `RECON_EDGEGAP_JOURNAL_API_TOKEN`; keep it in Unity Secret Manager.
The operator-only `RECON_EDGEGAP_RECONCILIATION_TOKEN` belongs only in the coordinator's environment; never put it in Unity Secret Manager, Cloud Code, or client builds.
- `RECON_EDGEGAP_APPLICATION` — exact Edgegap application name.
- `RECON_EDGEGAP_VERSION` — exact deployed version.
- `RECON_EDGEGAP_PORT_NAME` — exact Edgegap UDP port mapping name, usually `gameport`.

Grant this Cloud Code module access to these secrets. Never place them in the client, game repo runtime assets, or server container.

## Matchmaker configuration

Configure the RECON Battle Royale queue's pool with **Hosting via Cloud Code**, module name matching the deployed module, allocation function `Matchmaker_AllocateServer`, and polling function `Matchmaker_PollAllocation`. Configure a direct-IP network connection for dedicated server hosting.

The party ticket script now reads each member's `recon_placement_ip` Lobby player-data property and copies a validated public IPv4 value into that player's Matchmaker `customData.player_ip`. Each member must publish this property from their own device after explicit lobby consent; missing or invalid values cause matchmaking to fail closed. This is a **client-controlled, spoofable placement hint**, not a trusted identity signal, anti-cheat input, or admission proof. Never use it to authorize a player or select their account. The runtime lobby now displays a disclosure and explicit placement-consent control. Before production, verify that Cloud Code can read the private Lobby property, test the HTTPS provider on Android, and approve a privacy policy and retention schedule. Do not enable this allocator in the live pool until those checks and the full Matchmaker-to-server assignment path pass in a non-production environment. The dedicated server must still validate RECON's signed admission credential and expected roster.

## Manual reconciliation of ambiguous allocations

Use the coordinator's operator-only token, never the Cloud Code journal token, for these endpoints:

- `GET /v1/edgegap/allocations/reconciliation/pending` lists up to 100 rows still in `creating` or `uncertain`.
- `POST /v1/edgegap/allocations/reconciliation/resolve` accepts one of two resolutions after an operator has inspected Edgegap:
  - `deployment-found`: provide the verified `providerRequestId`; the row becomes `created` and later callbacks reuse that exact request ID.
  - `no-deployment-confirmed`: omit `providerRequestId`; the row becomes terminal `rejected`. It is not automatically retried under the same match ID.

Example request body for a deployment that was found:

```json
{
  "matchId": "match-id-from-matchmaker",
  "rosterHash": "64-character-lowercase-sha256",
  "operatorId": "your-operator-id",
  "resolution": "deployment-found",
  "providerRequestId": "verified-edgegap-request-id",
  "evidenceReference": "incident-or-dashboard-reference"
}
```

The evidence reference is operator-supplied audit metadata, not cryptographic proof. Allocation audit rows are immutable. Never resolve an uncertain allocation as `no-deployment-confirmed` merely because the original request timed out.

## Important integration boundaries

- This allocator returns connection IP/port through Matchmaker's allocation response; Matchmaker then updates the matched tickets. It does not publish the endpoint through the party-session properties in `RECONMultiplayerServicesBridge`. The client flow must use the assigned Matchmaker result or a separately authenticated server-to-server bridge.
- The current RECON party Cloud Code JS flow creates a party group ticket. Before production, confirm its ticket queue is configured to use this allocator and verify that the Matchmaker results expose the complete party-expanded roster.
- Before calling Edgegap, the module reserves a durable row in `recon_edgegap_allocations` keyed by Matchmaker match ID and a hash of the sorted placement roster.
- A repeated allocation callback reuses the exact stored Edgegap request ID when the row is already `created`; rows in `creating` or `uncertain` block all further create attempts.
- A definitive Edgegap 4xx rejection is recorded as `rejected`. Network exceptions, 5xx responses, or a 202 response without a request ID are treated as `uncertain` and require operator reconciliation. The system never guesses that an ambiguous request failed.
- The coordinator's existing recovery deployment path remains separate and unchanged. Apply `Backend/RECONRecoveryCoordinator/migrations/003_edgegap_allocation_journal.sql` to an existing database and add distinct `RECON_EDGEGAP_JOURNAL_API_TOKEN` and `RECON_EDGEGAP_RECONCILIATION_TOKEN` values to coordinator configuration before deploying this module.
- This source has not yet been exercised against an Edgegap account or deployed Cloud Code module. The journal is a duplicate-prevention fence, not automatic provider-side discovery: operators can list pending records at `/v1/edgegap/allocations/reconciliation/pending` and resolve them at `/v1/edgegap/allocations/reconciliation/resolve` after inspecting Edgegap. Resolutions are append-audited and immutable. `no-deployment-confirmed` marks the old match ID rejected; it does not automatically retry it. The allocator CI build currently passes, but this does not validate a live Edgegap account or deployed Cloud Code module. Deploy and test in a non-production app first.

## References

- Unity Matchmaker ticket allocation flow: https://docs.unity.com/en-us/mps-sdk/matchmaking/mm-ticket-flow
- Unity official Edgegap allocator sample: https://github.com/Unity-Technologies/matchmaker-hosting-providers/tree/main/modules/EdgegapAllocator
- Edgegap deployment API: https://docs.edgegap.com/docs/api/dedicated-servers
