using Robust.Shared.Configuration;

namespace Content.Shared._WG.WithinReach;

/// <summary>Where the Within Reach window opens.</summary>
public enum WGReachWhere : byte
{
    AboveHands,
    Pointer,
    Drawer,
}

/// <summary>How the Within Reach window shows its things.</summary>
public enum WGReachView : byte
{
    /// <summary>Tiles above the hands, a list elsewhere.</summary>
    ByPlace,
    List,
    Tiles,
}

/// <summary>A player's settings for the Within Reach window.</summary>
[CVarDefs]
public sealed class WGWithinReachCVars
{
    /// <summary>The lowest value of <see cref="Threshold"/>: a right-click always opens the window.</summary>
    public const int Always = 1;

    /// <summary>The highest value of <see cref="Threshold"/>: a right-click never opens the window.</summary>
    public const int Never = 41;

    /// <summary>A <see cref="WGReachWhere"/>.</summary>
    public static readonly CVarDef<int> Where =
        CVarDef.Create("wg.within_reach.where", (int) WGReachWhere.AboveHands, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>How many things have to lie at a spot for a right-click on it to open the window.</summary>
    public static readonly CVarDef<int> Threshold =
        CVarDef.Create("wg.within_reach.threshold", 8, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether an active admin's right-click opens the window as a player's does. Off, it always opens the list.</summary>
    public static readonly CVarDef<bool> ForAdmins =
        CVarDef.Create("wg.within_reach.for_admins", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether a tab above the hands says how much is in reach.</summary>
    public static readonly CVarDef<bool> CountTab =
        CVarDef.Create("wg.within_reach.count_tab", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>A <see cref="WGReachView"/>.</summary>
    public static readonly CVarDef<int> View =
        CVarDef.Create("wg.within_reach.view", (int) WGReachView.ByPlace, CVar.CLIENTONLY | CVar.ARCHIVE);
}
