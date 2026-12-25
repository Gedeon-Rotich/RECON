# RECON Dedicated Server Build and Validation

Status: Dedicated-server startup, pre-ID Netcode connection approval, and approved-identity player spawning source foundations are committed. Unity import, compilation, world bootstrap, Linux build, UDP bind, and multiplayer runtime tests are still pending.

## Target build
- Unity Editor baseline: 6000.7.0f1.
- Build target: Linux Dedicated Server; headless.
- Network: Netcode for Entities 7.1.0 over UDP.
- Internal container listen port is supplied at runtime; client receives the external mapped endpoint from trusted matchmaking.
- Android is the client target.

## Unity Editor setup
1. Install Linux Dedicated Server Build Support for the pinned Editor.
2. Resolve packages in Unity 6000.7.0f1.
3. Create a Build Profile: File → Build Profiles → Add Build Profile → Linux Dedicated Server.
4. Add the eventual ECS gameplay scenes. The MonoBehaviour bootstrap scene is not a finished multiplayer scene.
5. Enable Run In Background and keep server/client presentation separated by world filters.
6. Build a Development Server first for startup diagnostics.

## Dedicated-server startup code
Assets/RECON/Entities/RECONDedicatedServerBootstrap.cs extends Netcode's ClientServerBootstrap. Before default worlds are created, it enables Application.runInBackground, reads the internal UDP port from RECON_UDP_PORT or -reconPort <port> (argument takes precedence), and disables automatic listening. RECONServerAdmissionBootstrapSystem opens the socket only after the trusted Matchmaker roster is loaded and validated.

A UNITY_SERVER build fails startup if no port is supplied or if the port is invalid (1–65535). Editor/server-play-mode uses 7979 only as a local development fallback.

**Hosting contract:** configure the Edgegap named UDP port to match the server's internal listen port and inject that internal port as RECON_UDP_PORT (or -reconPort). Do not blindly use the externally mapped port returned to clients; the provider may map it to a different internal container port. The bootstrap disables automatic listen; RECONServerAdmissionBootstrapSystem authenticates the Matchmaker result, populates the server-owned roster, and opens the socket only after successful validation.

## Connection admission and spawn

Netcode connection approval is mandatory on the dedicated server. RECONDedicatedServerBootstrap disables automatic listening. RECONServerAdmissionBootstrapSystem retrieves and validates the Matchmaker results, populates the trusted roster, sets NetworkStreamDriver.RequireConnectionApproval=true, and only then opens the UDP socket. The client enables NetworkStreamDriver.RequireConnectionApproval before calling Connect, then sends RECONConnectionApprovalRequest (IApprovalRpcCommand) before it receives a NetworkId.

The server checks the request's Unity player ID against its trusted RECONMatchAdmissionEntry buffer, verifies the 5-minute HMAC credential using RECON_ADMISSION_HMAC_SECRET and MATCH_ID, and requires a matching record marked admitted and unused with a positive squad ID. It consumes the roster entry and attaches RECONApprovedConnection to the transport connection. Invalid, expired, wrong-match, unknown, or replayed credentials are disconnected. Netcode assigns NetworkId only after ConnectionApproved.

Required server environment: MATCH_ID, UNITY_PROJECT_ID, UNITY_ENVIRONMENT_ID, UNITY_SERVICE_ACCOUNT_KEY_ID, UNITY_SERVICE_ACCOUNT_SECRET, RECON_ADMISSION_HMAC_SECRET, and RECON_UDP_PORT (or -reconPort). Keep all secrets in protected hosting configuration, never in Git or the Android build.

The later RECONGoInGameRequest is accepted only when the server-created RECONApprovedConnection exists. The server spawns the player Ghost and assigns the verified squad. There is no NetworkId-based admission fallback.

The client obtains its credential from the ClaimAdmissionCredential Cloud Code C# module and calls RECONConnectionCredentials.SetAdmissionCredential(playerId, credential, expiresAtUnixSeconds) before connecting. The module verifies the authenticated caller against Matchmaker results and signs a 5-minute credential. The server independently retrieves Matchmaker results, validates the roster, and derives the expected HMAC during connection approval.

The client-side approval system sets NetworkStreamDriver.RequireConnectionApproval as soon as the client driver exists. The eventual connection manager must not call Connect until that setting has been applied.

A Netcode NetworkId, MATCH_ID, public client payload, or player-supplied squad ID is not proof of account identity. The opaque credential must be high entropy, short-lived, match-bound, and single-use; it must not be a long-lived Unity Authentication token.

## Command-line build reference
Unity's Linux Dedicated Server build uses the Linux target and Server subtarget. Example command shape:

~~~sh
Unity -batchmode -quit -projectPath . \
  -buildTarget Linux64 \
  -standaloneBuildSubtarget Server \
  -executeMethod RECONBuild.BuildLinuxServer
~~~

RECONBuild.BuildLinuxServer is a future Editor build entry point; it does not exist yet. Until implemented and validated, use the Build Profiles window. Unity's Dedicated Server target defines UNITY_SERVER and strips client-oriented assets/code.

## Remaining network requirements
- Compile and verify the custom bootstrap against the exact resolved Netcode for Entities 7.1.0 package.
- Deploy ClaimAdmissionCredential as a Cloud Code C# module and connect the authenticated client assignment flow.
- Configure the dedicated server's Service Account and HMAC environment secrets, then test roster retrieval and credential verification.
- MATCH_ID is a lookup key only, not an admission credential. Never accept roster/team assignments from public clients.
- Client must connect to the trusted matchmaking endpoint; it must not call Edgegap's privileged deployment API.
- Provider-compatible readiness/health reporting and graceful shutdown are not implemented.
- No Edgegap app/version, API token, allocator, Cloud Code module, or container has been configured.

