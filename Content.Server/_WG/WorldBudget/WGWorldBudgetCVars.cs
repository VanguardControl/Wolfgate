using Content.Shared._WG.Dials;
using Robust.Shared.Configuration;

namespace Content.Server._WG.WorldBudget;

/// <summary>Server cvars for <see cref="WGWorldBudgetSystem"/>.</summary>
[CVarDefs]
public sealed class WGWorldBudgetCVars
{
    private const string Dials = "world-budget";

    /// <summary>Milliseconds of work in a tick, on average, from which on what nobody is near is put away sooner. 0 is never.</summary>
    [WGDial(Dials, Min = 0, Max = 50)]
    public static readonly CVarDef<float> WaitsMs =
        CVarDef.Create("wg.world_budget.waits_ms", 24f, CVar.SERVERONLY);

    /// <summary>The share of its usual wait that is left then, at least a tenth. 0 shortens nothing.</summary>
    [WGDial(Dials, Min = 0.1, Max = 1)]
    public static readonly CVarDef<float> WaitShare =
        CVarDef.Create("wg.world_budget.wait_share", 0.5f, CVar.SERVERONLY);

    /// <summary>Milliseconds of work in a tick, on average, from which on the empty ships of players sleep sooner. 0 is never.</summary>
    [WGDial(Dials, Min = 0, Max = 50)]
    public static readonly CVarDef<float> ShipsMs =
        CVarDef.Create("wg.world_budget.ships_ms", 26f, CVar.SERVERONLY);

    /// <summary>The share of their usual wait that is left then, at least a tenth. 0 shortens nothing.</summary>
    [WGDial(Dials, Min = 0.1, Max = 1)]
    public static readonly CVarDef<float> ShipShare =
        CVarDef.Create("wg.world_budget.ship_share", 0.33f, CVar.SERVERONLY);

    /// <summary>Milliseconds of work in a tick, on average, from which on background jobs run half as often. 0 is never.</summary>
    [WGDial(Dials, Min = 0, Max = 50)]
    public static readonly CVarDef<float> JobsMs =
        CVarDef.Create("wg.world_budget.jobs_ms", 28f, CVar.SERVERONLY);

    /// <summary>Seconds over which the work in a tick is averaged.</summary>
    [WGDial(Dials, Min = 1, Max = 600)]
    public static readonly CVarDef<float> AverageSeconds =
        CVarDef.Create("wg.world_budget.average_seconds", 60f, CVar.SERVERONLY);

    /// <summary>Seconds ticks have to be a tenth below a limit before what it turned on ends.</summary>
    [WGDial(Dials, Min = 0, Max = 3600)]
    public static readonly CVarDef<float> CalmSeconds =
        CVarDef.Create("wg.world_budget.calm_seconds", 120f, CVar.SERVERONLY);
}
