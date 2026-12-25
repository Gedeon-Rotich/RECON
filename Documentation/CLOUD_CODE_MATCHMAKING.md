# RECON Cloud Code Party Matchmaking

Status: Source implementation added; not deployed to a Unity project/environment. The party queue endpoint is a backend foundation, not a live matchmaking service.

## What this endpoint does

Deploy `CloudCode/RECONMatchmaking/RECONPartyMatchmaking.js` as a Unity Cloud Code JavaScript script named `RECONPartyMatchmaking`.

It supports three actions:

- `start`: validates the authenticated caller, party host, current roster, readiness, Battle Royale mode, and squad-size constraints; then creates one Matchmaker ticket containing every authenticated player ID in the party.
- `status`: retrieves the stored ticket status for a party member.
- `cancel`: allows only the current party host who created the ticket to delete it.

The client supplies only `action` and `partySessionId`. It cannot supply an arbitrary player list, host identity, squad identity, or ticket ID. The active ticket record is stored in the authenticated party host's private Cloud Save data, keyed by the host's actual Unity Player ID; the party session ID is a record field, not a Cloud Save player ID. Only the host may poll or cancel the active ticket.

## Service SDKs

The script uses these Cloud Code JavaScript SDKs:

- `@unity-services/lobby-1.2` to read the party session roster and properties.
- `@unity-services/matchmaker-2.0` to create, inspect, and delete tickets.
- `@unity-services/cloud-save-1.4` to store the active ticket record in private custom data.

Cloud Code uses service-token authentication for the cross-player Lobby, Matchmaker, and private Cloud Save operations. The Matchmaker call impersonates the authenticated party leader as the ticket owner, while the ticket's `players` array is built exclusively from the server-read party roster.

## Expected party session properties

The script reads the existing RECON property keys:

| Scope | Key | Expected value |
|---|---|---|
| Player | `recon_ready` | `true` for every member |
| Player | `recon_operator` | selected operator ID/index |
| Session | `recon_game_mode` | `0` for Battle Royale |
| Session | `recon_squad_size` | `1`, `2`, or `4` |

The script fails closed if the caller is not the current session host, any party member is not ready, the party roster is invalid, or the mode/size is unsupported. A party cannot exceed four members or the selected squad size.

## Matchmaker ticket

Queue name is fixed in source as `recon-br-100`. Create this queue in the Unity Dashboard before deploying/testing the endpoint.

The ticket attributes are:

- `gameMode = battle-royale`
- `platform = android`
- `partySize = 1..4`
- `squadSize = 1, 2, or 4`

Each ticket player carries `partySessionId`, `partySlot`, `squadSize`, and `operatorId` custom data. Do not put access tokens, passwords, or private profile information in ticket data.

The queue/pool must be configured for hosting via Cloud Code. Unity's Matchmaker hosting flow calls a separate allocation function and polling function to request and confirm a dedicated server. This script does not yet implement the Edgegap allocator or polling callbacks.

## Deploy and test

1. Link the Unity project to the correct Unity Dashboard project and environment.
2. Enable Cloud Code, Lobby, Matchmaker, and Cloud Save.
3. Ensure the Cloud Code environment has the Lobby 1.2, Matchmaker 2.0, and Cloud Save 1.4 JavaScript SDK integrations available.
4. Create the `recon-br-100` Matchmaker queue and Android pool. Configure a Cloud Code hosting module for the Edgegap allocator when that integration is ready.
5. Upload/deploy `RECONPartyMatchmaking.js` as `RECONPartyMatchmaking`.
6. Configure Cloud Code access control so authenticated players can invoke this endpoint, but cannot invoke privileged allocator functions directly.
7. Test with two to four separate Unity Authentication identities in one `recon-party` session.
8. Verify a non-host cannot start or cancel; a not-ready member blocks start; a ready host creates one ticket; all party IDs appear on that single ticket; cancellation removes it.
9. Test host migration, member departure during search, ticket timeout, duplicate requests, and service failures before enabling public matchmaking.

