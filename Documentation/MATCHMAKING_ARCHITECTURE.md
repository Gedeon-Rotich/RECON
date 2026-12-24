# RECON Matchmaking Architecture

Status: Architecture and queue contract defined. No matchmaking ticket is sent yet. A secure party-ticket backend and dedicated hosting provider must be selected and configured before enabling the lobby's Find Match action.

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

## Required flow

1. All party members join the same `recon-party` session.
2. Each member sets their own member-visible `recon_ready=true` property.
3. The party leader presses **FIND MATCH**. The client sends the party session ID and requested mode to a trusted Cloud Code endpoint.
4. The Cloud Code endpoint authenticates the caller, verifies that they are the current party-session host, reads the authoritative session roster, checks that every member is ready, checks the queue size, and rejects duplicate or already-searching requests.
5. The backend creates **one Matchmaker ticket containing every party member's authenticated player ID**. The party is one indivisible ticket, so its members are assigned together.
6. Matchmaker groups compatible party tickets into a 100-player Battle Royale match and invokes the configured hosting allocation function.
7. The hosting integration allocates a dedicated server and returns the match allocation/connection information.
8. The backend publishes the ticket/match state to the party session. Every client sees the same state and can acknowledge the assignment.
9. Each client joins the allocated match session/server using the Netcode for Entities network connection path. The dedicated server validates the expected player list before spawning anyone.
10. On cancel, the backend verifies the party leader and deletes the active ticket. If allocation has already completed, cancellation becomes a controlled leave/abort flow rather than pretending the ticket was still queued.

## Matchmaker queue proposal

Create a queue named `recon-br-100` in the Unity Dashboard. Set the maximum players per ticket to 4. Attach an Android pool and configure the hosting type to use a Cloud Code allocation module for the chosen dedicated-server provider.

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

1. Choose the dedicated hosting provider and confirm its allocation API and pricing.
2. Deploy the `recon-br-100` Matchmaker queue and Android pool.
3. Implement Cloud Code party validation, ticket creation, status, and cancellation.
4. Add client calls and a visible queue timer/status to the lobby.
5. Add assignment publication and reconnect handling.
6. Create the server-side match session and connect Netcode for Entities.
7. Test with 2–4 party clients, then load-test 100 players on dedicated infrastructure.

## Official references

- Matchmaker setup and queue/pool configuration: https://docs.unity.com/en-us/mps-sdk/matchmaking/get-started-mm
- Matchmaker ticket lifecycle and hosting allocation: https://docs.unity.com/en-us/mps-sdk/matchmaking/mm-ticket-flow
- Matchmaker queues and pools: https://docs.unity.com/en-us/mps-sdk/matchmaking/queues-pools
- Matchmaker ticket limits and rate limits: https://docs.unity.com/en-us/mps-sdk/matchmaking/mm-rate-limits
- Matchmaker party ticket support (multiple players per ticket): https://docs.unity.org.cn/ugs/en-us/manual/matchmaker/manual/advanced-topics-parties
- Sessions and separate session types: https://docs.unity.com/en-us/mps-sdk/sessions-overview
- Multiplayer Services 2.x change notes: https://docs.unity.cn/Packages/com.unity.services.multiplayer%402.2/changelog/CHANGELOG.html

