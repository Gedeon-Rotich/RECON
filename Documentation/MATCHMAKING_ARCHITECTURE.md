# RECON Matchmaking Architecture

Status: Provider decision made for the first integration: Edgegap is the primary dedicated-server hosting candidate; AWS GameLift Servers is the fallback. No matchmaking ticket or server deployment is live yet. The host choice remains conditional on Netcode for Entities integration tests, East African latency measurements, and a 100-player capacity benchmark.

## Why the party session is not the matchmaker ticket

RECON currently uses a Unity Multiplayer Services `recon-party` session for membership, invites, readiness, operator selection, and queue settings. Keep that session alive while the party searches.

The MPS Sessions convenience method `MatchmakeSessionAsync` is designed around a single caller/session flow. Unity's current documentation does not provide group-ticket submission through that Sessions method. Unity's own guidance confirms that Sessions does not currently expose group matchmaking as a single-party operation; the underlying Matchmaker ticket API can accept multiple player IDs on one ticket, but that requires separate coordination and match-connection handling.

Therefore, do not let every party member call `MatchmakeSessionAsync` independently: that could split friends into separate tickets and matches.

## RECON target

- Platform: Android first.
- Match mode: Battle Royale.
- Match capacity: 100 players.
- Party sizes: Solo (1), Duo (2), Squad (4).
- Maximum party size per matchmaking ticket: 4.
- Match teams: up to 25 squads, with 1–4 players per squad.
- Party leader: starts and cancels the party's queue request.
- Readiness: every member must be ready before the backend accepts the request.
- Authority: dedicated server validates the match and owns gameplay; the party host is not the gameplay host.

## Hosting decision

### Primary candidate: Edgegap

Use Edgegap first because its on-demand Edge Cloud model bills for active server runtime rather than requiring RECON to keep a fleet running between matches. Edgegap advertises 615+ deployment locations and supports deployment through its allocator. Its published standard Edge Cloud deployment limit is 4 vCPU; larger or sustained workloads may require Private Fleets or a negotiated arrangement. Published pricing is $0.00115 per vCPU-minute plus egress, while Private Fleets have separate reserved-capacity pricing. Treat these as current list prices, not a forecast of RECON's actual bill.

Important constraints:
- Do not assume a deployment location in Kenya or East Africa until we run Edgegap placement/latency probes from the actual player networks.
- Do not assume 4 vCPU can run 100 RECON players. Benchmark server tick time, CPU, memory, bandwidth, and packet loss with realistic gameplay before accepting that limit.
- Edgegap's Unity guide is generic across netcode, but its listed dedicated netcode-specific integrations do not include Netcode for Entities. RECON must implement and test its own server lifecycle, UDP port handling, allocation metadata parsing, and Netcode for Entities connection flow.
- Keep the Edgegap API token only in a trusted backend secret (Cloud Code secret or equivalent). Never place it in the Android client, Unity project assets, or a public repository.
- Edgegap's documented Unity Matchmaker integration uses a Cloud Code allocator. The allocator is a hosting adapter, not a replacement for RECON's party-ticket validation or gameplay server authority.

### Fallback: Amazon GameLift Servers

Keep GameLift as the fallback if Edgegap's 4-vCPU limit, placement coverage, integration effort, or measured performance is unsuitable. AWS documents Cape Town and Lagos as remote locations for multi-location managed fleets. These are game-server hosting locations; the current location table does not list them as GameLift FlexMatch matchmaker locations. The matchmaking/control-plane design therefore needs to account for that distinction. Benchmark actual player-to-server latency before choosing a fleet home and remote locations.

### Provider-independent boundary

The backend should expose a small provider-neutral allocation contract. Matchmaker/Cloud Code requests an allocation for a validated match; the adapter returns:
- allocation ID and provider name
- server address and UDP port
- region/location identifier
- server build/version identifier
- expiry/heartbeat metadata where supported

The game client must never call a provider's privileged allocation API. The server must validate the signed/secret allocation payload and expected player roster before admitting players. Keep provider-specific credentials and APIs behind Cloud Code or a trusted allocation service so Edgegap can be replaced without rewriting lobby or gameplay code.

## Required flow

