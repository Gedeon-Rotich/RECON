# RECON post-match return to party

## Flow

The ECS results overlay's **CONTINUE** action now requests a coordinated local return:

1. `RECONMatchmakingClient.PrepareForPartyReturn()` cancels any recovery polling and clears local match-assignment state so a completed match cannot trigger an automatic reconnect.
2. `RECONMatchConnectionManager.DisconnectFromMatch()` requests a local Netcode disconnect and clears the one-use admission credential.
3. `RECONLobbyManager.ReturnToParty()` moves the local lobby model back to `InParty` and resets local ready flags. It does not leave the online session.
4. `RECONMultiplayerServicesBridge.MarkLocalPostMatchReturnedAsync()` publishes member-visible `recon_returned=true` and `recon_ready=false` for the authenticated local player.
5. The party host watches player-property and membership changes. It clears `recon_match_id`, `recon_server_ip`, and `recon_server_port` only after every current party member has published their return marker.
6. A player's results overlay closes after that player's local return marker has been saved. The party session itself remains alive.

When a player readies up for the next match, their own `recon_returned` property is reset to false. This prevents a previous match's return marker from satisfying the next match's all-members-returned check.

## Scene setup

1. Add `RECONPostMatchReturnCoordinator` to an active GameObject in the match scene.
2. Assign the `RECONECSMatchResultsHUD`, `RECONMatchConnectionManager`, `RECONMatchmakingClient`, `RECONLobbyManager`, `RECONMultiplayerServicesBridge`, and `RECONLobbyHUD` references. The coordinator attempts scene lookup if a field is left blank, but explicit Inspector references are preferred.
3. On successful return, the coordinator enables and refreshes the lobby HUD. If the match and lobby use separate scenes, subscribe to `OnReturnToPartyPrepared` and perform the project's chosen scene transition while keeping the party bridge alive.
3. Keep the Multiplayer Services bridge and party session alive across match/lobby navigation. Do not destroy the bridge when the match scene is unloaded.
4. Subscribe to `OnReturnToPartyPrepared` if the project uses a separate lobby scene. The event is raised after the local party return has been recorded; the scene/navigation owner can then show the lobby. Scene loading is deliberately not hard-coded because the project does not yet define a canonical lobby scene name or navigation service.
5. Subscribe to `OnReturnFailed` to show a retryable error while leaving the results panel visible.

## Coordination and safety

- Each player disconnects their own Netcode client; no client can stop or shut down the dedicated server.
- The party is not destroyed or recreated.
- A non-host cannot clear shared assignment properties. It only publishes its own return marker.
- The host clears the shared assignment after all current session members have returned. If a member leaves while the host is waiting, the host rechecks the remaining roster.
- Returning from the results screen does not cancel a completed Matchmaker ticket or change the server-authoritative match result.
- The server's existing 20-second results grace and coordinator-driven Edgegap cleanup remain unchanged.
- The lobby model can return from `InMatch`, `LoadingMatch`, `Connecting`, `MatchFound`, and retry states so it is not dependent on a scene callback having advanced every local enum.

## Verification status and limitations

These changes are source-level integration only. They have not been compiled in Unity, exercised against the Multiplayer Services SDK, tested with multiple real party members, or validated in an Android build. Confirm the SDK's event delivery and property visibility in a test environment before production use.

The return coordinator updates the lobby model and raises a navigation event; it does not load a scene itself. The next integration step is to connect that event to the project's final lobby scene/navigation flow and test cases for host-first, member-first, disconnect/rejoin, and a member leaving before everyone returns.
