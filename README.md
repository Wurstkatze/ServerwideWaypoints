# Communal Waypoints (Vintage Story 1.22.x)

!!! 100% AI slop !!! \
Everything except these 2 lines were written by Claude. Be advised (:

One shared map. Every waypoint is stored on the server and shown to every player, including players who
were offline when it was made. Server-side only: players do not need to install anything.

- Existing waypoints of all players become shared as soon as the mod is installed.
- Anyone can edit or delete any waypoint. Edits and deletions are written to the server's audit log,
  including a `/waypoint addati ...` command that recreates the old waypoint.
- Copies (same block, same name), as made by Waypoint Together, are shown, edited and deleted as one.
- Other players' death markers show up as "<name> died here".
- Waypoints keep their original owner in the savegame. Remove the mod and everyone has their own back.

## Install
Put `CommunalWaypoints_1.0.0.zip` into the server's `Mods` folder and restart.
Remove Waypoint Together (Reborn) from the server and from all clients, otherwise it keeps making copies.

## Config
`ModConfig/CommunalWaypoints.json`: set `ShareDeathMarkers` to `false` to keep death markers private.

## Build
Needs the .NET 10 SDK. Set `VINTAGE_STORY` to the game folder, then run `./build.sh`, or
`dotnet build -c Release -o bin/Release` and zip `modinfo.json` and `CommunalWaypoints.dll`.
