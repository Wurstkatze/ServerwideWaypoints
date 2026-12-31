using System;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace ServerwideWaypoints;

public class Config
{
    /// <summary>true: everyone sees everyone's death marker. false: only the player who died sees it.</summary>
    public bool ShareDeathMarkers { get; set; } = true;
}

public class ServerwideWaypointsMod : ModSystem
{
    private const string ConfigFile = "ServerwideWaypoints.json";
    private const string HarmonyId = "serverwidewaypoints";

    private Harmony? harmony;

    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;

    public override void StartServerSide(ICoreServerAPI api)
    {
        SharedMap.Instance = new SharedMap(api, LoadConfig(api));

        harmony = new Harmony(HarmonyId);
        harmony.PatchAll(typeof(ServerwideWaypointsMod).Assembly);
        AutoMapMarkersCompat.Apply(api, harmony);

        api.Logger.Notification("[ServerwideWaypoints] Active: all waypoints are shared with all players.");
    }

    private static Config LoadConfig(ICoreServerAPI api)
    {
        try
        {
            Config config = api.LoadModConfig<Config>(ConfigFile) ?? new Config();
            api.StoreModConfig(config, ConfigFile);
            return config;
        }
        catch (Exception e)
        {
            // Leave a broken file alone so the admin can fix the typo.
            api.Logger.Error("[ServerwideWaypoints] Could not read {0}, using defaults: {1}", ConfigFile, e.Message);
            return new Config();
        }
    }

    public override void Dispose()
    {
        harmony?.UnpatchAll(HarmonyId);
        SharedMap.Instance = null;
        base.Dispose();
    }
}