1. All party members join the same `recon-party` session.
2. Each member sets their own member-visible `recon_ready=true` property.
3. The party leader presses **FIND MATCH**. The client sends the party session ID and requested mode to a trusted Cloud Code endpoint.
4. The Cloud Code endpoint authenticates the caller, verifies that they are the current party-session host, reads the authoritative session roster, checks that every member is ready, checks the queue size, and rejects duplicate or already-searching requests.
5. The backend creates **one Matchmaker ticket containing every party member's authenticated player ID**. The party is one indivisible ticket, so its members are assigned together.
6. Matchmaker groups compatible party tickets into a 100-player Battle Royale match and invokes the configured hosting allocation function.
7. The Edgegap allocator deploys a dedicated server and returns the match allocation/connection information. Keep the allocator replaceable so GameLift can be integrated later.
8. The party host may publish the Matchmaker endpoint into member-visible party properties as a notification only. Those properties are not trusted as proof of allocation.
9. Every client calls the authenticated Cloud Code `verifyAssignment` action. Cloud Code verifies the caller is still a party member, resolves the host-owned group ticket through the durable reservation, and reads the authoritative Matchmaker ticket status while impersonating the authenticated party host. It returns the endpoint only when the ticket is `Found` and its match ID and public IPv4/UDP port are valid.
10. The client connects using only that verified endpoint and claims its own short-lived admission credential. The dedicated server validates the signed credential and the expected Matchmaker roster before spawning anyone.
10. On cancel, the backend verifies the party leader and deletes the active ticket. If allocation has already completed, cancellation becomes a controlled leave/abort flow rather than pretending the ticket was still queued.

## Matchmaker queue proposal

Create a queue named `recon-br-100` in the Unity Dashboard. Set the maximum players per ticket to 4. Attach an Android pool and configure the hosting type to use a Cloud Code allocation module for Edgegap.

Proposed match definition (initial balancing baseline):

```json
{
  "Name": "RECON Battle Royale 100",
  "MatchDefinition": {
    "Teams": [
      {
        "Name": "Squads",
        "TeamCount": {
          "Min": 10,
          "Max": 25
        },
        "PlayerCount": {
          "Min": 1,
          "Max": 4
        }
      }
    ],
    "MatchRules": []
  },
  "BackfillEnabled": false
}
```

This is a starting configuration, not a deployed queue. It permits 10–25 squads and 1–4 players per squad, up to 100 players. Validate the Matchmaker team's ticket-to-team placement behavior with solo, duo, and four-player tickets before public testing. Tune minimum teams and timeout/relaxation rules based on real queue population; do not allocate one server per player by setting the minimum match size to one.

## Ticket data contract

The backend should build the ticket from authenticated session members, not from a client-supplied arbitrary player list.

Suggested ticket attributes:
- `gameMode`: `battle-royale`
- `platform`: `android`
- `buildVersion`: exact server/client compatible build identifier
- `partySize`: current party member count
- `squadSize`: 1, 2, or 4
- `partySessionId`: authenticated party session ID

Suggested per-player custom data:
- stable operator ID (not array index)
- party slot
- optional server-authoritative skill/rank value, fetched by backend rather than trusted from client

Do not put access tokens, private account data, or secrets into ticket attributes or player custom data.

## Cancellation, disconnects, and failure handling

- Only the authenticated party host may create/cancel the party ticket.
- Keep the ticket ID server-side or in host-private session data; do not trust a client-provided ticket ID.
- Make ticket creation idempotent so double taps cannot create multiple tickets.
- If a member leaves or changes ready/operator state while searching, cancel the ticket or reject the mutation and return the party to a consistent state.
- Poll ticket status no faster than the service rate limit; use the recommended SDK flow or backend-managed polling.
- Handle timeout, allocation failure, server-full responses, and client disconnects explicitly.
- The dedicated server validates player IDs and party composition against the allocation payload before allowing entry.

## Dedicated-server and Netcode for Entities boundary

Matchmaker allocates a server; it does not implement RECON's gameplay replication. The allocated server must run a headless/server build, create or join the `recon-match` session, initialize the Netcode for Entities server world, load the match scene, and enforce authoritative movement, damage, loot, safe-zone, elimination, and results state.

The party session and match session are separate session types. A player can remain a member of both while transitioning from the lobby to the match. The match session must not use a player-hosted Relay as the production authority for a 100-player Battle Royale.

## Implementation order

1. Add a provider-neutral allocation contract and Edgegap adapter boundary.
2. Build and run a local Linux Dedicated Server with Netcode for Entities; verify that the server starts headlessly and accepts client connections.
3. Implement the Edgegap lifecycle/allocator integration and deploy a small private test.
4. Measure East African placement and latency from real mobile networks; benchmark increasing player loads before attempting 100 players.
5. Deploy the `recon-br-100` Matchmaker queue and Android pool.
6. Implement Cloud Code party validation, multi-player ticket creation, status, and cancellation.
7. Add client calls and a visible queue timer/status to the lobby.
8. Add verified assignment retrieval for every party member, then reconnect handling.
9. Test with 2–4 party clients, then load-test 100 players on dedicated infrastructure.
10. If Edgegap cannot meet capacity, latency, or cost targets, implement the same allocation contract using GameLift.

