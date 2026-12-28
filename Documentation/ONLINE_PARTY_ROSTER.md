# RECON Online Party Roster

Status: Session membership, display names, ready status, operator selections, and host-controlled queue settings are wired into the lobby. Unity compilation and two-client runtime validation are pending.

## Data flow

1. A player creates or joins a session with type `recon-party`.
2. Session options enable player-name synchronization with member visibility.
3. The bridge subscribes to `PlayerJoined`, `PlayerHasLeft`, `PlayerPropertiesChanged`, and `RemovedFromSession`.
4. On membership/player-property events, the bridge reads the current `ISession.Players` snapshot. It does not infer the roster from event ordering. Session-property and host-change events refresh the shared queue settings and leader marker.
5. Each member is represented by the authenticated Unity player ID and synchronized display name. If a name is unavailable, a shortened ID fallback is shown.
6. The bridge publishes the roster, current session host ID, authenticated local player ID, and session ID.
7. `RECONLobbyManager.ApplyOnlinePartyRoster` replaces the local roster, imports each member's ready flag, assigns squad slots, and marks the current service session host.
8. Each player writes their own member-visible `recon_ready` and `recon_operator` properties and saves current-player data. Changing operator also resets that player's ready flag. The session host writes member-visible `recon_game_mode` and `recon_squad_size` properties; clients read these values from the session snapshot.
8. Leaving or being removed from the online session clears the online roster and returns the lobby model to its main-menu state.

## What is authoritative

- Membership and player IDs: Unity Multiplayer Services session state.
- Current session host: Unity Multiplayer Services session host field.
- Display name: member-visible player-name property; a fallback is used if unavailable.
- Ready/unready: each authenticated player can update only their own member-visible player property; other members read it from the session roster.
- Operator selection: each authenticated player can update their own member-visible `recon_operator` property; other members see the selected operator index/name in the squad roster. The local client's preview is updated from its own synchronized selection.
- Game mode and squad size: session-level member-visible properties writable only through the SDK host handle. Team Deathmatch forces squad size 4, and a queue size cannot be smaller than the current party.

## What is not synchronized yet

- Server-side operator unlock validation and cosmetics.
- Party kicks and additional moderation controls.
- Matchmaking requests and dedicated-server allocation.
- Gameplay state or Netcode for Entities connections.

The HUD routes ready and queue-setting changes through the online session. The Find Match button remains a local prototype event and does not yet create a Matchmaker ticket.

## Two-client validation

1. Link the Unity project to the correct Unity Dashboard project.
2. Open the project in the pinned Editor and resolve packages.
3. Run two separate clients with separate Unity Authentication identities.
4. In client A, create an online party and share the join code.
5. In client B, join using that code.
6. Confirm both clients display the same two member IDs/names and the same current session host.
7. Close client B or leave the session; confirm client A's roster removes B.
8. Repeat with a third and fourth client.
9. Test host departure and confirm the new session host is reflected after the session events update.
10. Verify the Android clipboard and layout separately.

## Important limitations

This is a session roster, not a gameplay connection. Session events can arrive out of order or be unreliable; the bridge therefore rebuilds the display from the SDK-maintained current player collection after each event. The UI and scripts have not yet been compiled or run in Unity. Validate the pinned Multiplayer Services SDK 2.4.0 API surface in the Editor before relying on this integration.


## Party property keys

| Key | Scope | Visibility | Writer |
|---|---|---|---|
| `recon_ready` | Player | Member | That player only |
| `recon_game_mode` | Session | Member | Current session host |
| `recon_squad_size` | Session | Member | Current session host |

Game mode values are `0` (Battle Royale) and `1` (Team Deathmatch). Squad size values are `1`, `2`, and `4`. The SDK session host is the party settings authority only; it is not the future dedicated match server.


## Operator selection

