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


## Server-owned persistent participant results

The admission singleton also bakes a server-only result summary and participant buffer. At match completion, the server maps the winning Netcode NetworkId back to the trusted roster's authenticated Unity Player ID and captures every roster participant's stable identity, squad, kills, damage dealt/received, elimination sequence, eliminated state, connection state and winner flag. Disconnected participants use their last server-owned recovery snapshot. The capture is idempotent and is not exposed as a Ghost field, so authenticated Unity Player IDs are not broadcast to other players.

The current implementation intentionally leaves placement as zero: deterministic ranking for simultaneous eliminations, timer expiry and special redeployment rules still needs a separate policy. The new buffer is not yet published to the recovery coordinator or persistent account history. Unity compile/baking and live-server validation remain required.
