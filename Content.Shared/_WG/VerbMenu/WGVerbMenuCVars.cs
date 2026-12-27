using Robust.Shared.Configuration;

namespace Content.Shared._WG.VerbMenu;

/// <summary>A player's settings for the right-click menu.</summary>
[CVarDefs]
public sealed class WGVerbMenuCVars
{
    /// <summary>The menu as it was before this module, in place of the new one.</summary>
    public static readonly CVarDef<bool> Classic =
        CVarDef.Create("wg.verb_menu.classic", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The search fields: in the menu, in the list of things and in Smites and Tricks.</summary>
    public static readonly CVarDef<bool> Search =
        CVarDef.Create("wg.verb_menu.search", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The row of quick buttons.</summary>
    public static readonly CVarDef<bool> QuickButtons =
        CVarDef.Create("wg.verb_menu.quick_buttons", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The header with the name, the picture and the gear.</summary>
    public static readonly CVarDef<bool> Header =
        CVarDef.Create("wg.verb_menu.header", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// The former setting for a menu without header and quick row. Only read once, to turn those two off for whoever had it on.
    /// </summary>
    public static readonly CVarDef<bool> Compact =
        CVarDef.Create("wg.verb_menu.compact", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The quick rows the player changed, by kind of target. See WGVerbQuickRows for the format.</summary>
    public static readonly CVarDef<string> QuickRows =
        CVarDef.Create("wg.verb_menu.quick_rows", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);
}
