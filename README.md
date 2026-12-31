# Serverwide Waypoints (Vintage Story 1.22.x)

!!! 100% AI slop !!! \
Everything except these 2 lines were written by Claude. Be advised (:

One shared map. Every waypoint is stored on the server and shown to every player, including players who
were offline when it was made. Server-side only: players do not need to install anything.

- Existing waypoints of all players become shared as soon as the mod is installed.
- Anyone can edit or delete any waypoint. Edits and deletions are written to the server's audit log,
  including a `/waypoint addati ...` command that recreates the old waypoint.
- Copies (same block, same name), as made by Waypoint Together, are shown, edited and deleted as one.
- Other players' death markers show up as "X died here".
- Waypoints keep their original owner in the savegame. Remove the mod and everyone has their own back.

## Install

Put `ServerwideWaypoints_1.1.0.zip` into the server's `Mods` folder and restart.
Remove Waypoint Together (Reborn) from the server and from all clients, otherwise it keeps making copies.

## Compatibility

**[Auto Map Markers](https://mods.vintagestory.at/automapmarkers)** (tested with 5.0.3) works together with this mod:

- Markers it creates are shared with everyone, like any other waypoint.
- It does not create a marker if any player already has a matching one nearby, even if that player is offline.
  On its own, it only checks the waypoints of the player who triggered it.
- Its "delete nearest marker" removes the nearest marker on the shared map, no matter who created it.
- All players should use the same marker names, icons and colors. It only treats two markers as the same if
  all three match, so different settings lead to duplicates.

**Waypoint Together (Reborn)** should be removed, see Install.

## Config

`ModConfig/ServerwideWaypoints.json`: set `ShareDeathMarkers` to `false` to keep death markers private.

## Build

Needs the .NET 10 SDK. The finished mod ends up in `dist`.

- Windows: run `build.bat`. If the game is not in `%APPDATA%\Vintagestory`, set `VINTAGE_STORY` to its folder first.
- Linux: set `VINTAGE_STORY` to the game folder, then run `./build.sh`.
