# RECON client placement-hint collection

## Current implementation

`Assets/Scripts/RECON/Networking/RECONPlacementHintProvider.cs` provides the client-side collection primitive for the optional Matchmaker placement hint. The party bridge now calls it only after the player presses the explicit **Allow Server Placement** control in the online lobby.

- The caller must pass `playerConsented: true`; otherwise collection is refused.
- The configured endpoint must be HTTPS and operated by RECON.
- The endpoint returns a plain-text dotted-decimal IPv4 address.
- The client validates syntax and rejects private/reserved ranges.
- The returned string is intended for the current player's Lobby player-data property named `recon_placement_ip`.

## Lobby integration now committed

- The runtime lobby displays a plain-language disclosure and an explicit **Allow Server Placement** / **Withdraw Placement Consent** control.
- The bridge obtains the hint only after opt-in and writes it to the authenticated local player's own `recon_placement_ip` player property.
- The IP property uses `VisibilityOptions.Private` so it is not displayed to other party members; Cloud Code service access to this visibility level must be confirmed in the linked Unity environment before production enablement.
- Withdrawing consent clears the local player's property and resets that player's ready state. The same property is cleared when a player creates/joins a fresh app session or leaves, so old consent is not silently reused.
- Consent is session-scoped in the client; it is not persisted across app restarts. Each party member must opt in on their own device.

## Required remaining integration

1. Confirm through a two-client Unity test that Cloud Code's Lobby service response can read the private `recon_placement_ip` property. If private player data is not returned to the Cloud Code service integration, use a server-mediated consented write with equivalent privacy rather than changing visibility to squad-visible.
2. Confirm that the configured RECON HTTPS endpoint returns the correct public IPv4 address on Android/mobile networks.
3. Confirm property clearing and readiness reset when consent is withdrawn, including a network failure during the save.
4. Add a user-facing privacy policy and retention schedule before release.
5. Keep matchmaking blocked unless every member has supplied a valid hint; the trusted Cloud Code script already validates every member and fails closed when any hint is missing.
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
