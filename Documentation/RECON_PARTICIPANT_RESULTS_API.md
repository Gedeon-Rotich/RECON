# RECON Durable Participant Results API

## Server submission

Before reporting match completion, the current dedicated-server generation should submit one JSON batch:

`POST /v1/matches/{matchId}/participants?environmentId={environmentId}`

Headers:
- `Authorization: Bearer <RECON_SERVER_API_TOKEN>`
- `X-RECON-Server-Instance: <current instance ID>`
- `X-RECON-Server-Generation: <current generation>`
- `Content-Type: application/json`

Body fields:
- `matchId`, `environmentId`, `serverInstanceId`, `serverGeneration`
- `matchSequence`, nullable `winnerUnityPlayerId`, `alivePlayers`, `participantsAtStart`
- `sentAtUnixSeconds`
- `participants`: one row per trusted admission-roster identity, containing `playerId`, `squadId`, `networkId`, `kills`, `damageDealt`, `damageReceived`, `eliminationSequence`, `wasEliminated`, `wasConnected`, `isWinner`, and `placement`.

The API requires the number of rows to equal participantsAtStart, rejects duplicate player IDs and duplicate nonzero network IDs, checks that the winner flag maps to winnerUnityPlayerId, and bounds every numeric statistic. Because the coordinator now rejects legacy zero-placement participant batches, deploy this coordinator change and the updated dedicated-server build together during a maintenance window with no active matches. Older servers will otherwise fail the participant submission gate and the coordinator will not close their match. New batches must include placements from 1 through the number of squads; squad members share one placement, and squad placements must be contiguous and unique. The server assigns a match-wide elimination order (players eliminated in the same simulation tick share an order). It accepts only the current active server generation. The batch and all participant rows are committed in one database transaction. A SHA-256 canonical payload hash allows exact retries and rejects changed duplicate submissions.

## Player match history

`GET /v1/players/{playerId}/matches?limit=20&offset=0`

This route requires the recovery lookup service token. Cloud Code must authenticate the requesting Unity player and only query that caller's own player ID. The token must never be shipped in the Android client. History includes completed matches only and returns the player's squad, combat statistics, elimination data, winner flag, placement field, match sequence and aggregate survivor counts.

## Unity client access

`Assets/Scripts/RECON/RECONMatchHistoryClient.cs` calls the `GetMyMatchHistory` Cloud Code module endpoint without sending a player ID. It checks the returned identity against the locally authenticated Unity Player ID and exposes `OnHistoryLoaded` / `OnHistoryError` events for the lobby or profile UI. It currently retrieves the 20 most recent completed matches; a dedicated history screen and pagination remain separate UI work.

## Player profile and match-history UI

`Assets/Scripts/RECON/RECONPlayerProfileHUD.cs` is a runtime-built scrollable profile panel opened from the lobby. It displays completed match count, wins, win rate, total kills, eliminations, damage dealt, and per-match date, outcome, kills, damage, squad and survivor totals. It labels placement as not yet calculated while the stored value remains zero. The HUD creates/uses the authenticated `RECONMatchHistoryClient` component; a deployed Cloud Code module and signed-in player session are required for live data.

## Current integration boundary

The dedicated-server publisher now serializes the server-captured `RECONMatchParticipantResult` buffer and submits it before calling the match-completion endpoint. It retries the exact participant batch idempotently if completion reporting must be retried. A started match will not be closed if the captured participant count does not equal the match-start roster count. The Cloud Code authenticated history wrapper remains to be wired and deployed. Placement is calculated by the server. The match-wide elimination order is stored in the existing eliminationSequence result field; the per-life elimination counter remains internal. Redeployed players who are eliminated again receive a fresh order. Squads share the best placement achieved by any squad member. At match timeout, surviving squads are ordered by kills, damage dealt, damage received, then authenticated Player ID. This is a deterministic tie-break policy, not an MMR rating.