## Official references

- Edgegap Unity dedicated server integration: https://edgegap.com/integration/unity-engine
- Edgegap current pricing and deployment limits: https://edgegap.com/resources/pricing
- Edgegap allocator with Unity Gaming Services Matchmaker: https://edgegap.com/integration/unity-gaming-services-matchmaking-ugs
- Amazon GameLift Servers locations: https://docs.aws.amazon.com/gameliftservers/latest/developerguide/gamelift-regions.html
- Amazon GameLift Servers pricing: https://aws.amazon.com/gamelift/servers/pricing/
- Unity Dedicated Server build target: https://docs.unity.com/en-us/engine/6000.7/manual/platform-specific/dedicated-server/introduction
- Matchmaker setup and queue/pool configuration: https://docs.unity.com/en-us/mps-sdk/matchmaking/get-started-mm
- Matchmaker ticket lifecycle and hosting allocation: https://docs.unity.com/en-us/mps-sdk/matchmaking/mm-ticket-flow
- Matchmaker queues and pools: https://docs.unity.com/en-us/mps-sdk/matchmaking/queues-pools
- Matchmaker ticket limits and rate limits: https://docs.unity.com/en-us/mps-sdk/matchmaking/mm-rate-limits
- Matchmaker party ticket support (multiple players per ticket): https://docs.unity.org.cn/ugs/en-us/manual/matchmaker/manual/advanced-topics-parties
- Sessions and separate session types: https://docs.unity.com/en-us/mps-sdk/sessions-overview
- Multiplayer Services 2.x change notes: https://docs.unity.cn/Packages/com.unity.services.multiplayer%402.2/changelog/CHANGELOG.html


## Implemented server admission gate and squad mapping

The ECS player-spawn path now supports a trusted, server-owned match admission roster.

### Data contract

`RECONMatchAdmissionAuthoring` bakes a singleton containing:

- `RECONMatchAdmissionConfig.RequireAdmissionRoster`
- A dynamic `RECONMatchAdmissionEntry` buffer (capacity 100)

Each entry contains the Netcode connection `NetworkId`, validated positive `SquadId`, and `IsAdmitted` flag. The dedicated-server allocation/identity adapter must populate this buffer after the transport connection has been correlated with an authenticated Unity player ID from the signed allocation roster.

The client GoInGame RPC contains no squad ID, party ID, player ID, or admission claim. The server resolves the connection's NetworkId and checks its own roster. If roster enforcement is enabled, missing, denied, or invalid entries do not spawn a player Ghost. When roster enforcement is disabled, the existing solo fallback uses each connection's NetworkId as its unique squad ID; this mode is for local development only.

### Production wiring sequence

1. Add `RECONMatchAdmissionAuthoring` to the shared server Entities SubScene.
2. Keep **Require Admission Roster** enabled in production.
3. The trusted allocator adapter verifies the allocation signature/secret and extracts the expected authenticated Unity player IDs and party/squad membership.
4. When each client connects, the server-side identity adapter validates its authenticated identity against the expected roster; it must not trust a display name or a client-supplied squad ID.
5. The adapter maps that authenticated identity to the Netcode `NetworkId`, then adds exactly one `RECONMatchAdmissionEntry` with the server-assigned squad ID and `IsAdmitted=true`.
6. Only then may the client send the GoInGame request and receive a player Ghost.
7. Reject and disconnect any connection not present in the allocation roster; also reject duplicate identities, duplicate roster claims, a squad larger than the selected mode permits, and total players above the match capacity.
8. Clear the roster on match teardown. Never carry squad IDs or player mappings between match allocations.

### Current boundary

This commit adds the ECS admission gate and its server-owned roster contract. It does **not** yet implement the Cloud Code ticket endpoint, Edgegap allocation callback, signed allocation token verification, Unity Authentication-to-Netcode connection identity proof, or party-session-to-match roster transfer. Until that adapter exists, production admission must remain enabled and no client should be admitted without a populated trusted entry. Do not disable the gate on a public dedicated server.

### Validation checklist

