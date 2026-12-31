using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace ServerwideWaypoints;

/// <summary>
/// The game already stores everybody's waypoints in one list on the server and only filters it by owner
/// when sending it to a player. This class replaces that filter with "everyone sees everything".
/// The stored waypoints keep their original owner, so removing the mod gives everyone their own back.
/// </summary>
public class SharedMap
{
    public static SharedMap? Instance;

    /// <summary>How long an outdated list is remembered, i.e. how long an edit dialog may stay open safely.</summary>
    private const long StaleAfterMs = 5 * 60 * 1000;

    private sealed class SentList
    {
        public required List<Waypoint> Waypoints;
        public long ReplacedAtMs = long.MaxValue;
    }

    private readonly ICoreServerAPI api;
    private readonly Config config;

    // Player uid => the lists that player's client may currently be looking at, newest last
    private readonly Dictionary<string, List<SentList>> sentLists = new();
    private bool broadcastQueued;

    public SharedMap(ICoreServerAPI api, Config config)
    {
        this.api = api;
        this.config = config;
        api.Event.PlayerDisconnect += player => sentLists.Remove(player.PlayerUID);
    }

    // ---- What a player sees ----

    /// <summary>The waypoints a player sees. The position in this list is the waypoint number clients use.</summary>
    public List<Waypoint> VisibleTo(WaypointMapLayer layer, IPlayer player)
    {
        var seen = new HashSet<(int, int, int, string)>();
        var visible = new List<Waypoint>();

        foreach (Waypoint wp in layer.Waypoints)
        {
            if (IsDeathMarker(wp))
            {
                if (IsShared(wp) || wp.OwningPlayerUid == player.PlayerUID) visible.Add(wp);
            }
            else if (seen.Add(Key(wp)))
            {
                visible.Add(wp);
            }
        }

        return visible;
    }

    public bool IsShared(Waypoint wp) => config.ShareDeathMarkers || !IsDeathMarker(wp);

    /// <summary>
    /// The waypoint plus all its copies. Copies (same block, same name) exist when players used a mod
    /// that shares by duplicating. They are shown as one, and edited and deleted as one.
    /// </summary>
    public List<Waypoint> WithCopies(WaypointMapLayer layer, Waypoint waypoint)
    {
        if (IsDeathMarker(waypoint)) return new List<Waypoint> { waypoint };

        var key = Key(waypoint);
        return layer.Waypoints.Where(wp => !IsDeathMarker(wp) && Key(wp) == key).ToList();
    }

    private static (int, int, int, string) Key(Waypoint wp)
    {
        BlockPos pos = wp.Position.AsBlockPos;
        return (pos.X, pos.InternalY, pos.Z, (wp.Title ?? "").Trim().ToLowerInvariant());
    }

    // Same test the game itself uses to find a player's previous death marker
    private static bool IsDeathMarker(Waypoint wp) => wp.Title == Lang.Get("You died here");

    /// <summary>What to send or print: other players' death markers are labelled with their name.</summary>
    public Waypoint AsSeenBy(Waypoint wp, IPlayer player)
    {
        if (!IsDeathMarker(wp) || wp.OwningPlayerUid == player.PlayerUID) return wp;

        // "You died here" would be wrong on someone else's map. Not pinned either, or everyone's
        // grave would stick to the edge of everyone's minimap.
        return new Waypoint
        {
            Position = wp.Position,
            Title = PlayerName(wp.OwningPlayerUid) + " died here",
            Text = wp.Text,
            Color = wp.Color,
            Icon = wp.Icon,
            ShowInWorld = wp.ShowInWorld,
            Pinned = false,
            OwningPlayerUid = wp.OwningPlayerUid,
            OwningPlayerGroupId = wp.OwningPlayerGroupId,
            Temporary = wp.Temporary,
            Guid = wp.Guid
        };
    }

    public string PlayerName(string? uid) =>
        (uid == null ? null : api.PlayerData.GetPlayerDataByUid(uid)?.LastKnownPlayername) ?? "Someone";

    // ---- Sending ----

