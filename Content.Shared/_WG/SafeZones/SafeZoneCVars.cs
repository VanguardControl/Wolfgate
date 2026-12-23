using Robust.Shared.Configuration;

namespace Content.Shared._WG.SafeZones;

/// <summary>Settings for stations that act on ships firing in their safe zone.</summary>
[CVarDefs]
public sealed class SafeZoneCVars
{
    /// <summary>Whether stations warn ships that fire in their safe zone and carry them out. Off lets go of any ship held.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.safe_zone.enabled", true, CVar.SERVERONLY);
}
