using Robust.Shared.Configuration;

namespace Content.Shared._WG.CCVar;

/// <summary>Settings for berths at a public drydock that ships wait in line for.</summary>
[CVarDefs]
public sealed class DrydockCVars
{
    /// <summary>Seconds without work after which a ship may be asked to give its berth to one that waits. 0 never asks.</summary>
    public static readonly CVarDef<float> IdleSeconds =
        CVarDef.Create("wg.drydock.idle_seconds", 180f, CVar.SERVERONLY);

    /// <summary>Seconds between that warning and the ship being moved out of its berth.</summary>
    public static readonly CVarDef<float> IdleWarningSeconds =
        CVarDef.Create("wg.drydock.idle_warning_seconds", 60f, CVar.SERVERONLY);

    /// <summary>
    /// Extra seconds before moving a ship with nobody awake aboard while its owner is on the drydock. Below 0 such a ship
    /// is never moved.
    /// </summary>
    public static readonly CVarDef<float> IdleAshoreSeconds =
        CVarDef.Create("wg.drydock.idle_ashore_seconds", 120f, CVar.SERVERONLY);

    /// <summary>Seconds a ship keeps its place in line for a berth.</summary>
    public static readonly CVarDef<float> LineSeconds =
        CVarDef.Create("wg.drydock.line_seconds", 900f, CVar.SERVERONLY);
}
