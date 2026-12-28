# RECON Matchmaker-to-Edgegap Allocation Contract

## Status

The consented placement-hint publisher and durable allocation journal are now implemented in source. Live allocation is **not enabled** and has not been tested end-to-end. The remaining blockers include verifying Cloud Code access to private Lobby player data, completing the Matchmaker assignment handoff to the client/server, and validating a real non-production Edgegap deployment. Do not treat a client-supplied address as trusted identity or a Unity Matchmaker ticket ID as an Edgegap deployment ID.

## Confirmed Edgegap API contract

The current server-side Unity Cloud Code Matchmaker allocator calls Edgegap. It reads the Edgegap API token from Unity Secret Manager; the token is not embedded in source code, Unity client assets, Android builds, or the dedicated server. The coordinator separately holds its own Edgegap token for recovery operations. Both are backend-only secrets:

- Create: `POST https://api.edgegap.com/v2/deployments`
- Auth header: `Authorization: token <EDGEGAP_API_TOKEN>`
- Required body fields: `application`, `version`, and a non-empty `users` array.
- A player location entry can be `{ "user_type": "ip_address", "user_data": { "ip_address": "<public-ip>" } }` or a geo-coordinate entry.
- Success is HTTP `202` with `request_id`.
- Poll deployment: `GET https://api.edgegap.com/v1/status/{request_id}`.
- A usable endpoint requires `current_status = "Ready"`, a public IP/FQDN, and the named external UDP port mapping. External ports are assigned dynamically; clients must use the external port, not the internal listener port.
- Stop: `DELETE https://api.edgegap.com/v1/stop/{request_id}`.

Edgegap documents its management API as backend-only and warns that its secret token grants broad account access. Keep the token in a server-side secret manager and never place it in source code, client builds, or the dedicated-server container.

## Required allocation sequence

1. Unity Cloud Code validates the authoritative party roster and creates one Unity Matchmaker ticket for the party.
2. The trusted matchmaking backend observes the authoritative matched state and obtains the complete match roster.
3. Each player explicitly opts in through the online lobby. Their own device publishes a public IPv4 placement hint to their own private Lobby player data. Cloud Code validates the format and copies each player's hint into Matchmaker custom data. This hint is client-controlled and spoofable; it is for placement only. A trusted ingress-observed address remains a possible future improvement.
4. The Cloud Code allocator sends the Matchmaker roster's placement hints to the trusted Edgegap API. Before the provider call, it asks the coordinator to reserve a durable allocation row keyed by Matchmaker match ID and a hash of the sorted placement hints. It never blindly repeats an ambiguous create request.
5. After Edgegap returns HTTP 202, the Cloud Code allocator stores the exact provider request ID in the coordinator journal. The allocator then polls that exact Edgegap request ID. The current poller validates Ready state, public IPv4 and the configured external UDP mapping; app/version verification and live endpoint validation remain part of non-production testing.
6. Matchmaker must attach the resulting connection assignment to the matched tickets. The current Unity party bridge can consume `recon_match_id`, `recon_server_ip`, and `recon_server_port` session properties, but the Matchmaker result-to-party-session publication/consumption path is not yet wired.
7. Every client connects to the same dedicated server. The server verifies each player's signed admission credential and match membership; knowing the IP/port is not admission.
8. At match end, the dedicated-server ECS reporter waits for remote checkpoint deletion to be acknowledged, then holds a 20-second results grace and submits the authoritative result using its server instance/generation identity. The coordinator validates the current generation, stores the result once, closes the match, clears its checkpoint, and queues active plus pending Edgegap deployments for provider shutdown. A background worker retries stop failures; a TTL/max-duration remains a cost-safety backstop.

## Non-negotiable safety and reliability rules

- A client cannot call Edgegap management APIs or supply an Edgegap token.
- A player IP is a placement hint only, never identity or proof of admission.
- Never use one party member's IP as if it represented all 100 players. Include the complete authenticated match roster when available.
- Do not start a deployment until the matchmaking result is authoritative and the match roster is final.
- Use a durable unique allocation key based on the Matchmaker `matchId`; a repeated request for the same match returns its existing request ID or is blocked by its `creating`/`uncertain` state.
- Persist the provider request ID as soon as the Edgegap create response is received. If the request times out after transmission and the outcome is ambiguous, mark it `uncertain` and reconcile it; do not issue a second deployment automatically.
- Only publish a connection assignment after Edgegap reports Ready and the endpoint passes app/version/UDP-port validation.
- Treat Edgegap `request_id` as the deployment identifier; do not confuse it with the Unity Matchmaker ticket ID.
- Keep player IPs short-lived, encrypted at rest where retained, access-restricted, and out of logs. Prefer minimizing retention after placement completes.

