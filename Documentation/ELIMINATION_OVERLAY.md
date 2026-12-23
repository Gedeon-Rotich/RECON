# RECON Elimination Overlay

## Included

The generated mobile HUD includes a full-screen elimination overlay for the locally controlled player.

- Displays **YOU ARE ELIMINATED**.
- Shows the killer's display name when the elimination has an attributed player attacker.
- Shows **ZONE / ENVIRONMENT** when no attacker was supplied.
- Displays total damage received during the life that ended in elimination (armour damage plus health damage).
- Provides a **SPECTATE NEXT** button that cycles through other active PlayerHealth objects in the local scene.
- Uses the existing prototype camera controller to follow the selected surviving player.
- Hides after a permitted respawn and restores the camera to the local player.

## Generate or refresh

Open a gameplay scene and choose **RECON → UI → Create Mobile HUD**. This regenerates the HUD prefab with the elimination overlay included.

## Current limitations

- Damage tracking and spectating are local MonoBehaviour prototype behavior, not replicated multiplayer systems.
- The spectator list is currently discovered from active PlayerHealth components in the local scene. In multiplayer, the server must provide an authoritative list of eligible living players and prevent spectating hidden or unauthorized targets.
- Spectating requires the local player prefab to have a CameraPerspectiveController on its camera.
- The spectator camera follows the target using the prototype third-person or first-person camera settings; there is no separate cinematic death camera yet.
- The overlay does not yet show a detailed damage breakdown by weapon or attacker.
- The displayed killer name currently comes from the killer GameObject name. A player profile/name system should replace this.
- The scripts have not been compiled or tested in Unity Editor or on Android.
