# RECON Account Identity

## Implemented

- Unity Authentication Player ID is the immutable account key.
- Players can check callsign availability and claim one permanent public callsign.
- Cloud Code derives identity from the authenticated `IExecutionContext.PlayerId`; clients cannot choose another account ID.
- The coordinator uses the private `RECON_RECOVERY_LOOKUP_API_TOKEN` for profile reads, availability checks and claims.
- PostgreSQL enforces case-insensitive uniqueness with a unique normalized-name column.
- Callsigns are 3-16 ASCII letters, digits or underscores, begin with a letter or digit, and reject reserved system names.
- The lobby exposes an Account / Callsign panel.

## Deployment

1. Back up the existing PostgreSQL database.
2. Apply `Backend/RECONRecoveryCoordinator/migrations/007_player_profiles.sql` after migration 006.
3. Deploy the updated recovery coordinator.
4. Deploy the `RECONPlayerProfileModule` Cloud Code C# module in the same Unity project/environment.
5. Ensure the module can read `RECON_CHECKPOINT_API_URL` and `RECON_RECOVERY_LOOKUP_API_TOKEN` from Unity Secret Manager. Never put these in the game client.
6. Build the Unity project and test profile creation with two authenticated accounts attempting the same callsign, including case-only variants.

## Not included

No XP, levels, premium currency, cosmetics, avatar inventory, season rewards, rename service, moderation queue or account recovery workflow is granted by this profile table. Those require separate authoritative systems and abuse controls.