## Integration blockers to resolve before enabling allocation

The lobby now displays a public-IP placement disclosure and explicit **Allow Server Placement** / **Withdraw Placement Consent** controls. Each player publishes only their own `recon_placement_ip` property, marked private, and withdrawal clears it and resets readiness. Cloud Code validates each member's hint and fails closed when one is missing. The value is still client-controlled and spoofable, so it may influence placement only; it must never be used for identity, authorization, anti-cheat, or admission. Verify in a two-client Unity test that Cloud Code's Lobby integration can read the private property. Do not change it to squad-visible to work around a permissions issue.

The client placement provider and lobby bridge have not been compiled or exercised in Unity. The configured HTTPS endpoint and consent withdrawal behavior still need Android testing. The Cloud Code module execution context does not document a trusted caller source-IP field, so do not assume `IExecutionContext` provides one. The durable journal now blocks duplicate deployments and provides operator-only pending/resolve endpoints with immutable evidence audit. It does not automatically search Edgegap for orphan deployments; operators must inspect Edgegap and resolve `creating`/`uncertain` rows using verified evidence. The Matchmaker result-to-party-session assignment handoff and full non-production tests remain outstanding. Authoritative match completion reporting and durable Edgegap stop retries are now implemented in source, but Unity compilation, real Edgegap stop behavior, and end-to-end lifecycle tests remain outstanding.

## Deployment prerequisites

- Configure the Edgegap application/version and a UDP listener mapping named exactly as `EDGEGAP_PORT_NAME` (currently defaults to `gameport`).
- Ensure the app version injects the match identity, environment, generation, admission/checkpoint settings and Unity service-account credentials needed by the existing server bootstrap. Never inject the Edgegap management token into the container.
- Set a max deployment duration that covers expected match length and recovery allowance.
- Apply all pending coordinator database migrations before deploying a new coordinator build.
- Test create, poll, Ready endpoint parsing, stop, failure, duplicate requests and ambiguous timeouts in a non-production Edgegap application before enabling real matches.

## References

- Edgegap API authentication and backend-only warning: https://docs.edgegap.com/docs/api
- Edgegap v2 deployment request and v1 status response: https://docs.edgegap.com/docs/api/dedicated-servers
- Edgegap deployment placement inputs and dynamically assigned external ports: https://docs.edgegap.com/learn/orchestration/deployments
- Edgegap matchmaking/deployment lifecycle: https://docs.edgegap.com/learn/matchmaking

## Match completion and Edgegap cleanup

The server reports a BR result only after its replicated ECS match runtime reaches `Completed`, remote checkpoint deletion is acknowledged, and a 20-second results grace expires. Pre-match roster timeouts can report an abort without a checkpoint. The coordinator validates the authenticated server instance and generation against the active recovery record, rejects stale/competing reports, stores the winner/alive/participant snapshot, marks the match closed, and queues both active and pending deployment request IDs for stop. The background worker retries Edgegap stop failures; queue rows retain attempts and a bounded last-error string. The stop queue is idempotent by provider request ID. Existing databases must apply migration `004_match_completion_and_edgegap_cleanup.sql`.

The client cannot request match completion or provider shutdown. This route is called only by the dedicated server using the server API token already injected into its hidden recovery configuration. Do not expose that token to clients. The 20-second results grace and stop retry behavior require real Unity/Edgegap validation before production use.

## Match assignment liveness gate

A Matchmaker ticket reaching `Found` is not treated as proof that the dedicated server is accepting connections. Before a party member receives a trusted connection assignment, `RECONPartyMatchmaking.verifyAssignment` also queries the recovery coordinator's read-only `/v1/matches/{matchId}/recovery-assignment` endpoint using the Cloud Code-only `RECON_RECOVERY_LOOKUP_API_TOKEN` and `RECON_CHECKPOINT_API_URL` secrets.

The coordinator must report `active` with a fresh heartbeat (the coordinator's 15-second freshness rule), a valid public IPv4 endpoint, UDP port and current server generation. A `pending` or `recovering` state is retried by the client for up to 60 seconds; a `closed` match is rejected. The client connects to the coordinator's live endpoint and generation, not merely the original Matchmaker endpoint. Each party member still obtains their own admission credential, and the dedicated server validates it.

This is a source-level liveness gate, not a substitute for operational deployment. The coordinator and PostgreSQL must be deployed, the two read-only secrets configured in Cloud Code Secret Manager, and the server heartbeat must be verified in an actual Edgegap match. No live Edgegap or Unity runtime test has been performed yet.
