# ECS Battle Royale Match Lifecycle

## Overview

`RECONServerBattleRoyaleMatchSystem` is the first ECS-native Battle Royale match lifecycle. It runs in the dedicated server simulation and mirrors one authoritative match snapshot onto each connected player Ghost. Clients receive the snapshot through normal Ghost replication and display alive count, warmup, match state, and remaining match time in `RECONGameplayHUD`.

## Match rules

The player Ghost's `RECONPlayerAuthoring` component exposes:

- Maximum players: default 100, clamped to 2–100.
- Minimum players: default 2.
- Warmup: default 30 seconds.
- Match duration: default 900 seconds.

The server lifecycle is:

1. **Waiting** — no player Ghosts have registered.
2. **Warmup** — starts when the first player Ghost exists; countdown runs on server time.
3. **In progress** — starts when warmup expires and at least the configured minimum number of living players are registered, provided the configured player cap is not exceeded.
4. **Completed** — occurs when at most one player remains, or the match timer expires. The remaining player is the winner only when exactly one remains; otherwise winner ID is zero.

A player Ghost joining after the match has started receives the active match snapshot from the server's existing match state. Admission control for late joins and rejection of players beyond the match cap must be enforced by the server-side connection/matchmaking allocation flow; this system currently counts spawned player Ghosts and does not itself reject connections.

## Data replication

`RECONMatchRuntime` is attached to each player Ghost and its state fields are GhostFields:

- lifecycle state
- alive-player count
- warmup and match remaining time
- winner network ID
- match sequence

The server copies the canonical match snapshot to all registered player Ghosts every simulation update. The canonical selection prefers the most advanced match sequence/state so a newly spawned Ghost with default baked values cannot reset an active match.

`RECONClientHudSnapshotSystem` reads the locally owned Ghost and passes a read-only snapshot to the uGUI HUD. The legacy `BattleRoyaleController` and `MatchManager` remain for prototype scenes and have not been removed.

## Setup

1. Open the shared Entities SubScene containing the player Ghost prefab and spawner authoring.
2. Ensure the player Ghost has `RECONPlayerAuthoring`.
3. Configure maximum players, minimum players, warmup duration, and match duration on the authoring component.
4. Ensure the player Ghost is configured as a replicated Ghost with an owner.
5. Keep `RECONGameplayHUD` on the client gameplay Canvas.
6. Build and run a dedicated server and at least two clients.

## Important limitations

- This is Battle Royale lifecycle only; Team Deathmatch scoring and round rules are not implemented here.
- The current match starts after a 30-second warmup once the minimum number of players is present. It does not yet use a Matchmaker "all expected players connected" signal or a ready-up gate.
- The server spawn/connection flow does not yet enforce the 100-player cap or close admission after match start.
- Winner is represented by a transient network connection ID, not a persistent account/player ID.
- Match-wide elimination order and server-calculated squad placements are now captured in the immutable participant results. Players eliminated in the same server tick share an elimination order; redeployed players can receive a later order if eliminated again.
- At match timeout, surviving squads are ranked by kills, damage dealt, damage received, then authenticated Player ID. This is deterministic placement ordering, not an MMR rating.
- A bounded admission-only reconnect lease and server-side recovery snapshot exist separately; full live migration/backfill behavior still requires deployment and runtime testing.
- The old MonoBehaviour match controllers remain in the project for the local prototype and should not be treated as authoritative in an ECS online match.

## Validation checklist

- Confirm C# compilation and Ghost baking in the target Unity Editor.
- Confirm `RECONMatchRuntime` and `RECONMatchConfig` bake onto the player Ghost.
- Connect two clients and verify both show the same warmup, alive count, match state, and timer.
- Eliminate one player and verify both clients observe the reduced alive count.
- Verify the final survivor produces a completed match with the correct winner connection ID.
- Verify zero survivors and timer expiry produce completed state without a false winner.
- Verify a new player Ghost cannot reset an active match snapshot.
- Test disconnects and late join attempts before enabling public matchmaking.

No Unity compilation, Ghost baking, dedicated-server run, or Android device validation has been performed by this source commit.


## Trusted roster readiness barrier