## Required implementation gates
- [ ] Unity resolves Netcode for Entities 7.1.0 without package errors.
- [ ] All scripts compile in the pinned Editor.
- [ ] Dedicated-server bootstrap compiles and reads expected port sources.
- [ ] Linux Dedicated Server build completes.
- [ ] Server starts headlessly and binds configured UDP port on all interfaces.
- [ ] Client sets RequireConnectionApproval before Connect.
- [ ] One client connects with a valid one-time credential; missing, invalid, expired, wrong-match, and replayed credentials are disconnected before NetworkId assignment.
- [ ] Only an authorized connection receives a server-owned player Ghost.
- [ ] Two clients see replicated player state.
- [ ] Server exits cleanly and reports non-zero failure on startup errors.
- [ ] No client-only UI, camera, or local-input code runs in the server world.

## Capacity and latency test plan
Test 2, 4, 8, 16, 32, 64, and 100 simulated clients. Record server tick time, missed ticks, CPU, peak memory, bandwidth, packets per second, connection success/disconnect rate, snapshot size/update frequency, average/p95/p99 RTT, packet loss, jitter, and spawn/despawn/reconnect behavior. Use realistic movement, firing, loot, safe-zone, and combat traffic. Repeat placement tests from Kenyan mobile networks and other expected regions before selecting Edgegap Edge Cloud, Private Fleet, or AWS.

## References
- Unity 6.7 Dedicated Server overview: https://docs.unity.com/en-us/engine/6000.7/manual/platform-specific/dedicated-server/introduction
- Unity Dedicated Server build: https://docs.unity.com/en-us/engine/6000.5/manual/platform-specific/dedicated-server/build
- Netcode for Entities client/server worlds: https://docs.unity.cn/Packages/com.unity.netcode%401.9/manual/client-server-worlds.html
- Netcode for Entities network connection/disconnect: https://docs.unity.cn/Packages/com.unity.netcode%401.6/manual/network-connection.html
- Unity Multiplayer Services with Netcode for Entities: https://docs.unity.com/en-us/mps-sdk/build-with-netcode-for-entities
- Edgegap Unity server integration: https://edgegap.com/integration/unity-engine

## Netcode connection approval (credential gate)

Assets/RECON/Entities/RECONDedicatedServerBootstrap.cs creates the server world with automatic listening disabled. RECONServerAdmissionBootstrapSystem waits for the trusted Matchmaker roster, validates it, enables NetworkStreamDriver.RequireConnectionApproval, and then calls Listen on the allocated AnyIpv4 UDP endpoint.

Assets/RECON/Entities/RECONConnectionApprovalSystems.cs implements the Netcode approval RPC flow:
1. The authenticated client calls the ClaimAdmissionCredential Cloud Code module after assignment and passes the returned player ID, credential, and expiry to RECONConnectionCredentials.SetAdmissionCredential(...).
2. The client sends RECONConnectionApprovalRequest : IApprovalRpcCommand during Netcode's approval phase. It does not send a normal gameplay RPC before approval.
3. The server validates the HMAC signature, expiry, match ID, and player ID against its trusted Matchmaker-derived roster. A matching, admitted, unused entry is consumed once.
4. The server adds ConnectionApproved and a server-only RECONApprovedConnection identity component. Invalid, missing, reused, or unknown credentials cause NetworkStreamRequestDisconnect.
5. Netcode assigns NetworkId only after approval. The subsequent Go-In-Game request requires the server-created identity component before creating a player Ghost.

The admission buffer stores Unity player ID, squad ID, one-time-use state, and the runtime NetworkId mapping; it does not store credentials. Its internal buffer capacity is zero to avoid reserving 100 oversized entries inside every chunk.

**Cloud Code and server integration remain deployment blockers.** The issuer source and server-side Matchmaker roster loader are committed, but neither is deployed/configured. The server requires Service Account environment secrets and a shared HMAC secret; the client must call the Cloud Code module before connecting. No long-lived Unity Authentication token is used as the admission credential.

For local testing, provide a private Matchmaker environment, Service Account permissions, Cloud Code Secret Manager value, and Edgegap-equivalent environment secrets. Do not disable approval to make tests pass.


## Bounded reconnect lease

`RECONServerReconnectLeaseSystem` watches the server-owned admission roster against live Netcode connection IDs. When a previously spawned connection disappears, the server clears its NetworkId mapping and opens a 60-second reconnect lease. The player must authenticate again and obtain a fresh `ClaimAdmissionCredential` HMAC credential; the previous credential is never reused.

A roster entry permits at most two reconnect attempts after its initial admission. The approval system accepts a reconnect only while the lease is active, the roster entry is admitted, its NetworkId is clear, and its previous credential has not been consumed. Expired leases and entries exceeding the retry limit are revoked. The roster retains the original SquadId, so a successful reconnect returns to the same squad.

This first reconnect milestone restores **admission and squad membership only**. It does not yet restore the player's previous position, health, armor, weapons, attachments, consumables, or match statistics. The spawned player returns using the player Ghost prefab's defaults and spawn placement. A future server-side disconnect snapshot/restore system must persist those gameplay fields safely before this can be considered seamless recovery.

Test network loss, app suspension, reconnect inside/outside the 60-second lease, duplicate credential replay, two allowed reconnects, a third reconnect, and reconnect during warmup versus active play. No Unity compilation or live network test has been performed.
