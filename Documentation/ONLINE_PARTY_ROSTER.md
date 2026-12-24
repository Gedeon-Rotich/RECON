# RECON Online Party Roster

Status: Session membership and member-visible display names are wired into the lobby. Unity compilation and two-client runtime validation are pending.

## Data flow

1. A player creates or joins a session with type `recon-party`.
2. Session options enable player-name synchronization with member visibility.
3. The bridge subscribes to `PlayerJoined`, `PlayerHasLeft`, `PlayerPropertiesChanged`, and `RemovedFromSession`.
4. On a membership/property event, the bridge reads the current `ISession.Players` snapshot. It does not infer the roster from event ordering.
5. Each member is represented by the authenticated Unity player ID and synchronized display name. If a name is unavailable, a shortened ID fallback is shown.
6. The bridge publishes the roster, current session host ID, authenticated local player ID, and session ID.
7. `RECONLobbyManager.ApplyOnlinePartyRoster` replaces the local prototype roster, assigns squad slots, and marks the current service session host.
8. Leaving or being removed from the online session clears the online roster and returns the lobby model to its main-menu state.

## What is authoritative

- Membership and player IDs: Unity Multiplayer Services session state.
- Current session host: Unity Multiplayer Services session host field.
- Display name: member-visible player-name property; a fallback is used if unavailable.

## What is not synchronized yet

- Ready/unready status.
- Operator selection and unlock validation.
- Game mode and squad size.
- Party leader permissions and kicks.
- Matchmaking requests and dedicated-server allocation.
- Gameplay state or Netcode for Entities connections.

The HUD explicitly labels these remaining controls as local prototype features. Do not treat the current ready button as an online ready check.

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
