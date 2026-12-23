# RECON Navigation HUD

## Minimap

The mobile HUD generator adds a minimap window in the top-right corner.

- Shows the player's location relative to configurable world-map bounds.
- Shows a directional player marker.
- Supports an optional map texture.
- Displays a simple grid placeholder until a real level map texture is assigned.
- Defaults to a north-up map. The optional `rotateMapWithPlayer` setting can be enabled in the Inspector.

### Configure the actual map

1. Import the level's top-down map image into Unity as a Texture.
2. Select the `RECON_MobileHUD` instance in the scene.
3. Expand its `RECONNavigationHUD` component.
4. Assign the texture to **Map Texture**.
5. Set **Map World Center** to the X/Z centre of the map in world coordinates.
6. Set **Map World Size** to the full width of the square world area represented by the texture.
7. Ensure the texture orientation matches Unity's X/Z world axes.

The player marker uses the main camera's heading when a main camera exists, otherwise it uses the player transform. The minimap position uses the player transform.

## Bearing compass

A compass strip is displayed at the very top-centre of the screen. It shows the current heading as a three-digit bearing from `000°` to `359°`, alongside the nearest 8-point cardinal direction (N, NE, E, SE, S, SW, W, NW).

The heading is read from the main camera when available, falling back to the player transform. Bearings are based on Unity's world Y rotation, with north at 0 degrees.

## Generate or refresh

Open a gameplay scene and choose **RECON → UI → Create Mobile HUD**. This recreates the mobile HUD prefab and adds it to the active scene with the information HUD, minimap and compass.

## Limitations and validation

- The repository does not yet contain a finished top-down terrain/map texture. Until one is assigned, the minimap intentionally displays a grid placeholder and the player's position within the configured bounds.
- The map currently shows the static map texture and player position; it does not yet draw roads, buildings, loot, enemies, teammates, the safe-zone boundary or dynamic pings.
- This is local prototype UI. Networked player/map information must later use owner-specific replicated ECS data and server-approved visibility rules.
- These scripts have not yet been compiled or tested in Unity Editor or on an Android device. Verify UI layout, heading direction, texture orientation, and safe-area behavior before release.