The dedicated server now derives the expected player count from the server-loaded Matchmaker admission buffer. Each player identity owns exactly one trusted roster slot. A slot is reserved to the approved connection entity before approval is accepted, preventing a second connection using the same identity from racing the first connection's spawn. The reservation is released only if that connection disappears or fails to complete spawn within the 15-second approval window. Initial pre-spawn failures are capped at two retries; successful spawn clears the initial-failure counter. Reconnect attempts remain separately bounded and require a server-owned recovery snapshot. Each roster entry receives its Netcode NetworkId only after the connection has passed admission and the player Ghost has spawned. The match snapshot replicates expected and connected player counts plus a roster-ready flag.

The match remains in Waiting until every admitted roster entry has spawned. Only then does the normal warmup begin. If a squad member disconnects during warmup, the warmup countdown is reset and the readiness barrier closes again. A 90-second connection/readiness timeout aborts the match and marks the admission roster status failed instead of starting a partial squad match.

This is a strict all-roster barrier: it does not silently shrink a four-player squad to three. It also does not implement reconnect leases; an admission credential is one-use, and a disconnected member cannot rejoin this allocation. During an active match, Netcode despawning removes disconnected player Ghosts from the alive-player count, but persistent placement attribution and reconnect restoration remain future work.

Validation still required: test all party sizes, a member who never connects, a disconnect during warmup, a disconnect during active play, and server behavior after readiness timeout. No Unity compilation or dedicated-server runtime test has been performed.

## Reconnect recovery

A bounded reconnect lease is backed by a server-only recovery snapshot. RECONServerPlayerRecoverySnapshotSystem continuously stores vitals, all weapon slots and attachments, combat totals, consumable/keycard inventory, transform and movement state in the trusted admission roster. A reconnect receives that snapshot only after a fresh match-bound credential passes approval. Eliminated players cannot rejoin as living players.

During an active match, a previously spawned player whose transport disappears remains represented by their trusted roster entry and counts as a living participant while the 60-second reconnect lease is open. A roster entry is counted only when its NetworkId is zero, so it is not double-counted after reconnect. If the lease expires or reconnect attempts are exhausted, the roster marks the participant eliminated; the snapshot, Unity player identity and squad assignment remain available for checkpoint and result attribution. If the disconnected player is the sole remaining survivor, the match waits for reconnection or lease expiry rather than awarding a winner with NetworkId zero.

The current result contract still publishes a transient winner NetworkId rather than a persistent Unity Player ID, so durable account-level placement attribution remains a separate integration task. Recovery is memory-only between ordinary server sessions unless the external checkpoint path is configured and validated. Last-position safety validation plus Unity/runtime tests remain outstanding.

## Crash recovery checkpoints

The dedicated server now writes an authenticated, versioned checkpoint every 10 seconds while the match is in warmup or active play. It stores the authoritative match runtime (including safe-zone schedule/progress) and the full server-side player recovery snapshots, tied to the verified Matchmaker player IDs and squad assignments.

On restart, the admission bootstrap first validates the live Matchmaker roster, then checks the checkpoint's HMAC, schema, match/environment identity, age and exact player/squad roster. Only previously admitted, non-eliminated players with complete snapshots can return. Restored runtime state is applied to the first newly spawned player Ghosts before match simulation advances.

The file adapter uses `RECON_CHECKPOINT_DIRECTORY` when set, otherwise Unity's persistent data path. A durable mounted volume is required for container replacement recovery; ephemeral container storage is not sufficient. The 45-second maximum checkpoint age intentionally limits rollback after a crash. External-store anti-rollback, endpoint reassignment to reconnecting clients, and actual hosting-provider volume configuration remain deployment tasks.

No Unity compile, JsonUtility round-trip, Linux container, crash/restart, or live multiplayer test has been run.

## Replicated live lifecycle HUD

The client HUD now consumes the additional server-replicated fields from the locally owned player Ghost:

- Connected player count, expected admitted roster count, and the roster-ready flag.
- Participants at match start.
- Configured total safe-zone phases and the upcoming target radius.

The top-center match line distinguishes an incomplete admitted squad (for example, `WAITING FOR SQUAD 3 / 4`) from a ready warmup countdown, active Battle Royale timer, and completed result. The alive-player line is always sourced from the ECS Ghost snapshot when one is available; the legacy MonoBehaviour fallback is used only in prototype scenes without an ECS snapshot.

