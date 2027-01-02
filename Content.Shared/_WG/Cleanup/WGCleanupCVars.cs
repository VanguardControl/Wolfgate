using Content.Shared._WG.Dials;
using Robust.Shared.Configuration;

namespace Content.Shared._WG.Cleanup;

/// <summary>How often each of Mono's cleanup systems starts a pass; the rest of their tuning is in mono.cleanup.*.</summary>
[CVarDefs]
public sealed class WGCleanupCVars
{
    /// <summary>What the dials of cleanup are listed under.</summary>
    private const string Dials = "cleanup";

    /// <summary>
    /// Seconds between grid cleanup passes, and the time each pass adds to a grid's mono.grid_cleanup_duration timer.
    /// Zero or less turns the passes off.
    /// </summary>
    public static readonly CVarDef<float> GridInterval =
        CVarDef.Create("wg.cleanup.grid_interval", 300f, CVar.SERVERONLY);

    /// <summary>
    /// Seconds an owned ship is left once no owner is in the round, in place of mono.grid_cleanup_duration and by the
    /// clock, whatever mono.cleanup.debug does. Zero or less gives it the wait every grid has.
    /// </summary>
    [WGDial(Dials, Min = 0, Max = 86400)]
    public static readonly CVarDef<float> OwnedShipDuration =
        CVarDef.Create("wg.cleanup.owned_ship_duration", 1800f, CVar.SERVERONLY);

    /// <summary>
    /// Minutes an owner can be a ghost before they no longer count as in the round and the wait above starts. Zero or
    /// less counts them for as long as they watch.
    /// </summary>
    [WGDial(Dials, Min = 0, Max = 1440)]
    public static readonly CVarDef<float> OwnerGhostMinutes =
        CVarDef.Create("wg.cleanup.owner_ghost_minutes", 10f, CVar.SERVERONLY);

    /// <summary>Seconds between mob cleanup passes. Zero or less turns the passes off.</summary>
    public static readonly CVarDef<float> MobInterval =
        CVarDef.Create("wg.cleanup.mob_interval", 300f, CVar.SERVERONLY);

    /// <summary>
    /// Seconds between space cleanup passes, each of which walks everything loose in space or on a grid. Zero or less
    /// turns the passes off and leaves impact sweeps on.
    /// </summary>
    public static readonly CVarDef<float> SpaceInterval =
        CVarDef.Create("wg.cleanup.space_interval", 600f, CVar.SERVERONLY);

    /// <summary>Milliseconds a tick may spend on the walk that starts a space cleanup pass. 0 does it in one tick.</summary>
    public static readonly CVarDef<float> WalkBudgetMs =
        CVarDef.Create("wg.cleanup.walk_budget_ms", 1.5f, CVar.SERVERONLY);

    /// <summary>
    /// Whether space cleanup logs a line for each entity it deletes, on top of the count at the end of a pass. Needs
    /// mono.cleanup.log as well. Off, since a pass deletes hundreds and a slow console holds the game up for each line.
    /// </summary>
    public static readonly CVarDef<bool> SpaceLog =
        CVarDef.Create("wg.cleanup.space_log", false, CVar.SERVERONLY);

    /// <summary>
    /// Whether grid cleanup leaves alone the asteroids and wrecks a world chunk owns. Their chunk deletes them when it
    /// unloads; cleanup deleting them first only makes the chunk lay out a whole new field the next time it loads.
    /// </summary>
    public static readonly CVarDef<bool> KeepFieldDebris =
        CVarDef.Create("wg.cleanup.keep_field_debris", true, CVar.SERVERONLY);

    /// <summary>
    /// Minutes a wreck or derelict must have been asleep in grid stasis with nobody near before it is deleted for good,
    /// if it is nobody's. One a player has been at waits wg.cleanup.hull_visit_minutes. Zero or less keeps them all, and so
    /// does stasis being off (wg.stasis.enabled, and wg.stasis.npc_ships for NPC ships).
    /// </summary>
    [WGDial(WGFloorCleanupCVars.Dials, Min = 0, Max = 1440)]
    public static readonly CVarDef<float> HullSweepAfter =
        CVarDef.Create("wg.cleanup.hull_sweep_minutes", 30f, CVar.SERVERONLY);

    /// <summary>
    /// Whether the hull sweep only logs what it would delete: each hull once, and a total every ten minutes. Off, it
    /// deletes them.
    /// </summary>
    [WGDial(WGFloorCleanupCVars.Dials)]
    public static readonly CVarDef<bool> HullSweepDryRun =
        CVarDef.Create("wg.cleanup.hull_sweep_dry_run", true, CVar.SERVERONLY);

    /// <summary>
    /// Metres from such a hull within which anyone, ghosts and cameras too, keeps it and starts its wait again. Zero or
    /// less keeps every hull.
    /// </summary>
    [WGDial(WGFloorCleanupCVars.Dials, Min = 0, Max = 4096)]
    public static readonly CVarDef<float> HullSweepRange =
        CVarDef.Create("wg.cleanup.hull_sweep_range", 512f, CVar.SERVERONLY);
}