The lobby writes the selected operator index as a string in the member-visible player property `recon_operator`. A selection change also writes `recon_ready=false`, forcing the player to confirm readiness again after changing character. The bridge refreshes the party roster from the session's player snapshot, and the HUD displays the operator name when that index exists in the local operator catalog.

This is display/coordination data, not an entitlement check. The dedicated match server must validate that the selected operator is allowed for that account and game mode before spawning the player. Operator indices must refer to a consistent catalog/version across clients; production should use stable operator IDs rather than relying on array positions.


## Party invitations and host moderation

- The lobby displays the service-generated party join code and provides a copy-to-clipboard action. Share the copied code with friends; they enter it in the join-code field and select **JOIN BY CODE**.
- The host sees a member selector and **REMOVE MEMBER** action. The bridge checks `ISession.IsHost`, obtains `AsHost()`, and calls `RemovePlayerAsync(playerId)`. Unity's service enforces the host permission.
- A host cannot remove their own account through this control; they must use **LEAVE ONLINE PARTY**. If the host leaves, Unity may assign another member as host.
- Non-host clients do not receive an active removal control. Roster refresh follows the session membership events after removal.
- This invite flow uses join codes rather than an operating-system share sheet. A native Android share intent can be added later.
- This is party-session administration only; reports, bans, block lists, matchmaking, and dedicated-server moderation are not implemented.


## Match server squad identity boundary

Party session membership and ready properties remain the source for the trusted backend's ticket composition. They are not copied directly from the Android client into a player Ghost. The dedicated server now has a separate `RECONMatchAdmissionEntry` buffer contract mapping each admitted Netcode `NetworkId` to a server-assigned squad ID. The trusted allocator/identity adapter must validate the authenticated player ID against the allocation roster before inserting an entry. Until that adapter is deployed, this is a server-side admission contract rather than an end-to-end matchmaking flow. See [MATCHMAKING_ARCHITECTURE.md](MATCHMAKING_ARCHITECTURE.md).


## Post-match return visibility and host changes

The member-visible player property `recon_returned` is read into the live roster as `HasReturnedFromMatch`. The lobby HUD displays whether each member has recorded their return. A player clears their own marker when creating or joining a party session, and readiness-up also clears that player's marker. The current session host is read from the Multiplayer Services session snapshot; host-change events refresh roster, settings, and any valid match assignment, then the new host rechecks whether all current members have returned. The bridge clears its local assignment de-duplication key when leaving or being removed from a session so a later session can publish the same assignment again.

This is a coordination display, not a heartbeat or proof that a disconnected player is online. A player who is absent from the current session roster is not counted by the host's all-current-members-returned check. Validate the intended behavior during temporary disconnects and host migration with multiple live clients before release.


## Party recovery after app restart or network interruption

The bridge stores the authenticated player's current party session ID and the client-side session type `recon-party` in PlayerPrefs, namespaced by Unity Authentication Player ID. It saves this mapping immediately after creating or joining a party. On app startup it initializes Unity services, asks Multiplayer Services for the player's joined session IDs, and calls `ReconnectToSessionAsync` only when the saved party ID is still an active membership. The reconnect call uses the saved session type, preserving the existing membership and player properties.

The lobby also exposes **RECONNECT SAVED PARTY** as a manual retry. A transient request failure keeps the saved reference so the player can retry. If the service no longer lists the saved session as a membership, RECON clears the stale local reference and asks the player to obtain a fresh invite code. It does not automatically join by ID or create a replacement party; this avoids bypassing a host removal and avoids duplicate party creation. The create-party and join-by-code actions are also blocked while a saved membership remains unresolved, until recovery confirms that the old membership is gone or the player explicitly leaves. Explicitly leaving or being removed from the session clears the saved reference.

The reconnect path restores the member roster, host-controlled settings, match assignment, join code, and the player's placement-consent state from their own private placement property. Existing ready and post-match-return properties are preserved by the SDK reconnect flow. The player can still withdraw placement consent through the existing lobby control.

