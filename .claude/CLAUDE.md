# Serverwide Waypoints: developer notes

Server-side Vintage Story mod (1.22.x) that shows every waypoint to every player.
Documentation lives here, not in code comments.

## Idea

The game already stores everybody's waypoints in one list on the server and only filters it by owner when
sending it to a player. The mod replaces that filter with "everyone sees everything". Stored waypoints keep
their original owner, so removing the mod gives everyone their own back.

## Files

| File | Purpose |
| --- | --- |
| `src/ServerwideWaypointsMod.cs` | Entry point: config, applying and removing the patches |
| `src/SharedMap.cs` | What each player sees, sending it, resolving waypoint numbers, audit log |
| `src/Patches.cs` | Harmony patches for the "only your own waypoints" parts of `WaypointMapLayer` |
| `src/AutoMapMarkersCompat.cs` | Makes Auto Map Markers consider everyone's waypoints |

## SharedMap

**Waypoint numbers.** Clients refer to waypoints by number only: the position in the list from `VisibleTo`.
If someone deletes a waypoint while another player has an edit dialog open, the numbers shift and the edit
would hit the wrong waypoint. So the server remembers the lists each client may still be looking at
(`sentLists`, newest last), and `Resolve` only accepts a number that means the same waypoint in all of them.
Otherwise the player is asked to retry.

- `StaleAfterMs` (5 minutes) is how long a replaced list is remembered, i.e. how long an edit dialog may
  stay open safely.
- After a conflict, the old lists are forgotten so that trying again works.
- After a success, they are forgotten too: the dialog is closed by then. Without this, deleting several
  waypoints in a row would ask for a retry every time.

**Copies.** Waypoints on the same block with the same name (ignoring case and surrounding spaces) are shown,
edited and deleted as one. They exist when players used a mod that shares by duplicating.
Death markers are never treated as copies.

**Death markers.** Recognized by the title `Lang.Get("You died here")`, the same test the game uses to find a
player's previous death marker. `AsSeenBy` relabels other players' markers as "X died here" and unpins them,
or everyone's grave would stick to the edge of everyone's minimap. It returns a new object, so the stored
waypoint is not changed. With `ShareDeathMarkers: false`, only the player who died sees the marker.

**Sending.** `QueueBroadcast` updates everybody once on the next tick, however many changes happened in this one.

**Audit log.** Written to `server-audit.log` in the server's `Logs` folder, not to `server-main.log`. Only edits and
deletions are logged, not new waypoints. `LogChange` runs before an edit and logs the old state as a
`/waypoint addati ...` command, enough to recreate a waypoint that was changed or deleted by mistake.

## Patches

- `OnViewChangedServer`: a player opened or moved their map. Also happens right after joining.
- `ResendWaypoints`: called by the game and other mods after every change, for the player who made it.
  Patched by string because the method is private before 1.23, so `nameof` does not compile.
- `AddWaypoint`: makes "Ok, waypoint nr. X added" report the shared number.
- `OnCmdWayPointModify`, `OnCmdWayPointRemove`: when the number can't be resolved, the real state is sent
  again, because the edit dialog changes the client's local copy right away.
- `OnCmdTpTo`: `/tpwp`, for players with the teleport privilege. Own waypoints come first, so that
  "You died here" goes to your own grave.
- `MapDisabled`: with maps disabled, the original command runs, because it answers "Maps are disabled on
  this server".

## Auto Map Markers

That mod only creates a marker if there is no similar one nearby, but only looks at waypoints owned by the
player who triggered it. Its "delete nearest marker" does the same. Both use the lambda
`w => w.OwningPlayerUid == ServerPlayer.PlayerUID`, which is patched to accept shared waypoints too.
Radius, title, icon and color comparison stay up to that mod. Tested with 5.0.3.

- The compiler names a lambda inside method X something like `<X>b__12_0`. `OwnerFilter` finds it by that
  prefix and its signature, and gives up unless exactly one matches. The mod then logs a warning and
  Auto Map Markers keeps its original behavior.
- "Delete nearest marker" removes a single waypoint. `BeforeDelete` and `AfterDelete` compare the list
  before and after, log the deletion and remove the hidden copies as well.

## Config

A config file that can't be read is left alone so the admin can fix the typo. Defaults are used meanwhile.

## Build

`build.bat` needs the .NET 10 SDK and `VINTAGE_STORY` pointing to the game folder. If that is not set, it uses
`%APPDATA%\Vintagestory`. The version comes from `modinfo.json`, the result is
`dist/ServerwideWaypoints_<version>.zip`.
