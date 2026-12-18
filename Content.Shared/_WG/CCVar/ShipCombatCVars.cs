using Robust.Shared.Configuration;

namespace Content.Shared._WG.CCVar;

/// <summary>
/// Settings for the ShipCombat module.
/// </summary>
[CVarDefs]
public sealed class ShipCombatCVars
{
    /// <summary>
    /// Share of a ship collision's energy that gets past a wall still standing, 0 to 1. 1 turns the shielding off.
    /// </summary>
    public static readonly CVarDef<float> ImpactWallShare =
        CVarDef.Create("wg.impact_wall_share", 0.1f, CVar.SERVERONLY);
}
