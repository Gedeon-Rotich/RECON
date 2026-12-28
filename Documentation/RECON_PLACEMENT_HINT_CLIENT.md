# RECON client placement-hint collection

## Current implementation

`Assets/Scripts/RECON/Networking/RECONPlacementHintProvider.cs` provides the client-side collection primitive for the optional Matchmaker placement hint.

- The caller must pass `playerConsented: true`; otherwise collection is refused.
- The configured endpoint must be HTTPS and operated by RECON.
- The endpoint returns a plain-text dotted-decimal IPv4 address.
- The client validates syntax and rejects private/reserved ranges.
- The returned string is intended for the current player's Lobby player-data property named `recon_placement_ip`.

## Required remaining integration

The current class deliberately does not silently choose a third-party IP lookup service, persist consent, or mutate a Unity Multiplayer Services session. The actual lobby/session bridge must:

1. Show a clear explanation that the player's public IP will be shared with Matchmaker/Edgegap solely to help choose server placement.
2. Obtain and retain the player's explicit choice in the game's privacy/consent flow.
3. Call `GetPlacementIPv4Async(true)` only after that choice.
4. Write the returned value to the authenticated local player's own `recon_placement_ip` Lobby player-data property using the existing Multiplayer Services session API.
5. Clear the property if the player withdraws consent, and prevent the party from queueing when a required placement hint is absent.
6. Avoid logging the raw address and apply an appropriate retention/privacy policy.

Do not let the party host submit arbitrary IPs on behalf of other party members. Each member publishes their own hint. The value is still client-controlled and spoofable, even when each client publishes its own value. It is placement-only, never identity, authorization, anti-cheat, or admission proof. The dedicated server continues to validate RECON's signed admission credential and expected roster.

## Endpoint contract

- HTTPS only.
- Returns one public IPv4 address as plain text, for example `198.51.100.10` is a documentation-only example and will correctly be rejected by the validator.
- Do not use the documentation example as a real endpoint response.
- Do not include user IDs, authentication tokens, or other personal data in the endpoint URL.
- Configure the endpoint URL in the component inspector; no default third-party provider is hard-coded.

## Verification boundary

The provider source and static contract guard are committed. It has not been compiled in Unity or exercised against a deployed RECON endpoint. Lobby property publication and the consent UI are not yet connected, so the Edgegap allocator must remain disabled in production until those pieces and end-to-end tests are complete.
