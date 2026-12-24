# RECON ECS Safe Zone

Status: server-authoritative ECS source committed; Unity import, baking, multiplayer runtime and Android validation are pending.

Working branch: `recon-code-completion`

## What is implemented

`RECONServerSafeZoneSystem` runs in the dedicated-server simulation after the ECS Battle Royale match lifecycle system. It owns the safe-zone schedule, radius interpolation and out-of-zone damage. The server copies the zone snapshot onto player Ghosts; clients read it through `RECONClientHudSnapshotSystem` and display it in `RECONGameplayHUD`.

- Zone activates when the replicated match state becomes In Progress.
- Zone deactivates when the match is Completed.
- Distance is evaluated in the XZ plane against the configured world-space centre.
- Players outside the current radius receive periodic server-side damage.
- Damage consumes armor before health. A zone elimination sets killer network ID to zero, so no player identity is exposed for environmental damage.
- HUD shows the radius, current phase, and a shrink countdown only during the final ten seconds of a waiting period. During a shrink it shows the remaining shrink duration.

## Defaults on RECONPlayerAuthoring

| Setting | Default |
|---|---:|
| Initial radius | 1500 m |
| Initial wait before first shrink | 90 s |
| First target radius | 1100 m |
| Wait between later phases | 60 s |
| Final radius | 50 m |
| Shrink duration | 120 s |
| Countdown visibility window | 10 s |
| Damage | 5 per tick |
| Damage interval | 1 s |
| Total shrink phases | 5 |
| Circle centre | X=0, Z=0 |

The first target and final radius, initial wait, subsequent wait, and 10-second countdown follow the selected game rules. The 120-second shrink duration, five total phases, 5 damage/second and world-origin centre are configurable starter defaults, not confirmed design requirements.

## Phase schedule

The first phase contracts from 1500 m to 1100 m. Remaining phases interpolate evenly from 1100 m to 50 m. With the default five phases, the later targets are approximately 837.5 m, 575 m, 312.5 m and 50 m. The server waits 60 seconds between completed phases, then starts the next contraction. Change Total Shrink Phases, Shrink Duration, or the radii on the baked player Ghost authoring component to tune this schedule.

## Unity setup

1. Open the player Ghost prefab used by the shared Entities SubScene.
2. Ensure `RECONPlayerAuthoring` is present.
3. Set the safe-zone centre to the intended map centre in world X/Z coordinates. The default is the world origin.
4. Confirm all player Ghosts in the match use the same safe-zone configuration. The server takes the configuration from its canonical player Ghost.
5. Bake the SubScene and ensure the player Ghost includes `RECONMatchRuntime`, `RECONSafeZoneConfig`, `LocalTransform`, and `RECONPlayerVitals`.
6. Ensure the gameplay HUD subscribes to the ECS snapshot event.

## Important limitations / next work

- The circle is currently fixed-centre; there is no next-circle preview or random safe-zone repositioning.
- The minimap does not yet draw the safe-zone boundary.
- The five-phase intermediate radii are generated evenly; there is not yet a designer-authored per-phase radius list.
- The zone schedule uses one shared configuration copied from the canonical player Ghost. Do not configure different values on individual player Ghost prefabs.
- This is an ECS source implementation, not proof of a working multiplayer build. Unity compilation, Ghost baking, server/client simulation, simultaneous damage/combat, disconnects, and 100-player load tests remain outstanding.
- The legacy MonoBehaviour `SafeZoneController` remains for the local prototype. Do not run it as a second damage authority in an ECS multiplayer match.


## Minimap boundary

The client navigation HUD now draws the replicated safe-zone boundary over the minimap using a segmented circular outline. Its centre is mapped from the server-replicated world X/Z centre, and its radius is scaled against the configured `mapWorldSize`. The ring is cyan while waiting and orange while shrinking. When `rotateMapWithPlayer` is enabled, the boundary rotates with the map content; otherwise it remains north-up.

The map texture/world bounds must represent the same world coordinate space as the safe-zone centre. If the playable map is not centred at world origin, set the Ghost author's safe-zone centre and the navigation HUD's map world centre consistently. The minimap remains a UI approximation, not a tactical full-screen map.


## Shared damage feedback

Safe-zone damage updates the same replicated damage-feedback fields used by weapon hits. The source category is `2`, allowing the HUD to prefix the message with `ZONE`. Damage is split armor-first and health-second, clamped to the victim's remaining values; `DamageReceived` increases by actual damage rather than configured overkill. Armor-break events are raised when the zone consumes the final armor points. The safe zone does not generate an incoming directional arrow because it has no attacker.