- [ ] The authoring object is baked into the server world.
- [ ] An admitted connection with a valid roster entry spawns with the assigned squad ID.
- [ ] An unlisted connection does not spawn.
- [ ] A denied or zero-squad entry does not spawn.
- [ ] A client cannot change the roster through the GoInGame RPC.
- [ ] Four authenticated party members map to one shared squad ID.
- [ ] Separate parties map to distinct squad IDs.
- [ ] Solo and Duo queue settings reject invalid party compositions.
- [ ] The adapter rejects duplicate player identities and oversized rosters.
- [ ] Disconnect cleanup and match teardown clear the server roster.
- [ ] Dedicated-server integration tests verify the identity-to-NetworkId binding.


## Edgegap allocator integration (official Unity module)

Use Unity's maintained Edgegap allocator rather than writing a second implementation of the provider API. Unity and Edgegap document this as the supported UGS Matchmaker hosting path. The upstream module exposes exactly two Cloud Code functions:

- `Matchmaker_AllocateServer`: reads the `EDGEGAP_API_TOKEN` Cloud Code secret, requests one Edgegap deployment for the formed match, and returns its request ID as allocation data.
- `Matchmaker_PollAllocation`: polls the Edgegap deployment status and returns `pending`, `allocated`, or `error`. On readiness it returns the public IP and the external port mapped for the configured port name.

Upstream source: https://github.com/Unity-Technologies/matchmaker-hosting-providers/tree/main/modules/EdgegapAllocator

### RECON deployment configuration

1. Clone the upstream repository next to the Unity project:
   `git clone https://github.com/Unity-Technologies/matchmaker-hosting-providers.git`
2. Open `modules/EdgegapAllocator/Project/EdgegapAllocator.cs`.
3. Set `ApplicationName` and `VersionName` to the exact Edgegap dashboard values for the RECON dedicated-server build.
4. Set `PortName` to the exact named port exposed by the Edgegap application version. The upstream default is `gameport`; it is only correct if the Edgegap app version uses that name.
5. In the same Unity Cloud environment as the module and queue, create the Cloud Code secret `EDGEGAP_API_TOKEN`. Paste the Edgegap API token into the secret value only. Never commit it, put it in a Unity asset, or ship it to Android.
6. Use the .NET 8 SDK or newer, create a Cloud Code C# Module Reference to the upstream Edgegap allocator solution, and deploy the module with the UGS CLI/Unity Services Deployment workflow.
7. Confirm the deployed module reports both `Matchmaker_AllocateServer` and `Matchmaker_PollAllocation` with the allocator response types. A generic string endpoint usually means the wrong module/solution was referenced.
8. In the `recon-br-100` Matchmaker pool, select Cloud Code hosting and set the module name plus those exact allocate and poll function names.
9. Keep the queue, module, and `EDGEGAP_API_TOKEN` secret in the same Unity Cloud project and environment.

### Server port contract

- The Edgegap application version must expose a UDP port for the Netcode for Entities transport.
- The name configured as `PortName` must match the app version's named port exactly.
- The container's server process must bind the internal UDP port on all interfaces, not only localhost.
- Edgegap returns the external mapped port to Matchmaker. The client connects to the returned public IP/external port; it must not assume the internal port is externally reachable.
- RECON has not yet completed a verified Linux Dedicated Server build or a transport port-binding test. Do not guess the final port or mark the Edgegap app version ready until that test passes.

### Match metadata and admission

The official allocator adds `MATCH_ID` to the deployment environment. RECON's future dedicated-server bootstrap must read this value, retrieve the authoritative Matchmaker matchmaking results for that match using server-side credentials, and derive the expected player/team roster from those results. It must then correlate each authenticated Unity player identity with a Netcode connection and populate the server-owned `RECONMatchAdmissionEntry` buffer.

Do not put the Edgegap API token or Unity service access token into the deployment environment. Do not treat `MATCH_ID` alone as proof that a connecting client is admitted. A match ID is a lookup key, not a player credential.

### Placement data

Edgegap's allocator uses player public IPs from the Matchmaker result's per-player custom data key `player_ip` to choose a deployment location. If valid IPs are absent, the upstream allocator falls back to a placeholder geographic location. That fallback is unsuitable for production RECON matchmaking. Add a privacy-reviewed client-to-backend flow that associates each authenticated player with their own public IP, and include it as `player_ip` in that player's Matchmaker custom data. Do not accept one party member's IP as the location for every party member, and do not use IP as identity or admission proof.

### Current status

This repository documents and links the official allocator; it does not vendor or modify Unity's upstream C# module. No Edgegap account, app, version, API token, Cloud Code module, queue/pool, Linux server container, or deployment has been configured from this chat. The allocator cannot work until those dashboard and build prerequisites are completed.

