# RECON Server Reassignment and Crash Recovery

## Recovery flow

A server process is considered healthy only while the external recovery coordinator receives its authenticated heartbeat. The coordinator, not the Android client, decides whether an allocation is dead and whether a replacement may be promoted.

1. The allocated server starts with the original `MATCH_ID`, `UNITY_ENVIRONMENT_ID`, the same admission HMAC secret and the same external checkpoint store.
2. Before listening, the server fetches the latest checkpoint using its provider-issued server instance ID and generation. The remote service fences the request against the active allocation record.
3. Once the trusted Matchmaker roster and checkpoint have been validated and the UDP listener is open, the server sends a heartbeat every 5 seconds.
4. The recovery coordinator records the current endpoint and lease. It must validate the instance ID and generation against the hosting provider's allocation/deployment record; a server process cannot promote itself by choosing a larger generation.
5. If heartbeats stop for 15 seconds, the coordinator marks the match `recovering` and asks the hosting control plane to allocate a replacement dedicated server.
6. The replacement uses the same match ID, environment, Matchmaker roster, HMAC secret and checkpoint store, but receives a new instance ID and a strictly higher generation.
7. The replacement loads the latest checkpoint before listening. Its first accepted heartbeat makes its endpoint `ready`. The coordinator then reports that endpoint to authenticated match participants.
8. Each Android client polls the Cloud Code recovery endpoint every 3 seconds after connection loss. Cloud Code checks the caller against the original Matchmaker result before returning any endpoint. The client requests a fresh one-use admission credential and connects to the new server.
9. The external store rejects checkpoint reads/writes/deletes from an old server generation, preventing a delayed old process from overwriting or deleting the replacement's state.

The match ID is preserved. The replacement is not a new matchmaking ticket and clients do not create new party tickets.

## Dedicated-server environment

In addition to the existing Matchmaker and checkpoint variables, the host must inject these protected variables per allocation:

- `RECON_SERVER_INSTANCE_ID`: optional explicit instance override. On Edgegap, the server automatically uses `ARBITRIUM_REQUEST_ID` as its immutable deployment ID.
- `RECON_SERVER_GENERATION`: positive monotonically increasing integer for this match. The first Edgegap allocation defaults to generation 1; the coordinator injects a higher value into each replacement.
- `RECON_PUBLIC_IP`: optional override; Edgegap supplies `ARBITRIUM_PUBLIC_IP`.
- `RECON_PUBLIC_UDP_PORT`: optional override; with the configured `gameport` UDP mapping, Edgegap supplies `ARBITRIUM_PORT_GAMEPORT_EXTERNAL`.
- `RECON_EXPECT_CHECKPOINT=true`: set only on a replacement allocation. The server then refuses to listen if the durable checkpoint is missing, expired or invalid, rather than accidentally starting a fresh match under the old match ID.

The initial Edgegap app version must provide hidden `RECON_CHECKPOINT_API_URL`, `RECON_CHECKPOINT_API_TOKEN`, `RECON_ADMISSION_HMAC_SECRET`, plus the Unity service-account credentials required by admission bootstrap. `MATCH_ID`, `UNITY_PROJECT_ID` and `UNITY_ENVIRONMENT_ID` are supplied by the Matchmaker/hosting integration. Replacement allocations receive these values directly from the coordinator. Secrets are never placed in the client build or Matchmaker custom data.

## Recovery API contract

The same HTTPS service base URL is used for checkpoint storage and recovery coordination.

### Server heartbeat

`POST /v1/matches/{matchId}/server/heartbeat?environmentId={environmentId}`

Required headers:
- `Authorization: Bearer <server-token>`
- `X-RECON-Server-Instance: <provider-instance-id>`
- `X-RECON-Server-Generation: <positive-generation>`

JSON body fields:
- `matchId`, `environmentId`
- `serverInstanceId`, `serverGeneration`
- `publicIp`, `externalUdpPort`
- `checkpointSequence`, `sentAtUnixSeconds`

The service must verify the instance and generation against a trusted allocation record from the hosting provider, verify match/environment identity, and reject stale generations. It must not trust an IP, port, instance ID or generation merely because a server process supplied it. A successful response means the lease was renewed.