Example invocation parameters:

```json
{
  "action": "start",
  "partySessionId": "YOUR_PARTY_SESSION_ID"
}
```

Use `status` or `cancel` for the other actions, with the same party session ID.

## Important production gaps

- **Atomic duplicate protection:** the current active-ticket check and Cloud Save write are not a distributed compare-and-swap transaction. Simultaneous start calls can race. Before public release, add an atomic lock/idempotency mechanism (for example, a transactional backend store or a Cloud Save write-lock protocol that reserves the party key before ticket creation). The current check prevents ordinary repeated taps but is not a race-proof lock. The ticket record is scoped to the authenticated host's private Cloud Save item, and status/cancel verify the current host and party session before acting.
- **Party changes during queue:** this first version validates the roster at ticket creation. A production session-event/heartbeat policy must cancel or invalidate a ticket if a member leaves, changes readiness, or changes queue settings while searching.
- **Host migration:** cancellation is intentionally blocked if a new host did not create the ticket. Add a trusted host-transfer operation rather than trusting a client-supplied ticket ID.
- **Queue completion cleanup:** ticket status is returned to the caller, but the active record is not automatically removed on assignment/error/timeout. Add lifecycle cleanup and publish the final assignment to all party members.
- **Edgegap allocation:** no Edgegap API token or allocation secret belongs in this repository. The Cloud Code allocator/poll functions and deployment secret configuration are still outstanding.
- **Match identity:** the match server must consume trusted Matchmaker matchmaking results, correlate authenticated Unity player IDs to Netcode connection IDs, and populate `RECONMatchAdmissionEntry`. Never accept client-provided squad IDs.
- **Identity proof:** the existing admission roster is only a contract. The Unity Authentication identity must be securely bound to each Netcode transport connection before the server inserts an admission entry.
- **Client integration:** RECONMatchmakingClient.cs now calls the Cloud Code script for host-only ticket start/status/cancel, polls every 1.5 seconds, and shares the allocated public endpoint through member-visible party session properties. The client subscribes to RECONLobbyManager's Find Match and Cancel Search events automatically. The UI still needs a queue timer/progress presentation driven by OnStateChanged. Non-host members receive the endpoint through session properties and independently claim their own admission credential.
- **Tests:** this source has not been deployed or executed against a Unity environment. Verify SDK method signatures and actual serialized Lobby session property shapes in the linked project before production use.

## Security rules

- Never trust a client-supplied player list, host ID, ticket ID, squad ID, operator entitlement, or allocation payload.
- Never expose service account credentials, Edgegap tokens, or Cloud Code service tokens in the client or repository.
- Keep the match admission roster enabled on production dedicated servers.
- Use Matchmaker's server-side match result/expected-player roster as the authoritative source for player-to-team assignment.


## Dedicated-server hosting allocation (Edgegap)

The party-ticket script above creates and manages the party's Matchmaker ticket. It is **not** the server allocator. For hosting, use Unity's maintained Edgegap allocator module from:

https://github.com/Unity-Technologies/matchmaker-hosting-providers/tree/main/modules/EdgegapAllocator

Do not reimplement its provider API in the JavaScript party script. The upstream module exposes:

- `Matchmaker_AllocateServer`
- `Matchmaker_PollAllocation`

The allocation function requests an Edgegap deployment and returns an allocation request ID. The polling function checks deployment readiness and returns an IP/port assignment only when the deployment is ready. Unity Matchmaker calls these functions for a pool configured with Cloud Code hosting.

Deployment checklist:

