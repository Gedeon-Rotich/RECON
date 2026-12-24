# RECON Unity Multiplayer Services Setup

Status: First online-services integration committed; Unity Dashboard linking and Editor/device validation pending.

## Package

The project manifest now includes:

- `com.unity.services.multiplayer` 2.4.0
- `com.unity.netcode` 7.1.0
- `com.unity.ugui` 2.0.0

The Multiplayer Services SDK provides the unified Sessions API used for party membership and later matchmaking/network setup.

## Link the Unity project

1. Open the repository in the pinned Unity Editor.
2. Open **Edit → Project Settings → Services** (menu wording can vary slightly by Editor patch).
3. Sign in to the Unity account that owns the RECON project.
4. Link this local project to a Unity Dashboard project, or create a new Dashboard project for RECON.
5. Confirm the project is linked before entering Play Mode.
6. Allow Package Manager to resolve the new Multiplayer Services package.

Do not commit account credentials, service-account keys, access tokens, or private secrets into GitHub.

## What the code now does

The generated lobby manager GameObject receives `RECONMultiplayerServicesBridge`. On startup, it:

1. Initializes Unity Gaming Services.
2. Signs the player in anonymously if they are not already signed in.
3. Exposes methods to create a party session, join by join code, and leave the session.
4. Publishes the service-generated join code through an event and a property.

The party session uses the `recon-party` session type and a maximum of four players. It deliberately does **not** start Relay, direct networking, or a client-hosted gameplay network. This is a pre-match party container. Matchmaking and dedicated-server allocation will be implemented separately.

## Current integration boundary

The lobby HUD now exposes **Create Online Party**, **Join by Code**, **Copy Invite Code**, and **Leave Online Party** controls. It displays the service status and the current invite code. These controls call `RECONMultiplayerServicesBridge` directly.

The bridge now listens for Unity session player-join, player-left, and player-property-change events. It reads the session's current `Players` collection, obtains member-visible display names, and publishes a fresh roster snapshot to `RECONLobbyManager`. The lobby uses the session host ID to mark the current session leader. The roster is refreshed from the service's current session snapshot rather than trusting client-entered player IDs.

**Now synchronized in the party session:** each player writes their own member-visible `recon_ready` player property; the bridge reads it from every member and refreshes the roster. The session host writes member-visible `recon_game_mode` and `recon_squad_size` session properties. Only the actual SDK session host can save those settings, and the HUD refreshes all clients when session properties change. Battle Royale supports Solo/Duo/Squad; Team Deathmatch forces Squad (4). The host cannot select a squad size smaller than the current party.

**Still prototype-only:** server-side operator unlock validation, matchmaking requests, and match allocation. The party's Find Match button must not submit one independent matchmaking request per client. See [MATCHMAKING_ARCHITECTURE.md](MATCHMAKING_ARCHITECTURE.md) for the 100-player queue design and the required trusted backend flow. The current party session is retained while the group ticket is created; Unity's Sessions matchmaking convenience flow is not used as a substitute for a multi-player party ticket. Operator selections are synchronized as member-visible player properties for lobby display; they are not trusted as proof that an operator is unlocked. Ready status and queue settings are lobby coordination data, not proof of player eligibility or gameplay authority. The dedicated match server must independently validate the party and own all match decisions.

Anonymous sign-in is suitable for development and testing. Before release, add an account-linking strategy so players can recover their identity across reinstalls and devices. Never treat a client-reported display name, operator unlock, ready state, or match result as authoritative.

## Cost and architecture notes

A session is a coordination layer, not a gameplay replication system. Netcode for Entities will carry authoritative gameplay state, while a dedicated server should own match simulation and validation for RECON's 100-player target. Avoid using a player-hosted Relay session as the production 100-player match authority.

Unity Gaming Services usage can incur costs depending on services and volume. Review the current Dashboard pricing and usage before enabling public matchmaking or large-scale tests.

## Validation checklist

