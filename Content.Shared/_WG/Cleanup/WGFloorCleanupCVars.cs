using Content.Shared._WG.Dials;
using Robust.Shared.Configuration;

namespace Content.Shared._WG.Cleanup;

/// <summary>How long old bodies, litter and the wrecks players have been on are left.</summary>
[CVarDefs]
public sealed class WGFloorCleanupCVars
{
    public const string Dials = "floor-cleanup";

    /// <summary>
    /// Minutes a wreck a player has been at must have been asleep with nobody near before the hull sweep deletes it. It
    /// never goes sooner than one nobody has been at (wg.cleanup.hull_sweep_minutes). Zero or less keeps it for good.
    /// </summary>
    [WGDial(Dials, Min = 0, Max = 1440)]
    public static readonly CVarDef<float> HullVisitMinutes =
        CVarDef.Create("wg.cleanup.hull_visit_minutes", 45f, CVar.SERVERONLY);

    /// <summary>Minutes an NPC must have been dead before its body becomes remains with its gear inside. Zero or less keeps every body.</summary>
    [WGDial(Dials, Min = 0, Max = 1440)]
    public static readonly CVarDef<float> BodyMinutes =
        CVarDef.Create("wg.cleanup.body_minutes", 15f, CVar.SERVERONLY);

    /// <summary>Whether body cleanup only logs what it would take.</summary>
    [WGDial(Dials)]
    public static readonly CVarDef<bool> BodyDryRun =
        CVarDef.Create("wg.cleanup.body_dry_run", true, CVar.SERVERONLY);

    /// <summary>Metres from a body within which anyone, ghosts too, keeps it. Zero or less keeps every body.</summary>
    [WGDial(Dials, Min = 0, Max = 256)]
    public static readonly CVarDef<float> BodyRange =
        CVarDef.Create("wg.cleanup.body_range", 32f, CVar.SERVERONLY);

    /// <summary>Minutes a loose thing must have lain in one spot of a floor before it is deleted. Zero or less keeps everything.</summary>
    [WGDial(Dials, Min = 0, Max = 1440)]
    public static readonly CVarDef<float> LitterMinutes =
        CVarDef.Create("wg.cleanup.litter_minutes", 20f, CVar.SERVERONLY);

    /// <summary>Whether litter cleanup only logs what it would take.</summary>
    [WGDial(Dials)]
    public static readonly CVarDef<bool> LitterDryRun =
        CVarDef.Create("wg.cleanup.litter_dry_run", true, CVar.SERVERONLY);

    /// <summary>Metres from litter within which anyone, ghosts too, keeps it. Zero or less keeps everything.</summary>
    [WGDial(Dials, Min = 0, Max = 256)]
    public static readonly CVarDef<float> LitterRange =
        CVarDef.Create("wg.cleanup.litter_range", 32f, CVar.SERVERONLY);

    /// <summary>The most a thing that isn't rubbish may be worth, in thalers, to count as litter.</summary>
    [WGDial(Dials, Min = 0, Max = 1000)]
    public static readonly CVarDef<float> LitterValue =
        CVarDef.Create("wg.cleanup.litter_value", 50f, CVar.SERVERONLY);

    /// <summary>Milliseconds a tick may spend on looking over floors for litter, which it does once a minute.</summary>
    [WGDial(Dials, Min = 0.1, Max = 5)]
    public static readonly CVarDef<float> LitterBudgetMs =
        CVarDef.Create("wg.cleanup.litter_budget_ms", 0.5f, CVar.SERVERONLY);
}
