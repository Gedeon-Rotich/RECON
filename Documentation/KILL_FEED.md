# RECON Kill Feed

## Included

The generated mobile HUD now includes a compact kill feed panel below the health and armour display.

- Shows the latest three eliminations by default.
- Displays attacker and eliminated player names for direct player eliminations.
- Displays `ZONE / ENVIRONMENT` when no player attacker is supplied (for example, safe-zone damage).
- Tracks a local kill count when the killer matches the configured local player.
- The local player reference can be assigned on the `RECONKillFeedHUD` component. If left empty, it attempts to find the first active `PlayerMotor`.

## Damage attribution

`PlayerHealth.TakeDamage(float)` remains available for environmental or unattributed damage. A second overload accepts an attacker GameObject. The prototype `WeaponController` passes its firing player's root object when it applies a hit.

When health reaches zero, `PlayerHealth` publishes a local static elimination event containing the victim and attacker. The kill feed subscribes to that event. Non-lethal damage does not create a feed entry and does not reveal either player's identity; identity appears only in the elimination message.

## Generate or refresh

Open a gameplay scene and choose **RECON → UI → Create Mobile HUD**. This regenerates the HUD prefab with the information HUD, minimap, bearing compass and kill feed.

## Important prototype limitations

- These are local MonoBehaviour events. They are not a secure or authoritative multiplayer kill feed.
- In the Netcode for Entities implementation, the server must validate the attacker, apply damage, decide the elimination and publish a replicated kill event. Clients must not award kills based on locally reported hits.
- Environmental deaths have no attacker and are shown as `ZONE / ENVIRONMENT`; this currently groups all unattributed damage sources together.
- Kill counts are maintained by this HUD instance and reset when the HUD is recreated. Persistent match statistics and post-match summaries are not implemented yet.
- The HUD currently uses GameObject names as display names. A player profile/name system can replace this later.
- The scripts have not yet been compiled or tested in Unity Editor or on Android.