The safe-zone line now has three explicit schedule states:

1. **Waiting:** shows the authoritative time until the next shrink, current radius, and upcoming target radius.
2. **Shrinking:** shows the server timer remaining and the target radius.
3. **Final zone:** when the replicated completed phase count reaches the server-replicated total, shows `FINAL ZONE` and the final radius instead of displaying a misleading zero-second next-shrink countdown.

The dedicated server sets `SafeZoneTotalPhases` from its baked safe-zone configuration. After each shrink completes, it publishes the next target radius before the inter-phase wait begins. Clients do not calculate zone timing or infer whether the final phase has been reached.

The existing mobile HUD builder already adds `RECONGameplayHUD`; no additional HUD component is required. Regenerate the HUD prefab through **RECON → UI → Create Mobile HUD** if an older prefab/scene instance needs the current component source. Do not regenerate a scene containing custom HUD edits without first preserving those edits.

### Validation checklist

- Confirm Ghost baking includes the new `SafeZoneTotalPhases` field.
- With a party below its admitted roster count, verify all clients show the same connected/expected count and no warmup countdown.
- Complete the roster and verify the warmup countdown begins from the server value.
- Verify the match timer and alive count agree across clients.
- During each safe-zone wait, verify the countdown and next target radius.
- During shrink, verify the shrink timer and target radius.
- After the last shrink, verify the HUD displays `FINAL ZONE` and never a permanent `SHRINK IN 00:00`.
- Verify match completion still opens the results overlay and reports the server winner.

Static CI guards cover these source contracts. Unity compilation, Ghost baking, device layout, dedicated-server runtime, and multi-client timing have not yet been performed.


## 100-player admission capacity gate

The dedicated server validates the trusted Matchmaker roster against the `RECONMatchConfig` baked onto the configured player Ghost before opening its UDP listener. The roster parser enforces the absolute 100-player ceiling; server startup also rejects a missing player prefab/configuration, a baked maximum outside 2–100, an invalid minimum/maximum relationship, a roster below the configured minimum, or a roster above the configured maximum. These are fail-closed startup checks, not client-side UI limits.

This protects against a Matchmaker allocation that does not fit the actual server build. It does **not** prove that a machine can sustain 100 players at the chosen tick rate, map complexity, snapshot bandwidth, physics load, or Android client performance. Those require dedicated-server load tests and profiling. Unity's Netcode documentation describes server-authoritative simulation and snapshot/bandwidth optimization; see [prediction](https://docs.unity.cn/Packages/com.unity.netcode%401.6/manual/intro-to-prediction.html) and [optimization](https://docs.unity.cn/Packages/com.unity.netcode%401.4/manual/optimizations.html).


## Runtime over-capacity failsafe

Admission startup validates the Matchmaker roster against the baked player Ghost configuration. The live match lifecycle also performs a second server-authoritative check against both connected player Ghost count and admitted roster count on every update. If either exceeds the configured maximum, the server aborts the match without selecting a winner, marks the admission roster as aborted, replicates the completed state to connected Ghosts, and does not proceed with warmup or gameplay. This is a defensive failsafe; it is not a substitute for correct matchmaking configuration or load testing.


## Persistent participant result capture

When the authoritative ECS match reaches Completed, the server captures one immutable participant record per trusted admission-roster identity into the server-only `RECONMatchParticipantResult` buffer. Each record contains the authenticated Unity Player ID, server-assigned squad, network ID at capture, kills, damage dealt/received, elimination sequence, eliminated/connected flags, and winner flag. The singleton `RECONMatchResultSummary` records the match sequence, winner's persistent Unity Player ID, participant count, survivors and capture timestamp. Disconnected players are sourced from their last server-owned recovery snapshot; a connected player is sourced from their live Ghost. Capture is guarded and runs once.

This is the authoritative in-memory result capture layer, not yet the durable account-history pipeline. The coordinator's existing `/v1/matches/{matchId}/complete` contract still stores only the network winner ID and aggregate counts, and there is not yet a server publisher serializing this new buffer to a durable participant-results endpoint. `Placement` is deliberately zero until a deterministic placement/tie-break policy is implemented; elimination sequence is preserved as source data rather than pretending it is a finalized rank. No Unity compilation, ECS baking, server runtime or database integration test has been performed.
