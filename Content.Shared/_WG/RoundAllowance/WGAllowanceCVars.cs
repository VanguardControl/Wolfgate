using Robust.Shared.Configuration;

namespace Content.Shared._WG.RoundAllowance;

/// <summary>Settings for the round allowance: how much each account and crew is paid in full in a round, and from what.</summary>
[CVarDefs]
public sealed class WGAllowanceCVars
{
    /// <summary>Whether chop shop pay for ships no player bought counts and is limited.</summary>
    public static readonly CVarDef<bool> CapturedHulls =
        CVarDef.Create("wg.allowance.captured_hulls", true, CVar.SERVERONLY);

    /// <summary>Whether the price of a Monolith Scion counts and is limited.</summary>
    public static readonly CVarDef<bool> Scions =
        CVarDef.Create("wg.allowance.scions", true, CVar.SERVERONLY);

    /// <summary>Whether contract pay counts and is limited.</summary>
    public static readonly CVarDef<bool> Contracts =
        CVarDef.Create("wg.allowance.contracts", true, CVar.SERVERONLY);

    /// <summary>Whether bounties and rewards from encounters and retaken sectors count and are limited.</summary>
    public static readonly CVarDef<bool> Bounties =
        CVarDef.Create("wg.allowance.bounties", true, CVar.SERVERONLY);

    /// <summary>Whether the reward for breaking a Monolith fragment counts and is limited.</summary>
    public static readonly CVarDef<bool> Fragments =
        CVarDef.Create("wg.allowance.fragments", true, CVar.SERVERONLY);

    /// <summary>Thalers an account is paid in full in a round, and how many more at the second share. 0 sets no limit.</summary>
    public static readonly CVarDef<int> PlayerStep =
        CVarDef.Create("wg.allowance.player_step", 2_000_000, CVar.SERVERONLY);

    /// <summary>What each member who was active in a crew this round adds to its step.</summary>
    public static readonly CVarDef<int> CrewStepPerMember =
        CVarDef.Create("wg.allowance.crew_step_per_member", 1_500_000, CVar.SERVERONLY);

    /// <summary>A crew's step at the least, however few were active. 0 sets no limit on crews.</summary>
    public static readonly CVarDef<int> CrewStepMin =
        CVarDef.Create("wg.allowance.crew_step_min", 3_000_000, CVar.SERVERONLY);

    /// <summary>A crew's step at the most, however many were active.</summary>
    public static readonly CVarDef<int> CrewStepMax =
        CVarDef.Create("wg.allowance.crew_step_max", 12_000_000, CVar.SERVERONLY);

    /// <summary>The share paid past the first step, for as many thalers again.</summary>
    public static readonly CVarDef<float> SecondShare =
        CVarDef.Create("wg.allowance.second_share", 0.5f, CVar.SERVERONLY);

    /// <summary>The share paid past the second step.</summary>
    public static readonly CVarDef<float> LastShare =
        CVarDef.Create("wg.allowance.last_share", 0.1f, CVar.SERVERONLY);

    /// <summary>Minutes a member has to play in a crew, alive and at the keyboard, before they add to its step.</summary>
    public static readonly CVarDef<int> ActiveMinutes =
        CVarDef.Create("wg.allowance.active_minutes", 10, CVar.SERVERONLY);

    /// <summary>For how many minutes after somebody left a crew what they sell still counts for it.</summary>
    public static readonly CVarDef<int> LeaveMinutes =
        CVarDef.Create("wg.allowance.leave_minutes", 30, CVar.SERVERONLY);
}
