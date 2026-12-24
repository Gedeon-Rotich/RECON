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

The online session roster is still not mapped into `RECONLobbyManager.PartyMembers`. The four visible squad slots therefore remain the local prototype roster and must not be interpreted as proof that remote members have synchronized. The next networking task is to inspect and implement supported session-member synchronization, then add server-controlled readiness and party leadership rules.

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

These buttons do not create or leave a local `RECONLobbyManager` party, do not synchronize player names/operators/readiness, and do not start gameplay networking. Test with two separate authenticated clients after linking the project to Unity Dashboard.
