# RECON Cloud Code admission module

This folder contains the C# Cloud Code module source for `ClaimAdmissionCredential`:

- `RECONAdmissionCredentialModule.cs`

## Add to a Cloud Code module project

Use Unity's current Cloud Code C# module project scaffold and deployment workflow, then include this source file in that project. The module requires the Cloud Code Core and Cloud Code APIs packages, including the Game API client extension used by `config.AddGameApiClient()`. Use the package versions supported by the selected Unity Cloud Code environment rather than copying arbitrary versions into the Unity game manifest.

The module function uses:
- `IExecutionContext.PlayerId` as the authenticated caller identity.
- `IExecutionContext.ServiceToken` to retrieve the official Matchmaker result.
- `IGameApiClient.SecretManager.GetSecret` to retrieve the signing key and read-only coordinator lookup credentials.
- The recovery coordinator's `/recovery-assignment` endpoint to require a fresh `active` heartbeat and resolve the current endpoint/generation before signing.

Official setup references:
- https://docs.unity.com/en-us/cloud-code/3.2/modules
- https://docs.unity.com/en-us/cloud-code/3.2/modules/how-to-guides/token-support
- https://docs.unity.com/en-us/services/secret-manager/tutorials/integrations/cloud-code/modules

## Configure the signing secret

Create a Secret Manager secret named `RECON_ADMISSION_HMAC_SECRET` containing at least 32 cryptographically random bytes. Grant Cloud Code access to the secret. Inject the exact same value into the Edgegap dedicated-server environment under the same variable name. Keep the secret out of source control, the Android build, and all logs.

## Endpoint and access control

Deploy the module endpoint as `ClaimAdmissionCredential`. Configure access control so only authenticated Unity players can invoke it. The caller supplies only the assigned `matchId`; the module obtains the caller's player ID from the authenticated execution context and verifies that ID appears exactly once in Matchmaker's stored results before signing a credential.

Response fields are lower camel case:
- `version` (currently 2)
- `matchId`
- `playerId`
- `generation`
- `ip`
- `port`
- `expiresAtUnixSeconds`
- `credential`

The v2 HMAC payload includes the match ID, coordinator-authoritative server generation, authenticated player ID and expiry. The dedicated server verifies that signature against its own `RECON_SERVER_GENERATION`. Credentials minted for an older generation therefore fail on a promoted replacement server. The client connects only to the endpoint returned with that signed credential and refreshes its in-memory endpoint on every reconnect.

**Deployment must be coordinated:** deploy the v2 server verifier and its `RECON_SERVER_GENERATION` environment configuration together with the updated Cloud Code module and client. An older server build that only understands v1 credentials will reject v2 admission requests.

## Deployment status

Source only. The module project scaffold, package restore, deployment, Secret Manager access grant, endpoint access policy, and live Matchmaker tests have not yet been performed.


## Authenticated player match history

The module exposes `GetMyMatchHistory` without a caller-supplied player ID. It derives identity exclusively from `IExecutionContext.PlayerId`, scopes results to `IExecutionContext.EnvironmentId`, and calls the coordinator's private player-history endpoint. The coordinator lookup token is read from Secret Manager and is never returned to the client.

Required Secret Manager entries:
- `RECON_CHECKPOINT_API_URL`: HTTPS base URL of the recovery coordinator.
- `RECON_RECOVERY_LOOKUP_API_TOKEN`: read-only lookup token of at least 32 bytes.

The function returns the 20 most recent completed matches in the current environment. It accepts no player ID, environment ID, limit, or offset from the client. The coordinator independently requires the lookup token and only returns completed-match rows. History appears only after the dedicated server has submitted participant results and match completion has been recorded.

## Match server recovery endpoint

The same module source also exposes `GetMatchRecoveryAssignment`. It:
- Derives the player identity from `IExecutionContext.PlayerId`.
- Fetches the official Matchmaker results and verifies the caller appears exactly once in the requested match and environment.
- Reads `RECON_CHECKPOINT_API_URL` and `RECON_RECOVERY_LOOKUP_API_TOKEN` (read-only; do not reuse the dedicated-server token) from Cloud Code Secret Manager.
- Calls the external recovery API and validates the returned match/environment identity, state, generation and endpoint.
- Returns only the recovery state and current public endpoint; it never returns the service token.

Configure the additional Secret Manager entries `RECON_CHECKPOINT_API_URL` and `RECON_RECOVERY_LOOKUP_API_TOKEN`. Do not grant Cloud Code the dedicated server's write-capable `RECON_CHECKPOINT_API_TOKEN`. Restrict the module endpoint to authenticated Unity players. The recovery API contract is documented in [SERVER_REASSIGNMENT_AND_RECOVERY.md](../../Documentation/SERVER_REASSIGNMENT_AND_RECOVERY.md).

The Android matchmaking client polls this endpoint after losing its match connection. It accepts a replacement only when the recovery coordinator reports a higher server generation, then claims a fresh admission credential and reconnects to the same match ID.

## Deployment status

The heartbeat system, Cloud Code lookup and client reconnect flow are source integrations. The external recovery coordinator, hosting-provider failover adapter, Cloud Code deployment, secrets, Edgegap allocation flow and live failover tests are not configured or deployed.


## Verified assignment handoff

The party host can publish a member-visible endpoint property to notify squad members that a match was found. Treat those properties as an untrusted notification only. Every client must call the `verifyAssignment` action before connecting. The action confirms current party membership, reads the host-owned ticket ID from the trusted reservation coordinator, retrieves Matchmaker status using the party host's authenticated player ID, and returns the endpoint only when Matchmaker reports `Found` for the same match ID with a valid public IPv4 and UDP port. The client connects only to that returned endpoint and then claims its own admission credential. Never remove this verification step or treat party-session properties as proof of server allocation.


## Authenticated seasonal leaderboard client

The module exposes GetSeasonLeaderboard(category, season). It requires an authenticated Unity player, derives environment from the execution context, accepts only solo/duo/squad and UTC YYYY-MM, and reads RECON_RECOVERY_LOOKUP_API_TOKEN plus RECON_CHECKPOINT_API_URL from Secret Manager. The lookup token is sent only server-to-server. It validates returned category, environment, season and a maximum of 100 rows. The response contains stable Player IDs, not display names; the game must not invent names. The Unity lobby leaderboard UI calls this module endpoint and offers Solo, Duo and Squad tabs.
