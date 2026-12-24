# RECON Lobby UI

## Create the lobby interface

1. Open the Unity project and open the scene where the lobby should appear.
2. From the Unity menu choose **RECON → Lobby → Create Lobby UI**.
3. The builder creates `Assets/Prefabs/RECON_LobbyHUD.prefab`, adds a `RECON_LobbyManager` if one is not already present, creates an EventSystem if needed, and places the lobby HUD in the active scene.
4. Configure a `CharacterSelectionManager` in the scene with operator names, unlocked flags, character prefabs, and a preview transform. The lobby HUD discovers it automatically; alternatively assign it through the manager's Inspector field.
5. Press Play. Use **READY UP** to create the local prototype party and ready the local player. The party leader can select game mode and Battle Royale squad size. Operator buttons cycle through unlocked operators with configured prefabs. **FIND MATCH** requests matchmaking only after all party members are ready. **CANCEL SEARCH** returns the local prototype to the party state.

## UI contents

- Party state and member slots, including leader and ready indicators.
- Game mode selector for Battle Royale and Team Deathmatch.
- Battle Royale queue size selector: Solo, Duo, or Squad (4).
- Previous/next operator controls and current operator name.
- Ready/unready, Find Match, and Cancel Search controls.
- Lobby error feedback.

## Current prototype limitations

This UI uses Unity's built-in uGUI controls and the local in-memory `RECONLobbyManager`. It does not create an online party, send invites, discover remote players, or start a real matchmaking request. The party display can show remote entries only when another system adds them to the local prototype manager. Matchmaking events are local events until Multiplayer Services integration is implemented.

The operator preview is local only. Cosmetic controls, persistent profile data, networked character previews, and final art styling are not included yet. The HUD is a functional layout prototype and may need spacing and touch-target adjustments for target Android aspect ratios.

## Verification status

The runtime HUD, Editor builder, and this guide are committed to `recon-code-completion`. They have not been compiled or run in Unity Editor, and have not been tested on Android.