PlayerPrefs is local-device recovery metadata, not an authoritative identity or entitlement store. It is namespaced by authenticated player ID, but clearing app data or changing devices loses the mapping; in that case the player must use a current party invite code. A future cross-device recovery feature should use a trusted account-linked Cloud Save record and still validate membership with Multiplayer Services.

### Recovery test plan

1. Create a party, confirm the session ID/type are stored, then force-close the app.
2. Relaunch while still a member; confirm the bridge reconnects to the same session ID and does not create a new session.
3. Repeat after disabling and restoring network access; retry manually if the first request fails.
4. Leave the party from another client or have the host remove this player; relaunch and confirm the stale local reference is cleared and no automatic rejoin occurs.
5. Change accounts on the same device and confirm one account cannot restore the other account's party.
6. Confirm ready state, operator selection, return marker, host identity, and placement-consent property are read correctly after reconnect.
7. Test the flow on Android with process death and app-data clearing.

The implementation is based on the Unity Multiplayer Services SDK reconnect contract: persist the session ID-to-type mapping, retrieve joined session IDs, and reconnect with `ReconnectSessionOptions`. It has not yet been compiled or exercised in the Unity Editor or on Android.


### Same-process network recovery

When the app remains open and connectivity returns, the bridge calls `ISession.ReconnectAsync()` on the existing session handle. A transition from `NotReachable` to a reachable network and returning to the foreground both trigger this path. The automatic attempt is throttled to avoid duplicate calls when Android emits both focus and pause callbacks. The lobby's reconnect control also works while a party is already open, allowing a manual retry.

If the reconnect request fails, the bridge checks the authenticated player's joined-session list. It only discards the local session reference when the service confirms that membership no longer exists; if the membership query itself fails, the reference is retained for another retry. This is session-layer recovery only. It does not restore a dropped Netcode gameplay connection or rejoin an active match server; gameplay reconnection remains a separate recovery flow.

## Party matchmaking phase synchronization

The party host publishes the member-visible session property `recon_match_phase` with the values `idle`, `searching`, `assigned`, `reconciling`, or `returning`. Every connected party member refreshes the local lobby model when that session property changes. This keeps non-host clients from remaining in the local `InParty` state while the host is searching, and ensures an assignment moves each member through `MatchFound` and `Connecting`.

This property is a **coordination/display hint only**. The party host is a client and is not a trusted matchmaking authority. Cloud Code validates the authenticated party membership and Matchmaker ticket; each client verifies the assignment through Cloud Code before requesting its own admission credential; the dedicated server remains authoritative for admission, match phase, player state, combat, and results. Do not use `recon_match_phase` for access control, anti-cheat, match completion, or deciding whether a player is alive.

The first Edgegap server generation is explicitly set to generation `1` when the bridge reconstructs the party assignment. Replacement generations are obtained from the authenticated recovery-assignment service, not inferred from the party session. A host crash during ticket creation can leave the party phase at `reconciling`; do not clear that state or start a duplicate ticket until the backend reservation has been reconciled.

### Synchronization test plan

1. Start a party with one host and at least one non-host client; verify both show `InParty`.
2. Have the host start matchmaking; verify all clients show `Searching` after the session property update.
3. Force a test assignment; verify all clients transition to `MatchFound` then `Connecting`, and each independently verifies the assignment and obtains its own admission credential.
4. Verify the first server assignment uses generation 1; simulate a replacement and confirm the recovery service supplies the newer generation.
5. Cancel search as host; verify all party members return to `InParty`/idle.
6. Interrupt the host during ticket creation; verify the phase remains `reconciling` and clients do not create a second ticket.
7. Confirm changing the session phase never changes dedicated-server gameplay state or bypasses Cloud Code/server validation.

This source change has static CI coverage only. It has not yet been compiled in Unity or tested with multiple live clients.
