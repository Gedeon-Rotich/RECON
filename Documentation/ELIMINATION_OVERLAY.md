# RECON Elimination Overlay

## Included

The generated mobile HUD now includes a full-screen elimination overlay for the locally controlled player.

- Displays **YOU ARE ELIMINATED**.
- Shows the killer's display name when the elimination has an attributed player attacker.
- Shows **ZONE / ENVIRONMENT** when no attacker was supplied.
- Hides again when the local player's health becomes positive after a permitted respawn.
- Attempts to locate the local player through the first active PlayerMotor if no reference is assigned.

## Generate or refresh

Open a gameplay scene and choose **RECON → UI → Create Mobile HUD**. This regenerates the HUD prefab with the elimination overlay included.

## Current limitations

- This is a local MonoBehaviour prototype UI, not a server-authoritative replicated elimination screen.
- It does not yet provide a spectator camera, spectate-player cycling, damage-received statistics, or a return-to-lobby action.
- In Battle Royale, the player remains eliminated; in Team Deathmatch, the overlay hides when the player respawns.
- The displayed killer name currently comes from the killer GameObject name. A player profile/name system should replace this.
- The script has not been compiled or tested in Unity Editor or on Android.
