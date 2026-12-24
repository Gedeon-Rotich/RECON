# ECS Gameplay HUD

## Purpose

The gameplay HUD now prefers a client-side snapshot built from the locally owned player Ghost. Health, maximum health, armor, maximum armor, magazine ammunition, reserve ammunition, reload state, eliminations, and damage dealt are read from replicated ECS components.

## Data flow

1. The dedicated server owns changes to `RECONPlayerVitals`, `RECONWeaponState`, and `RECONCombatStats`.
2. Netcode Ghost replication delivers those values to clients.
3. `RECONClientHudSnapshotSystem` reads the locally owned player Ghost in the client PresentationSystemGroup.
4. `RECONClientHudEvents` publishes a read-only snapshot.
5. `RECONGameplayHUD` displays the snapshot in uGUI.

The bridge does not write to ECS gameplay components and does not make gameplay decisions.

## Setup

- Keep `RECONGameplayHUD` on the gameplay HUD Canvas.
- Ensure the player Ghost includes `RECONPlayerAuthoring`, which bakes vitals, weapon state, and combat stats.
- Ensure the player Ghost is configured for Ghost replication and has an owner.
- The client must receive the locally owned Ghost; the snapshot system intentionally displays only that player.
- Keep legacy MonoBehaviour systems available only for prototype scenes that do not use the ECS Ghost flow.

## Current scope and limitations

- Health, armor, ammo, reload status, kills, damage dealt, and elimination status are sourced from the ECS Ghost snapshot.
- The displayed weapon label is currently the generic `RIFLE`; weapon identity and weapon switching are not yet replicated.
- Alive count, match timer/state, and safe-zone phase/radius still read from legacy local MonoBehaviour controllers. They are not yet authoritative multiplayer HUD values.
- Damage received is carried in the snapshot but is not currently displayed in the compact combat stats line.
- The HUD event publishes a snapshot during client presentation updates; UI presentation is read-only.
- If no local ECS Ghost is available yet, the HUD falls back to the existing MonoBehaviour prototype values.
- Maximum health and armor are initialized from authoring values and replicated with vitals. A future server-authoritative armor pickup system must update current armor without changing the configured maximum unless a gameplay rule explicitly changes it.

## Validation checklist

- Open the project in the documented Unity Editor version and allow package import.
- Confirm there are no C# compilation errors.
- Bake the player Ghost and confirm all expected components exist.
- Start a dedicated server and two clients.
- Confirm each client HUD displays only its own player's health, armor, and ammunition.
- Damage one player and confirm only that player's health/armor HUD changes.
- Fire and reload, confirming magazine and reserve values update from server replication.
- Eliminate a player and confirm their HUD displays the eliminated state.
- Confirm kills and damage dealt update for the attacking player.
- Test reconnect and despawn behavior to ensure no stale local snapshot is shown.

No Unity compilation, Ghost baking, multiplayer runtime, or Android device validation has been performed by this source commit.
