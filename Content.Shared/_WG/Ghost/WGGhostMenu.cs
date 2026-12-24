using Robust.Shared.Configuration;

namespace Content.Shared._WG.Ghost;

/// <summary>What the ghost menu does once the ghost is orbiting somebody.</summary>
public enum GhostMenuAfterWarp : byte
{
    StayOpen,
    FoldUp,
    SeparateBar,
}

/// <summary>What Next and Previous on the Now Watching bar step through.</summary>
public enum GhostMenuNext : byte
{
    ThisGroup,
    MostWatched,
    EveryoneAlive,
}

/// <summary>What the ghost menu groups people by.</summary>
public enum GhostMenuGrouping : byte
{
    Hull,
    Faction,
    Status,
}

/// <summary>The ghost menu's settings, all kept on the player's client.</summary>
[CVarDefs]
public sealed class WGGhostMenuCVars
{
    /// <summary>A <see cref="GhostMenuAfterWarp"/>.</summary>
    public static readonly CVarDef<int> AfterWarp =
        CVarDef.Create("wg.ghost_menu.after_warp", (int) GhostMenuAfterWarp.StayOpen, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>A <see cref="GhostMenuNext"/>.</summary>
    public static readonly CVarDef<int> Next =
        CVarDef.Create("wg.ghost_menu.next", (int) GhostMenuNext.ThisGroup, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>A <see cref="GhostMenuGrouping"/>, the one last picked.</summary>
    public static readonly CVarDef<int> Grouping =
        CVarDef.Create("wg.ghost_menu.grouping", (int) GhostMenuGrouping.Hull, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The pin that keeps the menu open after a warp when it would fold up.</summary>
    public static readonly CVarDef<bool> KeepOpen =
        CVarDef.Create("wg.ghost_menu.keep_open", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether the filter buttons are unfolded.</summary>
    public static readonly CVarDef<bool> ShowFilters =
        CVarDef.Create("wg.ghost_menu.show_filters", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Where the dock was dragged to, in virtual pixels. Below 0 is its place at the left edge.</summary>
    public static readonly CVarDef<float> DockX =
        CVarDef.Create("wg.ghost_menu.dock_x", -1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> DockY =
        CVarDef.Create("wg.ghost_menu.dock_y", -1f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
