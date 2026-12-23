# RECON Post-Match Results

## Included

The generated mobile HUD now includes a post-match results overlay. It appears when MatchManager raises OnMatchCompleted.

The panel displays:
- Victory heading when the local player is the Battle Royale winner.
- Battle Royale winner name when one is recorded.
- Local player's Battle Royale placement when tracked.
- Kill count.
- Damage dealt.
- Damage received.
- Survival time in minutes and seconds.
- A close button to dismiss the results panel.

## Match statistics

PlayerHealth tracks damage dealt, damage received, eliminations (kills), and elapsed survival time. MatchManager resets and starts these statistics when a match starts.

BattleRoyaleController records a player's placement when they are eliminated and assigns first place to the final winner.

## Generate or refresh

Open a gameplay scene and choose **RECON → UI → Create Mobile HUD**. This regenerates Assets/Prefabs/RECON_MobileHUD.prefab and adds the results HUD to the active scene.

## Current limitations

- This is local MonoBehaviour prototype functionality. A production 100-player match must calculate and replicate stats and placements from the authoritative server.
- The current local player is found using the first PlayerMotor in the scene unless a reference is assigned. This must be replaced with network ownership/local-player identification.
- Battle Royale placement is only meaningful for players registered with BattleRoyaleController. If a match ends by timer with multiple survivors, the current prototype reports the local player's tracked placement or first place for a remaining survivor; a full tie-break/ranking rule is not implemented.
- Team Deathmatch team placement and team score summaries are not implemented; the panel marks placement as not applicable.
- Survival time is elapsed match time since MatchManager started the match, not a continuous alive-time total across multiple respawns.
- Statistics have not been compiled or tested in Unity Editor or on Android.
