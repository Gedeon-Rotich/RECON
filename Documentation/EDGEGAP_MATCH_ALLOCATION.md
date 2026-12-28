# RECON Matchmaker-to-Edgegap Allocation Contract

## Status

Architecture contract prepared; live allocation is **not enabled** yet. The existing RECON backend can deploy and inspect Edgegap servers for recovery, but the Unity Matchmaker party ticket flow does not yet provide a verified source of each player's public IP or a complete match-assignment callback. Do not connect these systems by guessing an IP, trusting a client-supplied address, or treating a Unity Matchmaker ticket ID as an Edgegap deployment ID.

## Confirmed Edgegap API contract

The coordinator must call Edgegap from the trusted backend only:

- Create: `POST https://api.edgegap.com/v2/deployments`
- Auth header: `Authorization: token <EDGEGAP_API_TOKEN>`
- Required body fields: `application`, `version`, and a non-empty `users` array.
- A player location entry can be `{ "user_type": "ip_address", "user_data": { "ip_address": "<public-ip>" } }` or a geo-coordinate entry.
- Success is HTTP `202` with `request_id`.
- Poll deployment: `GET https://api.edgegap.com/v1/status/{request_id}`.
- A usable endpoint requires `current_status = "Ready"`, a public IP/FQDN, and the named external UDP port mapping. External ports are assigned dynamically; clients must use the external port, not the internal listener port.
- Stop: `DELETE https://api.edgegap.com/v1/stop/{request_id}`.

The Edgegap API token stays in the coordinator secret store. It must never be embedded in Unity, Cloud Code, the Android client, or the dedicated server. Edgegap documents its management API as backend-only and warns that its secret token grants broad account access.

## Required allocation sequence

1. Unity Cloud Code validates the authoritative party roster and creates one Unity Matchmaker ticket for the party.
2. The trusted matchmaking backend observes the authoritative matched state and obtains the complete match roster.
3. The backend supplies Edgegap with placement inputs sourced from a trusted server-side source. Preferred input is the public IP observed by a trusted ingress/service for each authenticated player. If that is unavailable, use an explicitly configured, documented geo-placement policy; do not infer a location from the user's device, account ID, or an untrusted client field.
4. The coordinator creates one Edgegap deployment for the match. It persists a durable allocation record before making the provider request and never blindly repeats an ambiguous create request.
5. The coordinator polls the exact Edgegap request ID until Ready, Error, or a bounded timeout. On Ready, it validates application, version, public endpoint and the configured UDP mapping.
6. A trusted Cloud Code/server-to-server callback publishes `recon_match_id`, `recon_server_ip`, and `recon_server_port` to the party session. The existing Unity client bridge already consumes these assignment properties.
7. Every client connects to the same dedicated server. The server verifies each player's signed admission credential and match membership; knowing the IP/port is not admission.
8. At match end, the authoritative server reports completion and the coordinator stops the deployment. A TTL/max-duration remains a cost-safety backstop.

## Non-negotiable safety and reliability rules

- A client cannot call Edgegap management APIs or supply an Edgegap token.
- A player IP is a placement hint only, never identity or proof of admission.
- Never use one party member's IP as if it represented all 100 players. Include the complete authenticated match roster when available.
- Do not start a deployment until the matchmaking result is authoritative and the match roster is final.
- Use a durable unique allocation key `(environmentId, matchId)`; a repeated request for the same match returns its existing state.
- Persist the provider request ID as soon as the Edgegap create response is received. If the request times out after transmission and the outcome is ambiguous, mark it `uncertain` and reconcile it; do not issue a second deployment automatically.
- Only publish a connection assignment after Edgegap reports Ready and the endpoint passes app/version/UDP-port validation.
- Treat Edgegap `request_id` as the deployment identifier; do not confuse it with the Unity Matchmaker ticket ID.
- Keep player IPs short-lived, encrypted at rest where retained, access-restricted, and out of logs. Prefer minimizing retention after placement completes.

## Integration blocker to resolve before enabling allocation

The current Cloud Code script creates Unity Matchmaker tickets but does not expose a trusted server-side source of the full matched roster's public IP addresses, nor does it yet call the party session assignment publisher after Edgegap becomes Ready. The Unity client must not fill this gap by sending arbitrary IP addresses.

Before implementing the live allocation endpoint, choose and configure one of these trusted placement-input paths:

1. A trusted ingress that records the source IP against the authenticated Unity Player ID and exposes it only to Cloud Code/coordinator; or
2. A server-side account/profile location service with an explicit geo-placement policy and user consent.

Then implement the durable allocation state machine, the Cloud Code server-to-server handoff, party-session assignment publication, timeout/reconciliation and deployment cleanup together. Until those pieces are wired, matchmaking must not claim that a player has been allocated to an Edgegap server.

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
