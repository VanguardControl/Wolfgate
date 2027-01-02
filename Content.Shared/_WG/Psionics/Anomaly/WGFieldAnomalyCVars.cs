using Robust.Shared.Configuration;

namespace Content.Shared._WG.Psionics.Anomaly;

/// <summary>The anomaly: where it wanders, how fast, and what it keeps clear of.</summary>
[CVarDefs]
public sealed class WGFieldAnomalyCVars
{
    /// <summary>Whether an anomaly appears by itself in each sector with a Lattice.</summary>
    public static readonly CVarDef<bool> Auto =
        CVarDef.Create("wg.psionics.anomaly.auto", true, CVar.SERVERONLY);

    /// <summary>Seconds into the round before it appears.</summary>
    public static readonly CVarDef<float> AutoDelay =
        CVarDef.Create("wg.psionics.anomaly.auto_delay", 300f, CVar.SERVERONLY);

    /// <summary>The nearest to the Lattice's centre it picks a point to wander to, in metres.</summary>
    public static readonly CVarDef<float> MinDistance =
        CVarDef.Create("wg.psionics.anomaly.min_distance", 800f, CVar.SERVERONLY);

    /// <summary>The farthest from the Lattice's centre it picks a point to wander to, in metres.</summary>
    public static readonly CVarDef<float> MaxDistance =
        CVarDef.Create("wg.psionics.anomaly.max_distance", 6000f, CVar.SERVERONLY);

    /// <summary>How fast it drifts, in tiles a second.</summary>
    public static readonly CVarDef<float> Speed =
        CVarDef.Create("wg.psionics.anomaly.speed", 3f, CVar.SERVERONLY);

    /// <summary>How fast it turns, in degrees a second.</summary>
    public static readonly CVarDef<float> Turn =
        CVarDef.Create("wg.psionics.anomaly.turn", 4f, CVar.SERVERONLY);

    /// <summary>How far it keeps from any hostile encounter and its ships, in metres.</summary>
    public static readonly CVarDef<float> KeepClear =
        CVarDef.Create("wg.psionics.anomaly.keep_clear", 1200f, CVar.SERVERONLY);

    /// <summary>How near a psion comes before they feel it, in metres.</summary>
    public static readonly CVarDef<float> PressureRange =
        CVarDef.Create("wg.psionics.anomaly.pressure_range", 40f, CVar.SERVERONLY);
}