### Verification checklist

- [ ] Linux Dedicated Server build starts and listens on its configured UDP port.
- [ ] Edgegap app version exposes the same UDP port under the exact configured port name.
- [ ] Cloud Code module deploys with the two expected typed endpoints.
- [ ] Secret exists in the same environment and is not present in source control.
- [ ] Matchmaker pool references the correct module and function names.
- [ ] One two-player test match creates exactly one Edgegap deployment.
- [ ] Polling returns pending while deploying and allocated only after the named port and public IP are available.
- [ ] Both clients receive the same assignment and connect to the same dedicated server.
- [ ] The server retrieves the match roster and rejects unlisted or unauthenticated connections.
- [ ] Server shutdown stops the Edgegap deployment after match completion.

## Matchmaker results to validated server roster

`Assets/RECON/Entities/RECONMatchmakerRosterParser.cs` adds a strict parser for Unity's stored Matchmaker results response. It consumes the documented `matchProperties.teams[].playerIDs` and `matchProperties.players[].id/customData` fields and produces a normalized roster with one server-local integer squad ID per Matchmaker team.

The parser rejects:
- missing match ID, teams, or player arrays
- empty or duplicate player identities
- rosters above 100 players
- teams with no players or more than four players
- unknown or multiply assigned player IDs
- players omitted from team assignment
- invalid party slot or squad-size metadata

**Security boundary:** parsing is not authentication. The JSON must be retrieved by a trusted server-side adapter over authenticated TLS using server-held credentials or a separately authenticated backend proxy. Never accept the payload from a game client, and never treat `MATCH_ID` by itself as proof of identity or authorization.

### Required remaining identity binding

The parser returns stable Unity Authentication player IDs and normalized squad IDs. The dedicated server must still securely prove which Unity player ID belongs to each incoming Netcode connection before inserting a `RECONMatchAdmissionEntry`. The recommended next networking step is Netcode connection approval (`IApprovalRpcCommand` / `ConnectionApproved`), with short-lived match-bound credentials issued only to the authenticated player and verified against this server-loaded roster. Do not assign `NetworkId` to an expected player before the connection has passed approval.

The parser validates Matchmaker result structure. RECONServerAdmissionBootstrapSystem now retrieves those results server-side, and ClaimAdmissionCredential signs short-lived player-bound credentials. Deployment, authenticated client invocation, protected secrets, and end-to-end transport tests remain outstanding.

## Netcode approval credential contract

The dedicated server now requires Netcode connection approval before listening. RECONServerAdmissionBootstrapSystem retrieves the official Matchmaker results with a server-only Service Account, validates the complete roster, populates the admission buffer, and only then opens the UDP socket. Clients obtain a 5-minute HMAC credential from ClaimAdmissionCredential and send it with their authenticated Unity player ID in RECONConnectionApprovalRequest. The server verifies the signature, expiry, match ID, and player ID against the trusted roster, consumes the roster entry once, and stores the associated player ID and squad on the connection. Only then does Netcode assign a NetworkId and permit the normal Go-In-Game RPC.

The credential is a one-time match admission proof, not a Unity Authentication access token. It is HMAC-SHA256 signed using a shared secret held only by Cloud Code Secret Manager and the dedicated-server secret environment. The payload binds the credential to match ID, Unity player ID, and a 5-minute expiry. The server loads the official Matchmaker roster over authenticated TLS before opening its listen socket and independently verifies the HMAC.

Implemented source:
- RECONConnectionApprovalSystems.cs: client enables approval before Connect, sends the approval request, and server performs HMAC/expiry verification.
- RECONServerAdmissionBootstrapSystem.cs: service-account Matchmaker retrieval, roster validation, and delayed UDP listen.
- CloudCode/RECONMatchmaking/RECONAdmissionCredentialModule.cs: authenticated player credential issuer.
- RECONDedicatedServerBootstrap.cs: enables server connection approval before Listen.
- RECONMatchAdmissionAuthoring.cs: server-owned roster entries include player ID, squad ID, one-time-use state, and runtime NetworkId; signing credentials are not stored in the buffer.
- RECONPlayerSpawnSystems.cs: player Ghost spawning requires the server-created approved identity; NetworkId alone no longer authorizes a spawn.

Still missing: deployment of the Cloud Code C# module, authenticated client invocation after Matchmaker assignment, protected Edgegap environment secrets, a connection manager that waits for client approval setup before Connect, reconnect/credential rotation policy, and end-to-end integration tests. The source path is implemented but not production-ready until these pieces are configured and tested.