### Authenticated client lookup

`GET /v1/matches/{matchId}/recovery-assignment?environmentId={environmentId}`

Cloud Code calls this endpoint using a dedicated read-only recovery lookup token after independently verifying that the authenticated caller appears exactly once in the official Matchmaker result for the same match and environment.

Response JSON:
- `matchId`, `environmentId`
- `status`: `active`, `recovering`, `ready` or `closed`
- `generation`
- `ip`, `port` when active/ready
- `updatedAtUnixSeconds`

The endpoint must return `recovering` after the current heartbeat lease expires and while a replacement is provisioning. It returns `ready` only after the replacement's checkpoint has been accepted and its heartbeat has renewed the new generation's lease. It returns `closed` after the match is complete or permanently abandoned.

### Checkpoint fencing

Every checkpoint GET/PUT/DELETE request also includes the server instance and generation headers. The store must allow only the currently promoted allocation to read or mutate the live checkpoint. The old process must receive HTTP 409/412 after a replacement is promoted, including for delayed checkpoint deletion.

## Cloud Code setup

Deploy `RECONAdmissionCredentialModule.cs` with both endpoints:
- `ClaimAdmissionCredential`
- `GetMatchRecoveryAssignment`

Add these Cloud Code Secret Manager secrets:
- `RECON_ADMISSION_HMAC_SECRET`
- `RECON_CHECKPOINT_API_URL`
- `RECON_CHECKPOINT_API_TOKEN` (server-only read/write/heartbeat token)
- `RECON_RECOVERY_LOOKUP_API_TOKEN` (Cloud Code read-only lookup token)

The C# module verifies the caller against Matchmaker before it requests the recovery assignment. The token and endpoint are never returned to the client. The existing admission credential function continues to issue a fresh five-minute one-use credential for the recovered server.

## Hosting-provider orchestration requirements

The repository implements the dedicated-server heartbeat, client recovery polling and Cloud Code authorization seam. The external coordinator/hosting adapter must still be deployed. It must:

- Monitor 5-second heartbeats and expire the lease after 15 seconds.
- Use the Edgegap control plane (or another selected provider) to allocate a replacement for the same match ID.
- Register the replacement's provider-issued instance ID and higher generation before it starts checkpoint retrieval.
- Pass the original match ID, environment, secret references and public endpoint into the replacement's protected environment, and set `RECON_EXPECT_CHECKPOINT=true`.
- Mark the new endpoint ready only after checkpoint validation and a healthy server heartbeat.
- Fence the previous generation immediately when promoting the replacement.
- Enforce a 45-second maximum checkpoint age and a 60-second reconnect grace period; if the replacement cannot restore within those bounds, close the match instead of silently starting a fresh one.

The reference coordinator and Edgegap deployment API client are now included under `Backend/RECONRecoveryCoordinator/`. The service has not been built or deployed, no PostgreSQL database or Edgegap account credentials have been configured, and no live failover test has been run.

When an old server receives HTTP 409/412 on its heartbeat because a higher generation has been promoted, it marks its admission roster failed and requests disconnect for every connected client. The hosting control plane must still terminate the old deployment; this in-process fence is an additional split-brain safeguard, not a substitute for stopping the old container.

## Edgegap API integration

The coordinator uses Edgegap's documented deployment API: `POST https://api.edgegap.com/v2/deployments` with application, version, a geo-coordinate placement hint, tags and per-deployment environment variables. It verifies candidate readiness with `GET https://api.edgegap.com/v1/status/{request_id}` and requests graceful termination with `DELETE https://api.edgegap.com/v1/stop/{deployment_id}`.

The server reads Edgegap's injected `ARBITRIUM_REQUEST_ID`, `ARBITRIUM_PUBLIC_IP` and `ARBITRIUM_PORT_GAMEPORT_EXTERNAL` when no explicit RECON overrides are set. The configured Edgegap app-version UDP port must be named `gameport` (or the coordinator's `EDGEGAP_PORT_NAME` and server port lookup must be changed together). See the official [Edgegap Dedicated Servers API](https://docs.edgegap.com/docs/api/dedicated-servers) and [deployment injected variables](https://docs.edgegap.com/learn/orchestration/deployments).
