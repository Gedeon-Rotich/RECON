# RECON Weapon Attachment Presentation Setup

RECON's replicated `RECONWeaponInventory` already carries four attachment IDs for each of its three weapon slots: optic, barrel, magazine attachment, and grip. The client presentation system now reads the currently selected slot and attaches the corresponding cosmetic prefabs to sockets on the selected weapon visual.

## Configure the registry

On `RECONCosmeticGhostPresentationRegistry`, assign the four binding arrays:

- **Optics**: item ID and compatible weapon type (0 means any weapon).
- **Barrels**: item ID and compatible weapon type.
- **Magazine Attachments**: item ID and compatible weapon type.
- **Grips**: item ID and compatible weapon type.

The binding's `itemId` must hash to the same ID stored in the replicated inventory. Use the exact catalogue item ID string used by the inventory/equipment system; do not use display names unless those are the actual IDs.

## Weapon prefab socket hierarchy

Each weapon prefab should contain these child transforms (paths are configurable):

- `AttachmentSockets/Optic`
- `AttachmentSockets/Barrel`
- `AttachmentSockets/Magazine`
- `AttachmentSockets/Grip`

Place and rotate each socket to match the weapon's local coordinate system. Attachment prefabs should have their pivot/origin authored at the intended mount point and should contain presentation meshes only—no gameplay colliders, Ghost components, weapon scripts, or authoritative logic.

## Runtime behavior

- The currently selected weapon slot determines which four attachment IDs are displayed.
- Changing weapon slots updates the weapon visual and its attachments.
- Clearing an attachment removes its visual.
- A missing binding or socket leaves that attachment absent; it does not block the weapon or gameplay.
- The same replicated IDs remain the source of truth for all remote clients. This is cosmetic presentation only; gameplay modifiers continue to be calculated by server weapon systems.
- Attachments are recreated only when their item ID changes or the weapon visual changes.

## Validation checklist

1. Add the socket hierarchy to each weapon prefab and verify local axes/orientation.
2. Add matching attachment prefab bindings and exact catalogue IDs.
3. Equip one attachment of each category and confirm each appears on the correct mount.
4. Switch between all three inventory slots and verify each slot's own attachment set appears.
5. Remove each attachment and confirm the visual disappears.
6. Confirm attachment prefabs have no colliders or gameplay scripts.

This source change has not been compiled or run in Unity. Prefab socket creation, visual alignment, and multiplayer appearance must be validated in the Editor with at least two clients.
