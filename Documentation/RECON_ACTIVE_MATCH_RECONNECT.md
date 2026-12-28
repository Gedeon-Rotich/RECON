# RECON active-match reconnect

## Purpose

This flow is separate from Multiplayer Services party-session recovery. Party recovery restores the player's membership in the online party; active-match recovery reconnects the Netcode for Entities client to the same allocated dedicated server and asks that server to restore the player's last server-authoritative gameplay snapshot.

## Client flow

1. The client receives a server assignment only after the authenticated Matchmaker assignment verification flow.
2. `RECONMatchConnectionManager` stores a local in-memory copy of that assignment for the current match.
3. Both initial admission failures (for example, a server still starting or being promoted) and unexpected transport losses enter the same bounded retry path. The manager schedules up to two automatic retries with a short bounded delay; intentional exits and invalid assignments rejected before admission are not retried.
4. Each retry calls the authenticated Cloud Code admission endpoint again. It does not reuse the prior one-use credential and does not send a player ID, squad ID, inventory, position, or health as trusted data.
5. At each credential request, Cloud Code re-reads the coordinator's authoritative active assignment. If recovery promoted a replacement, the response carries the replacement endpoint and generation; the client refreshes its in-memory assignment before connecting.
6. `OnReconnectAttemptStarted`, `OnReconnectExhausted`, and `OnStateChanged` are available for a future reconnect banner / retry UI.
7. `DisconnectFromMatch()` intentionally suppresses reconnect, clears the saved assignment, and is used by the post-match return flow.


## App-restart recovery

- After Cloud Code verifies the party assignment against Matchmaker, the client saves only the assigned **match ID** in PlayerPrefs under a key scoped to the authenticated Unity Player ID.
- The client does not persist the server IP, UDP port, server generation, or admission credential. On the next app launch, it initializes Unity Services, signs in, reads that non-secret hint, and calls `GetMatchRecoveryAssignment`.
- Cloud Code ignores any client-supplied player identity, fetches the authoritative Matchmaker result, and requires the authenticated player to appear exactly once in that match roster before it queries the recovery coordinator.
- The coordinator returns the current active/replacement generation endpoint or a recovering/closed state. The client validates the public IPv4 endpoint and claims a fresh, short-lived, one-use admission credential before connecting.
- The initial-join retry path does not extend or bypass the server's reconnect lease. Before a player has connected, the server admission roster must still be accepting new admissions; after a previous connection, the original server still enforces the existing 60-second reconnect lease and two-attempt ceiling. App restart does not extend either limit. The client retries the same reported server generation at most twice during its bounded recovery window; the server independently enforces its own lease and attempt counter. If the player restarts too late, the server denies admission; the client does not resurrect the player.
- The saved hint is cleared after an authenticated lookup confirms the match is closed, or when the player explicitly returns to the party. Transient lookup failures retain the hint for a later retry.
- Anonymous Authentication is suitable only for development/device continuity. Before release, link the player's durable account; reinstalling the app or clearing app data can lose anonymous identity and local PlayerPrefs.

## Recovery overlays

- Add `RECONMatchReconnectHUD` to an active GameObject in the startup/gameplay scene. It finds the `RECONMatchConnectionManager`, `RECONMatchmakingClient` and `RECONPostMatchReturnCoordinator` if Inspector references are not assigned. Keep the object alive while startup recovery runs.
- The overlay creates its own screen-space Canvas, dark blocking panel, status message and action buttons. It covers both startup recovery after app restart and unexpected transport loss during an active match.
- The HUD listens to matchmaking-client and connection-manager state events. During app-start recovery it displays secure lookup progress, offers RETRY RECOVERY after transient failure, and offers RETURN TO PARTY only when party membership is available. During an active match it displays the reconnect attempt counter and exhaustion state.
- The **RETURN TO PARTY** button appears only after the configured retry limit is exhausted (or automatic retries are disabled). It intentionally disconnects locally, then calls `RECONPostMatchReturnCoordinator.ReturnToPartyFromReconnect()`.
- The return coordinator records the player's `recon_returned` party property and restores the lobby HUD. It does not shut down the dedicated server or clear the shared assignment until the host confirms all current party members have returned.
- The overlay creates a legacy UGUI EventSystem only when the scene has none. If the project uses a custom Input System UI module, keep the project's EventSystem and assign it in the scene; the HUD will reuse it.

