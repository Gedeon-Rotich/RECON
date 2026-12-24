# RECON Lobby Character Selection Integration

## What is connected

- `CharacterSelectionManager` exposes its operator count, operator display name, and a validation method for selection.
- The lobby manager can reference a `CharacterSelectionManager` through its Inspector or `SetCharacterSelectionManager` method.
- When the local player selects an operator through `SetSelectedOperator`, the lobby checks that the operator is unlocked and has a configured character prefab, then asks `CharacterSelectionManager` to update the preview.
- The lobby stores the selected operator index on the party member and emits `OnPartyChanged` so a future lobby UI can refresh.
- Changing operator clears that player's ready state.

## Inspector setup

1. Add `CharacterSelectionManager` to the lobby scene's character-preview controller object.
2. Configure its operator list with operator names, character prefabs, and unlock flags.
3. Assign a preview position transform.
4. Assign that `CharacterSelectionManager` to the `Character Selection Manager` field on `RECONLobbyManager`.
5. A lobby UI can call `SetSelectedOperator(lobbyManager.LocalPlayerId, operatorIndex)` when the player chooses an operator.

## Customization

The existing `CharacterCustomization` component remains responsible for enabling cosmetic items on a character instance. Configure its customization slots on the character prefab. This change does not yet add cosmetic selection controls to the lobby or persist cosmetic selections to player profiles.

## Multiplayer limitation

Only the local player's preview is instantiated by the local `CharacterSelectionManager`. Remote party members' selected operator indices are stored in the local lobby prototype data but do not create remote previews. In production, operator ownership, unlock checks, and cosmetic entitlements must be validated by backend/server systems and replicated to clients.

## Verification status

Source changes are committed to `recon-code-completion`. Structural checks have been performed, but the code has not been compiled or tested in Unity Editor or on Android.
