# Android match connection flow

## What this milestone adds

`RECONMatchConnectionManager` bridges an already-allocated Matchmaker assignment to the existing one-use server admission flow.

1. The caller receives the allocated match ID, public server IPv4 address, and **external/mapped UDP port** from the authenticated Matchmaker ticket result.
2. The manager ensures Unity Services and Authentication are initialized.
3. It calls the deployed Cloud Code module endpoint `ClaimAdmissionCredential`, passing only `matchId`.
4. Cloud Code derives the player ID from the authenticated execution context and verifies the player occurs exactly once in the official Matchmaker results.
5. The manager checks the response player ID against the current authenticated player, then calls `RECONConnectionCredentials.SetAdmissionCredential`.
6. It enables client connection approval and calls Netcode for Entities `NetworkStreamDriver.Connect`.
7. The existing client approval system sends the credential in its `IApprovalRpcCommand`. The server verifies the HMAC and consumes the roster entry once.
8. The manager reports success only after the connection entity receives a `NetworkId`, then continues watching for the connection entity or network ID to disappear. A timeout, server rejection, or later disconnect is reported as a failure.

## Unity setup

- Install/restore `com.unity.services.cloudcode` 2.10.4. This is the stable legacy Cloud Code SDK line compatible with the project's Unity 6000.7 editor and supports calling a deployed C# module with `CallModuleEndpointAsync`.
- Attach `RECONMatchConnectionManager` to a persistent client-side GameObject.
- Set `Cloud Code Module Name` to the deployed module's actual name. The default is a placeholder based on the source class; it must match the deployed module name in the Unity Dashboard.
- Keep the endpoint name as `ClaimAdmissionCredential` unless the deployed endpoint is deliberately renamed.
- Ensure the Cloud Code module is deployed to the same UGS project and environment as the authenticated client and dedicated server.
- Ensure the client has signed in before calling this manager. The manager can initialize services and use anonymous sign-in as a development fallback.

## Assignment contract

Call `ConnectToAssignmentAsync` only after the ticket status is allocated and the hosting provider's public connection details are available:

- `MatchId`: official Matchmaker match ID.
- `ServerIp`: public IPv4 address returned by the allocator.
- `ExternalUdpPort`: public/mapped UDP port returned to Matchmaker, **not** the container's internal port unless they are explicitly identical.

The address is an input from the trusted Matchmaker assignment flow, not a user-entered address. This manager currently accepts IPv4 literals; it does not resolve DNS names.

## Security and retry rules

- Never pass a client-supplied player ID, squad ID, HMAC secret, Edgegap API token, or service-account secret.
- The client never chooses its squad. The server uses the roster it loaded from official Matchmaker results.
- The HMAC credential is short-lived and one-use. Do not retry a failed transport connection with the same credential. Request a new credential from Cloud Code for each fresh connection attempt.
- Do not expose the signing secret in Android or client builds.
- The existing server admission roster currently denies a second use of a consumed entry. A production reconnect lease and credential-rotation policy still need a separate server-side design.

## Current integration boundary

This manager deliberately does not create a Matchmaker ticket or poll ticket status. The current party matchmaking code is a Cloud Code backend prototype, and the project does not yet contain a validated client-side Matchmaker ticket/assignment adapter. That adapter must call this manager only after it receives the authoritative allocated assignment. The party session join code is not a gameplay server endpoint.

## Validation status

Source integration only. Package restore, Unity compilation, Android IL2CPP build, Cloud Code deployment, actual Matchmaker assignment, Edgegap public-port mapping, and live connection approval have not yet been tested.


## Party Matchmaker client

RECONMatchmakingClient calls the published JavaScript Cloud Code script RECONPartyMatchmaking to start, poll, and cancel the party's single Matchmaker ticket. The party host performs those operations. Ticket status is polled every 1.5 seconds (Unity's Matchmaker API advises not polling faster than once per second).

When the status is Found, the host publishes the match ID, public server IPv4 address, and external UDP port as member-visible Multiplayer Services session properties. Every party member receives the same assignment and independently requests their own Cloud Code admission credential through RECONMatchConnectionManager. Admission credentials are never stored in session properties.

Attach RECONMatchmakingClient to a persistent lobby GameObject and assign the party bridge and match connection manager. Wire the lobby Find Match and Cancel Search controls to StartSearchAsync and CancelSearchAsync. Subscribe to OnStateChanged for queue status UI. The party host must start search; non-host members wait for the host's session-property assignment event.

The Cloud Code ticket record is stored under the host's authenticated private Cloud Save player ID, not the party session ID. Only the current host can poll or cancel it. Verify that the MPS ISession.Id is accepted by the configured Lobby API integration before deploying; this repository's current Cloud Code backend still needs that integration test.


## Squad assignment coordination and retry behavior

- The party host publishes one authoritative match ID, public IPv4 address, and external UDP port to the party session. Each member receives that same tuple; the client builds an assignment key from all three values and ignores duplicate notifications for the same assignment.
- The host and non-host members both transition their local lobby state through MatchFound and Connecting. Non-host members may accept an assignment while already in InParty; they do not need to have initiated the matchmaking search themselves.
- Each member connects independently and requests an individual admission credential. A failed attempt may retry with a newly issued credential and an increasing backoff. The old one-use credential is never reused.
- A successful Netcode connection advances the local lobby to LoadingMatch. The actual scene-loading workflow must call SetInMatch only after the match scene and player presentation are ready; a transport connection alone is not treated as gameplay readiness.
- Duplicate notifications while connecting or after connection are ignored. The same assignment is not automatically replayed after all configured retries fail; a fresh search or explicit future retry flow is required.

The server still controls the authoritative player roster and squad IDs from Matchmaker results. A client cannot choose its squad by changing the assignment or local lobby state. Full party-wide loading barriers, per-member ready acknowledgements at the dedicated server, disconnect/rejoin leases, and live server validation remain future work.


## Reconnect lease (server-enforced)

After a previously spawned player's Netcode connection disappears, the dedicated server opens a 60-second lease for that Matchmaker roster identity. The player must sign in again and request a fresh `ClaimAdmissionCredential` credential for the same match. The server accepts at most two reconnect attempts, preserves the original server-assigned SquadId, and rejects expired leases or replayed credentials. A reconnect uses the normal connection manager path; never cache or resend the old HMAC token.

The current recovery is admission-only. It does not restore prior location, health, inventory, or statistics; the new Ghost starts from prefab defaults. A complete recovery snapshot is a separate server-side milestone.
