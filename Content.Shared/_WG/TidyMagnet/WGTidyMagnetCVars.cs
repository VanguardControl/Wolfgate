using Robust.Shared.Configuration;

namespace Content.Shared._WG.TidyMagnet;

/// <summary>Switches for the tidy magnets.</summary>
[CVarDefs]
public sealed class WGTidyMagnetCVars
{
    /// <summary>Whether station tidy magnets move anything. Off, they show as switched off.</summary>
    public static readonly CVarDef<bool> Station =
        CVarDef.Create("wg.tidy_magnet.station", true, CVar.SERVERONLY);

    /// <summary>Whether ship tidy magnets move anything. Off, they show as switched off.</summary>
    public static readonly CVarDef<bool> Hull =
        CVarDef.Create("wg.tidy_magnet.hull", true, CVar.SERVERONLY);
}