- [ ] Unity Editor resolves Multiplayer Services SDK 2.4.0 without package conflicts.
- [ ] Project is linked to the correct Unity Dashboard project.
- [ ] Anonymous authentication succeeds in Editor.
- [ ] Party session creation returns a join code.
- [ ] A second test client joins using that code.
- [ ] A client can leave the party session.
- [ ] Android build authenticates and performs the same flow.
- [ ] No gameplay Netcode connection is started by the party-session flow.

No Unity Editor compile, Dashboard setup, live session test, or Android test has been completed by this repository change.

## Lobby UI online controls

The runtime lobby HUD discovers `RECONMultiplayerServicesBridge` in the scene and subscribes to its status and join-code events. Use the generated lobby scene/prefab created through **RECON → Lobby → Create Lobby UI**. If the bridge is missing, rerun the builder so it can attach the component to the lobby manager.

- **Create Online Party** creates a service session with the configured maximum party size (currently capped at four).
- **Join by Code** uses the entered service-generated code.
- **Copy Invite Code** copies the current code through Unity's system clipboard API. Clipboard behavior must be verified on Android.
- **Leave Online Party** leaves the current service session.

These buttons do not start gameplay networking. The online session roster, ready status, and host-controlled game mode/squad size are synchronized separately through the session properties. Test with two separate authenticated clients after linking the project to Unity Dashboard.


## Online party roster synchronization

The bridge subscribes to `ISession.PlayerJoined`, `PlayerHasLeft`, `PlayerPropertiesChanged`, and `RemovedFromSession`. On a membership or player-property update, it rebuilds the roster from `ISession.Players` and publishes the session host ID and authenticated local player ID. Player names use Unity's session player-name integration with member visibility; if a name is unavailable, the UI displays a shortened player-ID fallback.

The local lobby manager replaces its displayed party roster with this authenticated session snapshot. Leaving or being removed from the session clears the online roster. This is party membership synchronization only; it does not create a Netcode for Entities gameplay connection.

See [ONLINE_PARTY_ROSTER.md](ONLINE_PARTY_ROSTER.md) for implementation notes and validation steps.


## Online ready check and queue settings

- The Ready button writes `recon_ready` on the authenticated current player using member visibility, then saves the current player's data. A client cannot write another member's ready property.
- The operator picker writes `recon_operator` on the authenticated current player. Changing operator also resets `recon_ready` to false, so the player must ready up again.
- The bridge reads the ready flag from each session member and rebuilds the lobby roster when player properties change.
- The session host writes `recon_game_mode` and `recon_squad_size` as member-visible session properties through `AsHost()` and `SavePropertiesAsync()`. The SDK enforces host-only session writes; local UI checks are only a usability layer.
- Session property-change and host-change events refresh the displayed queue settings and leader marker.
- Values are stored as strings: game mode `0` = Battle Royale, `1` = Team Deathmatch; squad size `1`, `2`, or `4`. Team Deathmatch forces squad size `4`.
- A host change is reflected by the session. The new host receives the same permission to change settings; no client-side hardcoded leader ID is trusted.
- The Find Match action remains a local prototype event. It does not yet create a Matchmaker ticket or allocate a dedicated server.

Unity's session data permissions and APIs are documented in [Manage properties as a host](https://docs.unity.com/en-us/mps-sdk/session-op-host), [Update player data](https://docs.unity.com/en-us/mps-sdk/update-player-data), and [Session events](https://docs.unity.com/en-us/mps-sdk/session-events).


Operator values currently use the configured operator array index. All clients need the same operator catalog ordering for names to match. Before release, replace array indices with stable operator IDs and validate unlock entitlements on the dedicated server.


## Matchmaking implementation boundary

The repository now defines the proposed Battle Royale queue as `recon-br-100`, with a maximum of four players per ticket and up to 100 players in a match. This is a design contract only: the queue is not deployed, no ticket endpoint is connected, and no dedicated hosting provider has been selected. A trusted backend must validate the party session and create one Matchmaker ticket containing all ready party members. Do not enable the Find Match button as a live queue until that backend and hosting allocation flow are deployed.