## Party and dedicated-server state boundary

The party session publishes `recon_match_phase` so all lobby clients can display the same broad queue/assignment phase. It is written by the current party host and is deliberately non-authoritative. On assignment, every member independently verifies the Matchmaker result through Cloud Code and claims a fresh one-use admission credential. The bridge sets the initial server generation to 1; a replacement generation must come from the authenticated recovery-assignment endpoint.

Once connected, the dedicated server's replicated ECS match runtime and server-owned player components determine the actual match phase and player state. The party session property must never be used to infer that a player is alive, admitted, eliminated, or that a match is complete. The server's completion report and recovery coordinator remain authoritative for match closure and replacement generations.

## Server enforcement

- The server admission roster binds the credential's authenticated Unity Player ID to the original Matchmaker roster entry and squad.
- HMAC v2 credentials are bound to match ID, current server generation, authenticated player ID and expiry. The dedicated server validates the signature against its own `RECON_SERVER_GENERATION`; a credential minted for an older generation cannot authorise entry to a replacement.
- Every credential request requires a fresh `active` coordinator assignment. `recovering`, `closed`, missing and stale-heartbeat states do not receive an admission credential.
- The server opens a 60-second reconnect lease after it detects the prior connection is gone (or an approved reconnect never reaches player spawn).
- The server permits no more than two reconnect attempts for a player in the same match.
- A reconnect is denied if the lease expired, the roster entry was revoked, the recovery snapshot is missing, or the player was eliminated.
- The server snapshots current authoritative vitals, inventory, weapons, combat stats, movement and transform. The client never submits this state.
- Before restoring the last position, the server checks bounds and tests a standing-body AABB against the current ECS physics world. It tries deterministic nearby offsets and rejects the reconnect if no safe position is found.
- Healing, flash, reload, aim, recoil and vertical movement transient state are reset during restore.

## Important limitations

- This is a bounded best-effort reconnect, not a guarantee that every disconnect can be recovered. The dedicated server must still be alive and the player must reconnect before the lease and attempt limits expire.
- The in-match reconnect overlay exposes the reconnect state, attempt counter, retry exhaustion and return-to-party action. The app-start recovery overlay also shows secure lookup progress and offers RETRY RECOVERY or RETURN TO PARTY after a failed lookup when party membership is available.
- The current snapshot is held in the live dedicated server's admission roster. It survives a client transport interruption, but not a dedicated-server process crash. Server crash recovery remains a separate durable checkpoint / replacement-server flow.
- The server endpoint and generation are not persisted on the client. The app stores only a non-secret match ID hint and re-resolves the assignment through authenticated Cloud Code after restart. Every in-process reconnect also re-resolves the live generation, preventing a replacement promotion from leaving the client on an old endpoint. This can recover a client process restart only while the original server remains available and the existing server-side reconnect lease is still valid; it does not extend the lease or restore an eliminated/expired roster entry.
- If the player is eliminated while disconnected, reconnect is intentionally refused; reconnect must never resurrect an eliminated player.
- No live server, Netcode transport, Unity compilation, ECS baking, Android build, or multi-client reconnect test has been performed for this source change.

## Required validation

1. Start a dedicated match with at least two clients.
2. Disconnect one client's network while the player is alive; verify the remaining client sees the server-authoritative player leave.
3. Restore network within the lease; verify the client receives a fresh credential, reconnects to the same match/generation, and returns with the server snapshot.
4. Repeat until the server's two-attempt limit is reached; verify further reconnect is denied.
5. Disconnect intentionally through post-match CONTINUE; verify no reconnect starts.
6. Disconnect while eliminated; verify the player cannot rejoin as alive.
7. Test a blocked or invalid last-known position; verify server rejects recovery rather than spawning inside geometry.
8. Force-close and relaunch the Android app while a player is alive and still inside the 60-second reconnect lease; verify the same authenticated Unity Player ID resolves the saved match ID through Cloud Code, obtains a fresh credential, and reconnects without a saved IP/port. Repeat after the lease expires and verify admission is denied.
9. Kill the dedicated server; verify this client reconnect flow does not claim to restore the match from memory. Exercise the separate durable server-recovery workflow instead.
