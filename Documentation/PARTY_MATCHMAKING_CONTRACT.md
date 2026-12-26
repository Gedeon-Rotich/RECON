# RECON party matchmaking contract

## Party session identity

RECON's party is created through the Unity Multiplayer Services (MPS) Sessions SDK. An MPS session is backed by a Lobby record; the session ID is the identifier used to retrieve that backing lobby through the Lobby service. The client-side session `Type` (currently `recon-party`) is not the lobby/session ID and is not stored by the service.

The Cloud Code script `CloudCode/RECONMatchmaking/RECONPartyMatchmaking.js` therefore expects `partySessionId` to be the actual MPS session ID and calls `LobbyApi.getLobby(partySessionId, "cloud-code")` to read the authoritative member roster and host. Do not pass the join code or the literal session type `recon-party`.

Unity documentation:
- [MPS sessions overview](https://docs.unity.com/en-us/mps-sdk/sessions-overview): sessions use Lobby for storage and are distinct from Matchmaker matches and Netcode connections.
- [MPS session properties and identifiers](https://docs.unity.com/en-us/mps-sdk/session-properties): distinguishes the service-backed session ID from the client-side Type.
- [MPS session event delivery](https://docs.unity.com/en-us/mps-sdk/session-event-delivery): confirms sessions use Lobby to store session and player state.
- [Cloud Code Lobby use case](https://docs.unity.com/en-us/cloud-code/scripts/use-cases/lobby): shows server-side Lobby retrieval using LobbyApi and a service ID.

## Trusted start flow

1. Client invokes Cloud Code with action `start` and its current MPS party session ID.
2. Cloud Code derives the caller from the authenticated `context.playerId`; it does not trust a client-supplied host or player list.
3. Cloud Code retrieves the backing Lobby and verifies caller is the current host and member.
4. It reads the Lobby's player IDs and member-visible `recon_ready`, plus host-controlled `recon_game_mode` and `recon_squad_size` properties.
5. It creates one Matchmaker ticket containing every party member, with party slot and squad metadata.
6. Cloud Save records the ticket against the authenticated host player ID. The same host can query status or cancel only for that same party session.

## Important production blocker: duplicate start race

The current Cloud Save read-then-create-then-write sequence is **not atomic**. Two simultaneous `start` invocations can both observe no active ticket and create two Matchmaker tickets before either writes its Cloud Save record. Cloud Save is currently used as a record store here, not as a compare-and-swap lock.

Do not treat the current flow as production-safe against duplicate concurrent starts. A correct fix needs a transactional reservation/idempotency service with a durable reservation ID and explicit handling for the uncertain outcome where Matchmaker created a ticket but Cloud Code timed out before saving its ticket ID. A reservation lease must not simply expire and permit another create: that could produce a second ticket while the first remains live. The coordinator or an equivalent transactional backend must reconcile that ambiguous state before releasing the reservation.

The party-to-Lobby mapping is not the blocker: MPS documents that each session uses an underlying Lobby record. The unresolved work is atomic ticket creation/idempotency and its crash-recovery behavior.

## Current scope

- Queue: `recon-br-100`.
- Game mode: Battle Royale only (`gameMode = 0`).
- Supported squad sizes: 1, 2, or 4.
- A party cannot exceed its selected squad size.
- Matchmaker ticket includes all party members in a single group.
- This does not yet implement production group backfill, host migration during matchmaking, player-IP geo metadata, or live Edgegap allocation.
