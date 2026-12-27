using Content.Shared._WG.VerbMenu;
using Robust.Shared.Configuration;

namespace Content.Client._WG.VerbMenu;

/// <summary>
/// Which right-click menu the player chose, and the parts of the new one. It is read when a menu opens, so a setting that
/// changes while one is open counts from the next.
/// </summary>
public readonly record struct WGVerbMenuParts(bool Classic, bool Search, bool Quick, bool Header)
{
    public static WGVerbMenuParts Read(IConfigurationManager config)
    {
        return new WGVerbMenuParts(
            config.GetCVar(WGVerbMenuCVars.Classic),
            config.GetCVar(WGVerbMenuCVars.Search),
            config.GetCVar(WGVerbMenuCVars.QuickButtons),
            config.GetCVar(WGVerbMenuCVars.Header));
    }
}
