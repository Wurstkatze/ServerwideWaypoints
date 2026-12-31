using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ServerwideWaypoints;

/// <summary>Replaces the "only your own waypoints" parts of the game's server-side waypoint code.</summary>
[HarmonyPatch(typeof(WaypointMapLayer))]
public static class Patches
{
    // With maps disabled, let the original run: it answers "Maps are disabled on this server"
    private static bool MapDisabled(ICoreAPI api) => !api.World.Config.GetBool("allowMap", true);

    /// <summary>A player opened or moved their map, also happens right after joining.</summary>
    [HarmonyPrefix, HarmonyPatch(nameof(WaypointMapLayer.OnViewChangedServer),
        typeof(IServerPlayer), typeof(int), typeof(int), typeof(int), typeof(int))]
    public static bool OnViewChangedServer(WaypointMapLayer __instance, IServerPlayer fromPlayer)
    {
        if (SharedMap.Instance is not { } map) return true;
        map.SendTo(__instance, fromPlayer);
        return false;
    }

    /// <summary>The game (and other mods) call this after every change, for the player who made it.</summary>
    [HarmonyPrefix, HarmonyPatch("ResendWaypoints")] // private before 1.23
    public static bool ResendWaypoints(WaypointMapLayer __instance)
    {
        if (SharedMap.Instance is not { } map) return true;
        map.QueueBroadcast(__instance);
        return false;
    }

    /// <summary>Report the shared number in "Ok, waypoint nr. X added".</summary>
    [HarmonyPostfix, HarmonyPatch(nameof(WaypointMapLayer.AddWaypoint))]
    public static void AddWaypoint(WaypointMapLayer __instance, Waypoint waypoint, IServerPlayer player, ref int __result)
    {
        if (SharedMap.Instance is not { } map) return;
        List<Waypoint> visible = map.VisibleTo(__instance, player);
        int number = visible.FindIndex(map.WithCopies(__instance, waypoint).Contains);
        if (number >= 0) __result = number;
    }

    [HarmonyPrefix, HarmonyPatch("OnCmdWayPointModify")]
    public static bool Modify(WaypointMapLayer __instance, ICoreAPI ___api, TextCommandCallingArgs args, ref TextCommandResult __result)
    {
        if (SharedMap.Instance is not { } map || MapDisabled(___api)) return true;

        var player = (IServerPlayer)args.Caller.Player;
        var color = (System.Drawing.Color)args.Parsers[1].GetValue();
        var icon = args.Parsers[2].GetValue() as string;
        var pinned = (bool)args.Parsers[3].GetValue();
        var title = args.Parsers[4].GetValue() as string;

        if (string.IsNullOrEmpty(title))
        {
            __result = TextCommandResult.Success(Lang.Get("command-waypoint-notext"));
            return false;
        }

        int number = (int)args.Parsers[0].GetValue();
        Waypoint? target = map.Resolve(__instance, player, number, out string error);
        if (target == null)
        {
            // The edit dialog changes the player's local copy right away, so send the real state again
            map.SendTo(__instance, player);
            __result = TextCommandResult.Success(error);
            return false;
        }

        map.LogChange(player, "edited", target);
        foreach (Waypoint wp in map.WithCopies(__instance, target))
        {
            wp.Color = color.ToArgb() | (255 << 24);
            wp.Title = title;
            wp.Pinned = pinned;
            if (icon != null) wp.Icon = icon;
        }

        map.QueueBroadcast(__instance);
        __result = TextCommandResult.Success(Lang.Get("Ok, waypoint nr. {0} modified", number));
        return false;
    }

    [HarmonyPrefix, HarmonyPatch("OnCmdWayPointRemove")]
    public static bool Remove(WaypointMapLayer __instance, ICoreAPI ___api, TextCommandCallingArgs args, ref TextCommandResult __result)
    {
        if (SharedMap.Instance is not { } map || MapDisabled(___api)) return true;

        var player = (IServerPlayer)args.Caller.Player;
        Waypoint? target = map.Resolve(__instance, player, (int)args.Parsers[0].GetValue(), out string error);
        if (target == null)
        {
            map.SendTo(__instance, player);
            __result = TextCommandResult.Success(error);
            return false;
        }

        map.LogChange(player, "deleted", target);
        foreach (Waypoint wp in map.WithCopies(__instance, target)) __instance.Waypoints.Remove(wp);

        map.QueueBroadcast(__instance);
        __result = TextCommandResult.Success(Lang.Get("Ok, deleted waypoint."));
        return false;
    }

    [HarmonyPrefix, HarmonyPatch("OnCmdWayPointList")]
    public static bool List(WaypointMapLayer __instance, ICoreAPI ___api, TextCommandCallingArgs args, ref TextCommandResult __result)
    {
        if (SharedMap.Instance is not { } map || MapDisabled(___api)) return true;

        bool detailed = args[0] as string is "details" or "d";
        var text = new StringBuilder("Shared waypoints:\n");
        List<Waypoint> visible = map.VisibleTo(__instance, args.Caller.Player);

        for (int i = 0; i < visible.Count; i++)
        {
            Waypoint wp = map.AsSeenBy(visible[i], args.Caller.Player);
            Vec3d pos = wp.Position.Clone();
            pos.X -= ___api.World.DefaultSpawnPosition.X;
            pos.Z -= ___api.World.DefaultSpawnPosition.Z;

            text.Append($"{i}: {wp.Title} at {pos.AsBlockPos}");
            if (detailed) text.Append($" {ColorUtil.Int2Hex(wp.Color)} {wp.Icon}, by {map.PlayerName(wp.OwningPlayerUid)}");
            text.AppendLine();
        }

        __result = TextCommandResult.Success(visible.Count == 0 ? "There are no waypoints on the shared map." : text.ToString());
        return false;
    }

    /// <summary>/tpwp, for players with the teleport privilege.</summary>
    [HarmonyPrefix, HarmonyPatch("OnCmdTpTo")]
    public static bool TeleportTo(WaypointMapLayer __instance, TextCommandCallingArgs args, ref TextCommandResult __result)
    {
        if (SharedMap.Instance is not { } map) return true;

        IPlayer player = args.Caller.Player;
        var name = args.Parsers[0].GetValue() as string ?? "";

        // Own waypoints first, so that "You died here" goes to your own grave
        Waypoint? target = map.VisibleTo(__instance, player)
            .Select(wp => map.AsSeenBy(wp, player))
            .Where(wp => wp.Title != null && wp.Title.StartsWith(name, StringComparison.InvariantCultureIgnoreCase))
            .OrderByDescending(wp => wp.OwningPlayerUid == player.PlayerUID)
            .FirstOrDefault();

        if (target != null) player.Entity.TeleportTo(target.Position);
        __result = TextCommandResult.Success(target != null
            ? Lang.Get("Ok teleported you to waypoint {0}.", target.Title)
            : Lang.Get("No such waypoint found"));
        return false;
    }
}
