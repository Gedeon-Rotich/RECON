# RECON Gameplay Information HUD

## Included information

The mobile HUD prefab now includes a runtime status layer showing:

- Current health and maximum health, with a health bar.
- Current armour and maximum armour, with an armour bar.
- Equipped weapon name, magazine ammunition, reserve ammunition and reload status.
- Remaining Battle Royale players when a Battle Royale controller is present.
- Game mode, match state and match timer.
- Safe-zone phase, current radius and remaining wait time before the next shrink.

The existing touch controls remain in place, including the hold-to-crouch button.

## Generate or refresh the HUD

1. Open the RECON project in the pinned Unity Editor version.
2. Open the gameplay scene you want to test.
3. Select **RECON → UI → Create Mobile HUD**.
4. The generator recreates `Assets/Prefabs/RECON_MobileHUD.prefab` and places an instance in the active scene.
5. Save the scene.

The status layer is created by `RECONGameplayHUD` when the HUD prefab is instantiated. It attempts to find the local prototype player and the scene's match, Battle Royale and safe-zone controllers. References can also be assigned in the Inspector.

## Prototype limitations

- This reads the existing local MonoBehaviour prototype values. It is not a networked HUD and must not be treated as authoritative in online matches.
- The current automatic player lookup selects the first active `PlayerHealth` found. During the Netcode for Entities migration, replace this with the owning client's player entity and replicated component data.
- Remaining players displays `--` until a `BattleRoyaleController` is present and has registered players.
- Safe-zone status displays inactive until a Battle Royale match activates the zone.
- The generated layout is a functional starting point, not final art direction. Check readability, safe areas, aspect ratios and multi-touch on target Android devices.

## Validation status

The scripts and generator have been committed to the `recon-code-completion` branch. They have **not** yet been opened, compiled or tested in Unity Editor or on an Android device. Verify the built-in Arial font resource and UI layout in the pinned Editor before treating the HUD as validated.


## ECS hit markers and combat feedback

In ECS matches, the dedicated server increments a replicated hit-confirm sequence only when a shot applies damage to a living player. The local HUD displays `HIT +N` using the actual damage applied (including armor absorption), and a separate server-confirmed elimination sequence displays `ELIMINATION`. Optional 2D hit/elimination AudioClips can be assigned to the `RECONGameplayHUD` component; leaving them empty is supported. The first replicated snapshot establishes a baseline and does not replay previous events.

Ordinary hit feedback does not reveal the target's identity. Headshot indicators are intentionally absent until server-side hit-region metadata exists; the current capsule collision cannot reliably distinguish head from body. Verify the HUD component's audio references and safe-area placement in the generated mobile HUD prefab after opening the project in Unity.


## Headshot combat feedback

When the server resolves a raycast against a separately baked player head hitbox, it applies the configured headshot multiplier before armor absorption and increments a replicated headshot event sequence. The local HUD displays `HEADSHOT +N` using actual damage applied. The existing optional hit-confirm AudioClip plays for headshots; there is no separate mandatory audio asset. Ordinary body hits continue to display `HIT +N`, and confirmed eliminations take precedence with `ELIMINATION`.

Headshot indicators are only valid when the child collider entity is separately represented and carries `RECONPlayerHitbox`. Verify collider baking and wall occlusion in Unity before production use.


## Incoming damage direction

The ECS server records the horizontal direction from the damaged player toward the shooter in the victim's local facing space. The client HUD briefly displays an eight-way `INCOMING` arrow when the replicated damage-direction sequence changes. No attacker identity, distance, or exact location is disclosed. The direction uses the player Ghost root rotation; verify that the root's forward axis matches the character's facing convention and adjust after camera/character integration if required.


## Incoming damage, armor break and low-health warnings

The server publishes a compact victim-side damage-feedback event for weapon hits and safe-zone ticks. The HUD distinguishes armor-only absorption (`ARMOR HIT`), health damage (`HEALTH HIT`), and mixed armor/health damage. When armor transitions from a positive value to zero, an `ARMOR BROKEN` warning takes priority. Zone damage is labelled `ZONE`; weapon damage does not reveal attacker identity. The feedback contains damage amounts and a source category only.

The health label turns red and `LOW HEALTH · HEAL NOW` appears at or below 25% of maximum health while above zero. It clears when health rises above the threshold or the player is eliminated. The warning is derived from the current health snapshot, so it does not spam as a repeated event. The legacy local prototype receives the same low-health presentation from local `PlayerHealth` values; damage-event messages are ECS-only.

Damage totals use the amount actually removed from armor plus health, clamping lethal overkill. Event baselines prevent old feedback replay on first Ghost snapshot. Unity Ghost serialization, HUD positioning, and Android font/readability checks remain pending.


## Damage and healing screen feedback

The ECS gameplay HUD adds a brief, low-opacity full-screen tint beneath the other HUD controls when replicated damage arrives: red for health damage and blue for armor-only damage. When replicated health rises, it displays `HEALED +N` and briefly shows a green tint. Healing feedback is inferred from a positive change in the local player's replicated health; no healing item, healing rate, or inventory behavior is implemented by this presentation change. The flash fades using unscaled time, does not block touch input, and is intentionally subtle for mobile readability. Camera shake is not added here because the current camera follow controller owns camera positioning; layering a second transform writer would cause jitter. Validate flash opacity, UI hierarchy, and healing event behavior in Unity on Android.


## Healing controls and status

The gameplay HUD includes a **HEAL** touch button and keyboard `H` request. The button sends a one-shot input request; it does not heal locally. ECS snapshots display bandage/medkit counts and the server-replicated channel progress. The status identifies the item being used and reminds players that movement or firing cancels the action. The server consumes the item only on completion and cancels without consumption on incoming damage, movement, or firing. The older MonoBehaviour prototype displays an ECS-only label because its healing logic has not been migrated.


## Healing progress ring and character animation bridge

The gameplay HUD draws a 24-segment circular progress ring while the server-replicated healing channel is active. Segments fill clockwise as HealProgress advances and disappear when the action ends or is interrupted. The ring is presentation-only; it does not drive the server timer.

Assets/Scripts/RECON/RECONHealingAnimationBridge.cs is an optional presentation component for the player visual hierarchy. Add it beside the character Animator, assign the Animator, and ensure the Animator Controller has a Boolean parameter (default IsHealing) plus optional Trigger parameters (HealStart and HealStop). The bridge listens to the local owned-player Ghost snapshot and toggles the animation state on healing start/stop. Create and assign an appropriate first-aid/kneeling animation state and transitions in the Animator Controller; no animation clip or rig is bundled.

## Character audio presentation

Assets/Scripts/RECON/RECONAudioPresentation.cs provides an optional client-side spatial audio emitter. Attach it to each player character's visual root, assign an AudioSource and clips, and configure the minimum/maximum distance. The component exposes Animation Event-callable methods: PlayFootstep, PlayWeaponFire, and PlayReload. Add footstep events to the walk/run animation clips and fire/reload events to the matching character or weapon animation clips. Assign several footstep clips to enable light random variation.

The healing animation bridge now plays optional start, completion, and interruption clips from replicated healing state. Completion is distinguished by the server-incremented HealSequence; a cancelled channel plays the cancel cue. Leave any clip unassigned to keep that cue silent. Audio is spatialized locally and is not itself replicated. For remote characters, their Animator/animation-event presentation must be active on each client; weapon fire/reload animation events still need to be connected to the final weapon animation controller. No audio assets are bundled.

Validation: assign licensed audio assets and verify spatial rolloff, animation event timing, overlap/voice limits, and Android performance in Unity. The scripts are committed but have not been compiled or tested in Unity.
