using Robust.Shared.Configuration;

namespace Content.Shared._WG.RoundAllowance;

/// <summary>Settings for the round allowance: what counts as an account's income in a round, and the most it is paid.</summary>
[CVarDefs]
public sealed class WGAllowanceCVars
{
    /// <summary>Whether an account is paid nothing past its limit. Off, its income is only counted.</summary>
    public static readonly CVarDef<bool> Enforced =
        CVarDef.Create("wg.allowance.enforced", false, CVar.SERVERONLY);

    /// <summary>The most thalers an account is paid from the counted sources in a round. 0 sets no limit.</summary>
    public static readonly CVarDef<int> PlayerLimit =
        CVarDef.Create("wg.allowance.player_limit", 5_000_000, CVar.SERVERONLY);

    /// <summary>How much of what a player pays for refits and repairs is added to their limit at the most.</summary>
    public static readonly CVarDef<int> ShipCostsMax =
        CVarDef.Create("wg.allowance.ship_costs_max", 2_000_000, CVar.SERVERONLY);

    /// <summary>Whether chop shop pay for ships no player bought counts.</summary>
    public static readonly CVarDef<bool> CapturedHulls =
        CVarDef.Create("wg.allowance.captured_hulls", true, CVar.SERVERONLY);

    /// <summary>Whether the price of a Monolith Scion counts.</summary>
    public static readonly CVarDef<bool> Scions =
        CVarDef.Create("wg.allowance.scions", true, CVar.SERVERONLY);

    /// <summary>Whether contract pay counts.</summary>
    public static readonly CVarDef<bool> Contracts =
        CVarDef.Create("wg.allowance.contracts", true, CVar.SERVERONLY);

    /// <summary>Whether bounties and rewards from encounters and retaken sectors count.</summary>
    public static readonly CVarDef<bool> Bounties =
        CVarDef.Create("wg.allowance.bounties", true, CVar.SERVERONLY);

    /// <summary>Whether the reward for breaking a Monolith fragment counts.</summary>
    public static readonly CVarDef<bool> Fragments =
        CVarDef.Create("wg.allowance.fragments", true, CVar.SERVERONLY);
}