1. Clone the Unity repository containing the official module.
2. Configure the exact Edgegap application name, version name, and named UDP port in `EdgegapAllocator.cs`.
3. Add `EDGEGAP_API_TOKEN` as a Unity Cloud Code secret in the same environment as the module and queue. Never store the token in this repository or in the client.
4. Deploy the upstream Cloud Code C# module using the .NET 8 SDK or newer and the UGS deployment workflow.
5. Confirm both endpoints appear with typed allocation/poll response contracts.
6. Set the `recon-br-100` pool hosting type to Cloud Code and select those two endpoints.
7. Ensure the Edgegap app version exposes the exact named UDP port configured in the allocator. The external port returned by Edgegap is the one the client receives.
8. Test a small private match before increasing queue capacity.

The official allocator adds `MATCH_ID` to the server deployment environment. The dedicated server must use server-side credentials to retrieve authoritative Matchmaker results and build its expected player/team roster. `MATCH_ID` is not an admission token. The server must still authenticate each connecting player and populate `RECONMatchAdmissionEntry` itself.

Edgegap location selection depends on each ticket player's `player_ip` custom data. Add a privacy-reviewed flow to populate that value for each authenticated player before production; do not use a shared party IP, and never treat IP as identity.

The Edgegap allocator has not been deployed in this project. No Edgegap account credentials, app/version values, Cloud Code secret, queue/pool, or server container are configured by these source commits.

## Matchmaker results contract for the dedicated server

Unity's Matchmaker API exposes the stored results endpoint:

`GET /v2/projects/{projectId}/matches/{matchId}/matchmaking-results`

It supports Service Account authorization. The result contains `matchProperties.teams` (including each team's `playerIDs`) and `matchProperties.players` (including each player's `id` and `customData`). The `MATCH_ID` supplied to the Edgegap deployment is used to look up these results; it is not an admission credential.

RECON now has `Assets/RECON/Entities/RECONMatchmakerRosterParser.cs`, which validates this response shape and normalizes it into a maximum-100-player roster with server-local squad IDs. It rejects duplicate/unknown/unassigned player IDs, invalid team sizes, missing party IDs, parties split across multiple teams, duplicate party slots, inconsistent squad-size metadata, and parties larger than their selected squad size.

The parser is deliberately separate from retrieval and authentication. A trusted server-side adapter must obtain the response over authenticated TLS using server-held Service Account credentials or a separately authenticated backend proxy. Do not put Service Account secrets in Android, do not accept results JSON from a client, and do not use a public client-supplied `MATCH_ID`.

After loading the roster, the server still needs a secure identity-to-Netcode-connection binding. The next implementation stage should use Netcode connection approval (`IApprovalRpcCommand` and `ConnectionApproved`) and short-lived match-bound credentials issued to each authenticated player. A raw player ID sent in an RPC is not proof of account ownership.

Official API reference: https://docs.unity.com/en-us/oas-matchmaker/2.0.0 (operation `getMatchmakingResults`).


## Match admission credential issuer

Source: CloudCode/RECONMatchmaking/RECONAdmissionCredentialModule.cs.

Deploy this as a Cloud Code C# module endpoint named ClaimAdmissionCredential. It uses the authenticated caller's IExecutionContext.PlayerId, retrieves the official Matchmaker result with the Cloud Code ServiceToken, and returns a credential only if that exact player ID appears exactly once in the assigned match. The caller cannot nominate a different player ID.

The module retrieves the signing key from Secret Manager using the exact secret name RECON_ADMISSION_HMAC_SECRET. Store a cryptographically random secret of at least 32 bytes there and grant Cloud Code access. Inject the same secret value into the dedicated-server container as RECON_ADMISSION_HMAC_SECRET. Never commit the value, put it in the Android app, or log it.

Credential format:
- HMAC-SHA256 over recon-admission-v1|matchId|playerId|expiresAtUnixSeconds.
- Encoded as v1.<expiry>.<base64url-signature>.
- Expires after 5 minutes.
- Bound to the exact Matchmaker match ID and Unity Authentication player ID.
- Server accepts only a credential whose expiry is in the future and no more than 10 minutes ahead, and consumes that player's roster entry once.

