using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ServerwideWaypoints;

/// <summary>
/// Auto Map Markers only creates a marker if there is no similar one nearby, but it only looks at waypoints
/// owned by the player who triggered it. Its "delete nearest marker" does the same. Both pick waypoints with
/// the lambda <c>w => w.OwningPlayerUid == ServerPlayer.PlayerUID</c>, which is made to accept shared ones too.
/// Everything else (radius, title, icon and color comparison) stays up to that mod.
/// </summary>
public static class AutoMapMarkersCompat
{
    private const string ModId = "egocaribautomapmarkers";
    private const string TypeName = "Egocarib.AutoMapMarkers.Utilities.WaypointUtil";

    public static void Apply(ICoreServerAPI api, Harmony harmony)
    {
        if (!api.ModLoader.IsModEnabled(ModId)) return;

        try
        {
            Type? type = AccessTools.TypeByName(TypeName);
            MethodInfo? add = OwnerFilter(type, "AddWaypoint");
            MethodInfo? delete = OwnerFilter(type, "DeleteNearestWaypoint");
            MethodInfo? deleteNearest = type == null ? null : AccessTools.Method(type, "DeleteNearestWaypoint");

            if (add == null || delete == null || deleteNearest == null)
            {
                api.Logger.Warning("[ServerwideWaypoints] This version of Auto Map Markers is not supported. It still works, " +
                                   "but may create a marker where another player already has one.");
                return;
            }

            var acceptShared = new HarmonyMethod(typeof(AutoMapMarkersCompat), nameof(AcceptShared));
            harmony.Patch(add, postfix: acceptShared);
            harmony.Patch(delete, postfix: acceptShared);
            harmony.Patch(deleteNearest,
                prefix: new HarmonyMethod(typeof(AutoMapMarkersCompat), nameof(BeforeDelete)),
                postfix: new HarmonyMethod(typeof(AutoMapMarkersCompat), nameof(AfterDelete)));

            api.Logger.Notification("[ServerwideWaypoints] Auto Map Markers now takes everyone's waypoints into account.");
        }
        catch (Exception e)
        {
            api.Logger.Error("[ServerwideWaypoints] Could not adapt Auto Map Markers: {0}", e);
        }
    }

    /// <summary>The compiler puts a lambda inside method X into a method called something like &lt;X&gt;b__12_0.</summary>
    private static MethodInfo? OwnerFilter(Type? type, string method)
    {
        if (type == null) return null;

        List<MethodInfo> found = AccessTools.GetDeclaredMethods(type).Where(m =>
            m.Name.StartsWith($"<{method}>b__") && m.ReturnType == typeof(bool)
            && m.GetParameters() is [var p] && p.ParameterType == typeof(Waypoint)).ToList();

        return found.Count == 1 ? found[0] : null;
    }

    private static void AcceptShared(Waypoint __0, ref bool __result)
    {
        if (!__result && SharedMap.Instance is { } map) __result = map.IsShared(__0);
    }

    // It removes a single waypoint: also remove that one's hidden copies, and log it like any other deletion

    private static void BeforeDelete(WaypointMapLayer ___WaypointMapLayer, out List<Waypoint>? __state) =>
        __state = ___WaypointMapLayer?.Waypoints.ToList();

    private static void AfterDelete(WaypointMapLayer ___WaypointMapLayer, IServerPlayer ___ServerPlayer, List<Waypoint>? __state)
    {
        if (__state == null || SharedMap.Instance is not { } map) return;
        if (__state.Count == ___WaypointMapLayer.Waypoints.Count) return;

        foreach (Waypoint removed in __state.Except(___WaypointMapLayer.Waypoints).ToList())
        {
            map.LogChange(___ServerPlayer, "deleted", removed);
            foreach (Waypoint copy in map.WithCopies(___WaypointMapLayer, removed)) ___WaypointMapLayer.Waypoints.Remove(copy);
        }
    }
}
