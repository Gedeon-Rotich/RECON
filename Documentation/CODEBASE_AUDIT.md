# RECON Codebase Audit

Audit date: 2026-12-27  
Working branch: `recon-code-completion`  
Protected baseline: `main` (not modified)

## Repository inventory

The working branch contains 153 tracked files, including 97 C# files, one Cloud Code JavaScript script, the .NET recovery/matchmaking coordinator, SQL schema, Unity package manifest, project version, editor builders and documentation.

Unity project baseline:
- Editor: Unity 6000.7.0f1.
- Netcode package: `com.unity.netcode` 7.1.0.
- Cloud Code package: `com.unity.services.cloudcode` 2.10.4.
- Multiplayer Services SDK: `com.unity.services.multiplayer` 2.4.0.
- UGUI: `com.unity.ugui` 2.0.0.

## Audit method and limits

- Enumerated the complete Git tree on `recon-code-completion`.
- Ran source-level delimiter and unfinished-marker checks across the C# gameplay, ECS, editor and backend files.
- Reviewed cross-file ECS component/system usage, lobby-to-Cloud-Code request/response contracts, coordinator reservation transitions, SQL constraints, package configuration and CI configuration.
- Checked the backend workflow status separately from Unity compilation.
- This is a source review, not a Unity Editor compile, Entities baking run, Android build, multiplayer simulation, Cloud Code deployment or live Matchmaker test. Unity-only compile/runtime faults may still remain.

## Definite faulty writes found and corrected

1. **ECS weapon configuration was missing fields.** `RECONServerWeaponSystem`, weapon profiles and the authoring baker used `SpreadDegrees`, `AimSpreadMultiplier`, `RecoilPerShot` and `RecoilRecoveryPerSecond`, but `RECONWeaponConfig` did not declare them. Added all four fields to `RECONPlayerComponents.cs`.
2. **Cloud Code Secret Manager values were read incorrectly.** Unity's JavaScript Secret Manager returns a Secret object; its value is in `.value`. The matchmaking helper incorrectly treated the returned objects as strings. Updated it to read `.value` before validating the HTTPS URL and bearer token.
3. **Cloud Code depended on Node's `crypto` module.** The Cloud Code script runtime's documented supported libraries do not include Node built-ins as a guaranteed dependency. Removed the import. Cloud Code now sends a bounded canonical roster string, and the trusted .NET coordinator computes the SHA-256 fingerprint itself.
4. **Reservation API documentation was stale.** Updated the request contract to document `rosterCanonical`, coordinator-side hashing, the read-only status route and safe release behavior.

## Static review observations

- The source delimiter scan did not report unmatched braces/brackets in the inspected C# batches.
- No `TODO`, `FIXME` or `NotImplementedException` markers were found in those batches.
- Unity event entrypoints use several `async void` handlers. These are conventional for Unity callbacks, but must be exercised in Editor tests to catch any unhandled asynchronous exceptions.
- A few `.Result` reads occur only after the corresponding task is checked as completed; these still require runtime validation.
- The MonoBehaviour gameplay prototype remains local/client-side and is not authoritative multiplayer code. Competitive gameplay must use the ECS server systems.

## Matchmaking reservation flow

- Cloud Code validates the authenticated party host, actual Lobby session, party roster, readiness and queue settings.
- The coordinator owns the SHA-256 roster fingerprint and PostgreSQL reservation transitions.
- `reserved -> creating -> created` is the only successful creation path.
- Ambiguous Matchmaker outcomes remain `uncertain` and fenced; they are not automatically expired.
- Status reads are read-only.
- Cancellation deletes the exact Matchmaker ticket before releasing a `created` reservation.
- A separate operator-only bearer token protects pending-reservation inspection and manual reconciliation; the Cloud Code token cannot call these routes.
- Reconciliation requires authoritative Matchmaker verification, an operator identity and evidence reference. It never guesses that a missing ticket ID means no ticket was created.
- Ticket-found resolves to `created` with the exact ticket ID; after verified deletion, the ordinary release route can safely release it. No-ticket-confirmed resolves to `released` only after an operator has verified absence.
- Each resolution is recorded in `recon_matchmaking_reconciliation_audit` in the same transaction as the state change.
- The audit table has a database trigger blocking ordinary UPDATE/DELETE, and a unique ticket index prevents the same Matchmaker ticket being attached to multiple reservations.
- Existing coordinator databases must apply `Backend/RECONRecoveryCoordinator/migrations/002_matchmaking_reconciliation.sql`; updating the schema file alone does not migrate an existing persistent PostgreSQL volume.
- Cloud Save is only a compatibility mirror, not the authoritative reservation store.

Deployment requirements still outstanding:
- Configure `RECON_MATCHMAKING_API_URL` and `RECON_MATCHMAKING_API_TOKEN` in Unity Secret Manager and grant the Cloud Code script access.
- Deploy the Cloud Code JavaScript script and verify its runtime dependencies and service integrations.
- Configure the Matchmaker queue and Edgegap allocator/hosting deployment.
- Operator-only reconciliation routes now list pending `creating`/`uncertain` reservations and resolve them only with an explicit ticket-found or no-ticket-confirmed decision. Each resolution is transactionally written to an audit table with operator ID and evidence reference.

## CI and verification status

- The .NET coordinator has a GitHub Actions workflow that restores, builds and runs unit/PostgreSQL integration tests.
- A separate Node.js 22 workflow runs `node --check` on the Cloud Code script and validates its exported parameters, start/status/cancel actions, reservation coordinator actions, Unity client action payloads and required package-manifest entries.
- The first Cloud Code CI run passed JavaScript syntax validation but failed on an incorrectly escaped assertion in the new validator. The assertion was corrected; Cloud Code validation run 4 then passed both syntax and static contract checks.
- The earlier coordinator workflow (run 36, commit `9e1caa9`) completed successfully. The new reconciliation endpoint and tests compiled successfully in coordinator run 49. Its first PostgreSQL test attempt exposed a test-cleanup issue caused by the intentionally immutable audit trigger. The cleanup was corrected to temporarily drop and restore the trigger; coordinator run 53 then passed restore, build and all unit/PostgreSQL integration tests.
- The .NET workflow does not compile Unity C# assemblies or run Unity Editor tests. The Cloud Code workflow is a syntax/static-contract check only; it does not execute Unity Cloud Code service SDKs or deploy the script.
- No live Edgegap allocation, real Matchmaker ticket, Cloud Code deployment, Unity compile, Entities baking, Android build or device test has been performed.

## Next verification steps

1. Keep the latest .NET coordinator CI result (run 36) as the current backend verification baseline.
2. Confirm the corrected Cloud Code syntax/client-contract CI run and keep the request schema synchronized with the Unity client.
3. Deploy the reconciliation schema migration to existing coordinator databases, provision a separate operator-only `RECON_MATCHMAKING_RECONCILIATION_TOKEN`, and verify the pending-list/resolve endpoints in a staging environment.
4. Open the project in the pinned Unity Editor, restore packages, compile, bake the ECS SubScene and resolve all compiler/baking errors.
5. Run dedicated-server/client tests for admission, movement, weapons, damage, loot, safe zone, reconnect and 100-player load.
6. Run Android build and device tests, then deploy/test Cloud Code, Matchmaker and Edgegap in a non-production environment.

## Preservation policy

- All work stays on `recon-code-completion`; never modify `main`.
- Preserve the MonoBehaviour prototype while the ECS implementation is assembled and verified.
- Do not describe a feature as playable or production-ready until it compiles and passes its relevant tests.
