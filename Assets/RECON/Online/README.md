# Online Squad Roster

OnlineSquadRoster mirrors the current Unity Lobby into four online squad slots.

## Integration

1. Add OnlineSquadRoster to the online lobby scene (or persistent lobby UI object).
2. After CreateLobbyAsync or JoinLobbyByCodeAsync succeeds, pass the returned lobby ID: onlineSquadRoster.SetLobbyId(lobby.Id);
3. When the player leaves the online lobby, call onlineSquadRoster.ClearLobby();
4. Bind the component's On Squad Changed UnityEvent to the four squad-slot UI views. Each slot exposes Index (0–3), IsOccupied, DisplayName, IsHost, and PlayerId. Use PlayerId internally; do not show it as a public identity label.

## Player names

The roster reads the Lobby Player Data field named displayName. The existing player creation/join flow should include a public player-data entry with that key. If it is absent, the UI receives a short Operator fallback label.

## Behaviour and boundaries

- Refreshes the lobby snapshot every two seconds by default.
- Rebuilds the four slots from the Lobby member list.
- A leave or kick is reflected on the next successful refresh; cleared slots become unoccupied.
- Host status is derived from Lobby.HostId.
- The online roster is separate from the local prototype roster. This component never writes to local bots or prototype squad data.
- This is a Lobby membership roster, not a 4-player gameplay transport or a 100-player match networking implementation.

## Validation still required

Compile in the target Unity Editor, wire the lobby ID callbacks, and test with two or more authenticated devices. Confirm that the existing create/join flow writes displayName into Player Data and that the four UI slots respond to the UnityEvent.
