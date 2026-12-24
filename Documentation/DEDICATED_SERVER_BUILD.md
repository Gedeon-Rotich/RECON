# RECON Dedicated Server Build and Validation

Status: Preparation checklist only. No Linux Dedicated Server build has been produced or run yet. The project currently has the Netcode for Entities package pinned, but it does not yet contain verified ECS gameplay systems, network Ghost prefabs, or a working player-connection/spawn flow.

## Why this comes before Edgegap deployment

A hosting provider can launch a process, expose a UDP port, and report health. It cannot make an unfinished Unity server authoritative. RECON must first build and run a dedicated server locally, then prove that a client can connect through Netcode for Entities. Only after that should we containerize and deploy it to Edgegap.

## Target build

- Unity Editor baseline: 6000.7.0f1.
- Build target: Linux Dedicated Server.
- Runtime: headless; no camera, audio listener, UI Canvas, or client-only presentation work.
- Network: Netcode for Entities 7.1.0.
- Transport: UDP; port must be configurable by the hosting allocation.
- Server authority: server owns match state, player spawning, movement validation, damage, loot, safe-zone timing, elimination, and results.
- Client target: Android.

## Unity Editor setup

1. Install the Linux Dedicated Server Build Support module for the pinned Unity Editor through Unity Hub.
2. Open the RECON project in Unity 6000.7.0f1 and resolve all packages.
3. Create a dedicated-server Build Profile using **File → Build Profiles → Add Build Profile → Linux Dedicated Server**.
4. Add the eventual ECS gameplay scene(s) to the build scene list. Do not treat the current MonoBehaviour bootstrap scene as a finished multiplayer scene.
5. Enable **Run In Background** in Player settings for server and client builds.
6. Keep server-only and client-only code separated with Netcode world filters and server/client build guards where appropriate.
7. Build a Development Server first so startup logs and connection errors are visible.

## Command-line build reference

Unity documents a scripted Dedicated Server build using the Linux target and the Server subtarget. Example command shape:

```sh
Unity -batchmode -quit -projectPath . \
  -buildTarget Linux64 \
  -standaloneBuildSubtarget Server \
  -executeMethod RECONBuild.BuildLinuxServer
```

The `RECONBuild.BuildLinuxServer` method is a future project Editor build entry point; it does not exist yet. Until it is added and validated in the pinned Editor, use the Build Profiles window rather than copying this example as a working command.

Unity's Dedicated Server target defines `UNITY_SERVER` and strips client-oriented assets/code to reduce server CPU, memory, and build size. Keep shared gameplay data available to both client and server.

## Network bootstrap requirements

- Use the Netcode for Entities 7.1.0 API that resolves in this project. Do not copy older 1.x bootstrap code without checking 7.1.0 package documentation and compiling it.
- Server process must bind the allocated UDP port on all container interfaces (not localhost only).
- Read the allocated port and match allocation metadata from environment variables or command-line arguments supplied by the trusted hosting adapter.
- Never accept an arbitrary player roster, team assignment, or game rules directly from a public client.
- The server validates a short-lived allocation credential or signed backend payload before opening the match to expected players.
- The client connects to the server address and port returned by the trusted matchmaking assignment. It must not call Edgegap's privileged deployment API.
- The server should expose provider-compatible readiness/health information and shut down cleanly when the match is complete or the allocation is terminated.

## Required implementation gates

Do not deploy to Edgegap until all of these gates pass:

- [ ] Unity resolves Netcode for Entities 7.1.0 without package errors.
- [ ] All existing scripts compile in the pinned Editor.
- [ ] Linux Dedicated Server build completes.
- [ ] Server starts headlessly and binds the configured UDP port.
- [ ] One client connects to the server.
- [ ] Server rejects an invalid or unauthorized connection.
- [ ] Server can spawn a server-owned player Ghost for an authorized connection.
- [ ] Two clients can connect and see server-replicated player state.
- [ ] Server exits cleanly and reports a non-zero failure state on startup errors.
- [ ] Logs confirm no client-only UI, camera, or local-input code is running in the server world.

## Capacity and latency test plan

Do not assume that a 100-player match fits on a 4-vCPU Edge Cloud deployment. Measure it.

Run staged tests at 2, 4, 8, 16, 32, 64, and 100 simulated clients. Record:
- server simulation tick time and missed ticks
- CPU and peak memory
- inbound/outbound bandwidth and packets per second
- connection success and disconnect rate
- snapshot size and update frequency
- average, p95, and p99 round-trip latency
- packet loss and jitter
- player spawn/despawn and reconnect behavior

Use realistic movement, firing, loot, safe-zone updates, and combat traffic. Idle clients are not a meaningful 100-player benchmark. Repeat placement tests from Kenyan mobile networks and other expected player regions. Select Edgegap Edge Cloud, Edgegap Private Fleet, or the AWS fallback only after these results are available.

## Current known blockers

- ECS gameplay migration is not yet implemented.
- No production player Ghost prefab or server-authoritative spawn flow exists.
- No Linux Dedicated Server build has been run.
- No Edgegap app/version, API token, allocator, or Cloud Code module has been configured.
- No 100-player benchmark or East African latency measurement exists.

## References

- Unity 6.7 Dedicated Server overview: https://docs.unity.com/en-us/engine/6000.7/manual/platform-specific/dedicated-server/introduction
- Unity Dedicated Server build: https://docs.unity.com/en-us/engine/6000.5/manual/platform-specific/dedicated-server/build
- Netcode for Entities client/server worlds: https://docs.unity.cn/Packages/com.unity.netcode%401.9/manual/client-server-worlds.html
- Unity Multiplayer Services with Netcode for Entities: https://docs.unity.com/en-us/mps-sdk/build-with-netcode-for-entities
- Edgegap Unity server integration: https://edgegap.com/integration/unity-engine
