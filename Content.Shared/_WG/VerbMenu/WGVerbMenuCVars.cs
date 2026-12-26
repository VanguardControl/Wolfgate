using Robust.Shared.Configuration;

namespace Content.Shared._WG.VerbMenu;

/// <summary>A player's settings for the right-click menu.</summary>
[CVarDefs]
public sealed class WGVerbMenuCVars
{
    /// <summary>The short menu, without header and quick row.</summary>
    public static readonly CVarDef<bool> Compact =
        CVarDef.Create("wg.verb_menu.compact", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The quick rows the player changed, by kind of target. See WGVerbQuickRows for the format.</summary>
    public static readonly CVarDef<string> QuickRows =
        CVarDef.Create("wg.verb_menu.quick_rows", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);
}
