# RECON Mobile Controls

Status: Touch-input scripts committed; Unity UI assembly and device testing pending.  
Working branch: `recon-code-completion`

## Included scripts

- `MobileJoystick.cs`: left-side virtual movement stick.
- `MobileLookArea.cs`: right-side drag area that accumulates camera-look deltas.
- `MobileControlButton.cs`: reusable hold/tap buttons for combat and weapon actions.
- `MobileInput.cs`: shared input state consumed by the current local prototype.
- `MobileInputUpdater.cs`: clears one-frame input requests after gameplay Update methods run.

These controls are local prototype input only. They do not send network commands or authorize server-side damage, loot collection, or movement. During the Netcode for Entities migration, the input state must be translated into the project's network input command.

## Required Canvas setup

1. Open the generated `RECON_Bootstrap` scene.
2. Create a **Canvas** using Screen Space - Overlay.
3. Add a **Canvas Scaler** and set UI Scale Mode to **Scale With Screen Size**.
4. Use a reference resolution such as 1920 x 1080 and Match around 0.5.
5. Ensure the scene has an **EventSystem**. If it does not, create one through GameObject → UI → Event System.
6. Add a transparent full-screen or right-side UI Image for camera look. Keep its Raycast Target enabled and add `MobileLookArea`.
7. Add a left-bottom joystick background Image and a child handle Image. Add `MobileJoystick` to the background and assign the background and handle RectTransforms.
8. Add UI Images or Buttons for gameplay controls. Add `MobileControlButton` to each control object and choose its action in the Inspector.

## Button action mapping

| HUD control | MobileControlAction | Behavior |
|---|---|---|
| Fire | Fire | Held while finger is down |
| Aim | Aim | Held while finger is down |
| Sprint | Sprint | Held while finger is down |
| Jump | Jump | One-frame press |
| Reload | Reload | One-frame press |
| Pickup | Pickup | One-frame press |
| Next weapon | NextWeapon | One-frame request |
| Previous weapon | PreviousWeapon | One-frame request |
| Slot 1 / 2 / 3 | WeaponSlot | One-frame request; set slot index to 0 / 1 / 2 |

For weapon slots, set the serialized slot index explicitly on each of the three controls.

## Layout guidance

- Left joystick: bottom-left, clear of Android system gesture/navigation edges.
- Look area: right half of the screen, behind the combat buttons.
- Fire: right side, large enough for comfortable thumb use.
- Aim and reload: close to fire but not overlapping.
- Jump and sprint: lower-right / lower-middle.
- Weapon slots: top-right or above the fire cluster.
- Pickup: near the interaction/loot area.

Use transparent Images for touch zones. A UI object must have a Graphic component with Raycast Target enabled to receive pointer events.

## Input lifecycle and caveats

- The joystick clamps movement to a unit circle and has a configurable dead zone.
- The look area accumulates drag deltas each frame; `MobileInputUpdater` clears them in LateUpdate.
- Hold buttons release on pointer-up, pointer-exit, or disable, preventing stuck fire/aim/sprint states.
- One-frame actions are cleared in LateUpdate after normal gameplay Update methods have consumed them.
- During pause, app focus loss, or input-owner disable, `MobileInputUpdater` clears all held and one-frame input.
- This prototype expects the existing `MobileInputUpdater` component to be active in the scene. Add it to a persistent scene object (for example, the Canvas) once the HUD is assembled.
- The current weapon and camera scripts still need to be wired to consume every relevant mobile action. In particular, look deltas, aim, pickup, reload and weapon-slot requests require integration/testing in their respective gameplay scripts.
- Test multi-touch on a real Android device. Editor mouse simulation is useful for basic pointer checks but does not validate simultaneous touch behavior.

## Not yet complete

- No finished visual HUD prefab or responsive layout has been generated.
- The current local prototype consumers are wired: camera look, fire, aim, sprint, jump, reload, pickup and weapon-slot/cycle requests.
- The bootstrap generator now adds `MobileInputUpdater` to the MatchManager scene object. If you create a scene manually, add this component to one persistent active object.
- No Android build or on-device performance test has been performed.
