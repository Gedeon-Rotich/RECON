# RECON Lobby Squad System

## Current prototype behaviour

The lobby manager now supports three Battle Royale queue sizes:

- Solo: 1 player.
- Duo: 2 players.
- Squad: 4 players.

The party leader selects the queue size. The party cannot exceed the selected size, and switching to a smaller size is rejected if the current party is too large. Each member receives a squad number and a one-based slot position. Removing a member refreshes the remaining slot positions.

For the current single-party prototype, all party members belong to squad 1. Slot numbers run from 1 through 4. The selected queue size determines the party's maximum size.

## Game modes

Battle Royale uses the selected Solo, Duo, or Squad size. Selecting Team Deathmatch resets the lobby queue size to Squad; TDM team balancing remains separate and is not implemented by this lobby manager.

## Important limitations

This is local in-memory prototype logic. Squad membership, party leader authority, queue size, and slot assignments are not yet synchronized or validated by a server. Online party sessions and matchmaking will replace these local operations during Multiplayer Services integration. The existing TeamManager remains a local Team Deathmatch prototype and is not the Battle Royale squad authority.

## Unity verification

The changes are committed to the `recon-code-completion` branch. They have not yet been compiled or tested in Unity Editor or on Android.