    public void SendTo(WaypointMapLayer layer, IServerPlayer player)
    {
        if (player.ConnectionState != EnumClientState.Playing) return;

        List<Waypoint> visible = VisibleTo(layer, player);
        Remember(player, visible);

        List<Waypoint> payload = visible.Select(wp => AsSeenBy(wp, player)).ToList();
        api.ModLoader.GetModSystem<WorldMapManager>()
            .SendMapDataToClient(layer, player, SerializerUtil.Serialize(payload));
    }

    /// <summary>Updates everybody on the next tick, once, no matter how many changes happened in this one.</summary>
    public void QueueBroadcast(WaypointMapLayer layer)
    {
        if (broadcastQueued) return;
        broadcastQueued = true;

        api.Event.EnqueueMainThreadTask(() =>
        {
            broadcastQueued = false;
            foreach (IServerPlayer player in api.World.AllOnlinePlayers.OfType<IServerPlayer>())
            {
                SendTo(layer, player);
            }
        }, "serverwidewaypoints-broadcast");
    }

    // ---- Finding the waypoint a player means ----

    private void Remember(IPlayer player, List<Waypoint> visible)
    {
        long now = api.World.ElapsedMilliseconds;
        if (!sentLists.TryGetValue(player.PlayerUID, out var lists)) sentLists[player.PlayerUID] = lists = new();

        lists.RemoveAll(list => list.ReplacedAtMs != long.MaxValue && now - list.ReplacedAtMs > StaleAfterMs);

        if (lists.Count > 0)
        {
            if (lists[^1].Waypoints.SequenceEqual(visible)) return;
            lists[^1].ReplacedAtMs = now;
        }

        lists.Add(new SentList { Waypoints = visible });
    }

    /// <summary>
    /// Clients refer to waypoints by number only. If someone else deletes a waypoint while you have an edit
    /// dialog open, the numbers shift and yours would hit the wrong waypoint. So the number has to mean the
    /// same waypoint in every list the client may have been looking at, otherwise the player is asked to retry.
    /// </summary>
    public Waypoint? Resolve(WaypointMapLayer layer, IPlayer player, int number, out string error)
    {
        error = "";
        List<Waypoint> current = VisibleTo(layer, player);
        var candidates = new HashSet<Waypoint>(ReferenceEqualityComparer.Instance);

        if (sentLists.TryGetValue(player.PlayerUID, out var lists))
        {
            long now = api.World.ElapsedMilliseconds;
            foreach (SentList list in lists)
            {
                bool stale = list.ReplacedAtMs != long.MaxValue && now - list.ReplacedAtMs > StaleAfterMs;
                if (!stale && number >= 0 && number < list.Waypoints.Count) candidates.Add(list.Waypoints[number]);
            }
        }

        if (number >= 0 && number < current.Count) candidates.Add(current[number]);

        if (candidates.Count == 0)
        {
            error = current.Count == 0
                ? "There are no waypoints on the shared map."
                : $"Invalid waypoint number, valid ones are 0..{current.Count - 1}";
            return null;
        }

        if (candidates.Count > 1 || !current.Contains(candidates.First()))
        {
            // Forget the outdated lists, so that trying again works
            sentLists.Remove(player.PlayerUID);
            Remember(player, current);
            error = "Someone else just changed the shared map, so nothing was changed. Please open the waypoint again and retry.";
            return null;
        }

        // This player's edit dialog is closed now, so their older lists no longer matter. Without this,
        // deleting several waypoints in a row would ask for a retry every time.
        sentLists.Remove(player.PlayerUID);
        return candidates.First();
    }

    public void LogChange(IPlayer player, string action, Waypoint wp)
    {
        // Enough detail to recreate a waypoint that was deleted by mistake
        BlockPos pos = wp.Position.AsBlockPos;
        api.Logger.Audit("[ServerwideWaypoints] {0} {1} waypoint \"{2}\" of {3}: /waypoint addati {4} ={5} ={6} ={7} {8} {9} {2}",
            player.PlayerName, action, wp.Title, PlayerName(wp.OwningPlayerUid),
            wp.Icon, pos.X, pos.Y, pos.Z, wp.Pinned, ColorUtil.Int2Hex(wp.Color));
    }
}