Client flow: after receiving the trusted Matchmaker assignment, call ClaimAdmissionCredential with the assigned matchId. The Netcode client driver must have RequireConnectionApproval enabled before Connect; RECONClientConnectionApprovalSystem sets this as soon as the driver exists, so the eventual connection manager must wait for that system before connecting. On success, pass the returned playerId, credential, and expiresAtUnixSeconds to RECONConnectionCredentials.SetAdmissionCredential(...) before opening the Netcode connection. Do not log or persist the credential. If it expires before connection, call the endpoint again.

The module uses the official Matchmaker getMatchmakingResults endpoint with a Cloud Code service token. Matchmaker supports this authorization method. See https://docs.unity.com/en-us/oas-matchmaker/2.0.0 and https://docs.unity.com/en-us/cloud-code/3.2/modules/how-to-guides/token-support.

## Dedicated-server roster loading before listen

RECONServerAdmissionBootstrapSystem now:
1. Waits for the shared multiplayer SubScene containing RECONMatchAdmissionAuthoring.
2. Requires RequireAdmissionRoster=true.
3. Uses server-only environment secrets to exchange a Unity Service Account key for a scoped stateless token.
4. Retrieves MATCH_ID's official Matchmaker results and validates the complete player/team/party roster with RECONMatchmakerRosterParser.
5. Populates the server-owned RECONMatchAdmissionEntry buffer with authenticated Unity player IDs and server-assigned squad IDs.
6. Opens the allocated UDP port only after roster validation succeeds and connection approval is configured.

Required dedicated-server environment variables:
- MATCH_ID
- UNITY_PROJECT_ID
- UNITY_ENVIRONMENT_ID
- UNITY_SERVICE_ACCOUNT_KEY_ID
- UNITY_SERVICE_ACCOUNT_SECRET
- RECON_ADMISSION_HMAC_SECRET
- RECON_UDP_PORT (or -reconPort)

The service account needs the minimum project/environment permissions to exchange a token and read Matchmaker results. Keep its key ID/secret only in the Edgegap server's protected environment configuration. The HMAC secret must match the Cloud Code Secret Manager value. No secret values belong in GitHub or the Android client.

The dedicated server computes/verifies the HMAC against the trusted Matchmaker roster; it does not need to store per-player credentials in the roster. The client also enables RequireConnectionApproval before calling Connect, as required by Netcode's approval handshake. An invalid roster, missing secret, failed token exchange, or Matchmaker API error leaves the server offline and it never opens the UDP listener.

This source has not been deployed or tested against a real Unity project/environment. The Cloud Code module still needs to be added to a generated Cloud Code C# module project, configured with its NuGet dependencies, deployed, and tested with real Matchmaker results. The Edgegap environment secrets and service-account permissions also remain unconfigured.


## Android Matchmaker client adapter

RECONMatchmakingClient.cs calls the published JavaScript script RECONPartyMatchmaking through CloudCodeService.Instance.CallEndpointAsync. The party host starts one party ticket, polls status every 1.5 seconds, and cancels through the backend. The client does not call Matchmaker REST directly and never supplies the player list or ticket ID.

When Matchmaker reports Found, the host validates the returned match ID, public IPv4 address, and external UDP port, then writes recon_match_id, recon_server_ip, and recon_server_port as member-visible party session properties. Each party member receives the assignment and uses RECONMatchConnectionManager to request their own one-use admission credential. The endpoint is public connection information; no HMAC credential is shared with the party.

The client polls no faster than once per second, uses a configurable search timeout, tolerates a limited number of transient polling errors, and exposes state events for lobby UI. Only the party host can start, poll, or cancel the group ticket. The current script still relies on the party session ID being readable by the Lobby service API; verify this mapping in a linked Unity project before deployment.

The current client implementation has no persistent ticket-resume UI, automatic retry after a terminal allocation failure, or reconnect lease. Cloud Code script deployment, Lobby/Session identity mapping, Cloud Save permissions, live Matchmaker assignment, and Android network tests remain outstanding.
