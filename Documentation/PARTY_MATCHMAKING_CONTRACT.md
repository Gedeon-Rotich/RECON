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
5. Cloud Code serializes the authoritative roster and obtains a transactional reservation (the coordinator computes the SHA-256 fingerprint) from the private recovery coordinator before calling Matchmaker.
6. The reservation transitions from `reserved` to `creating` before the external ticket-create request. A successful ticket ID is persisted as `created`; an ambiguous timeout is fenced as `uncertain` and cannot be retried as a new ticket.
7. Status reads the coordinator's durable ticket record. Cancellation deletes the exact Matchmaker ticket first, then releases the coordinator reservation. Cloud Save is retained only as a compatibility mirror, not as the source of truth.

## Atomic ticket reservation and recovery

The duplicate-start race is now guarded by the PostgreSQL-backed coordinator reservation API. The Cloud Code script verifies the authoritative Lobby host, roster and readiness first, hashes the roster and matchmaking settings, then reserves the host/party identity before creating one grouped Matchmaker ticket.

A reservation in `creating` or `uncertain` is never automatically expired. This is intentional: a timeout may occur after Matchmaker created a ticket but before Cloud Code received its ID. Such a reservation remains locked until an operator reconciles the Matchmaker ticket and releases it safely. A confirmed cancellation deletes the ticket before releasing the durable reservation. Cloud Save is only a compatibility mirror.

Deployment requirements: configure `RECON_MATCHMAKING_API_URL` and `RECON_MATCHMAKING_API_TOKEN` as Cloud Code secrets, grant the script access to both, and expose the coordinator only over HTTPS. This is source-code integration; it has not yet been deployed to Unity Cloud Code or exercised against a live Matchmaker queue.

## Current scope

- Queue: `recon-br-100`.
- Game mode: Battle Royale only (`gameMode = 0`).
- Supported squad sizes: 1, 2, or 4.
- A party cannot exceed its selected squad size.
- Matchmaker ticket includes all party members in a single group.
- This does not yet implement production group backfill, host migration during matchmaking, player-IP geo metadata, or live Edgegap allocation.
