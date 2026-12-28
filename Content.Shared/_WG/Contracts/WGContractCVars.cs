using Robust.Shared.Configuration;

namespace Content.Shared._WG.Contracts;

/// <summary>Settings for contracts.</summary>
[CVarDefs]
public sealed class WGContractCVars
{
    /// <summary>
    /// Whether the board offers this player the stories meant for new players. Off withdraws any chapter of them still
    /// waiting on the board; the player's place in them is kept. Replicated so the server can read it.
    /// </summary>
    public static readonly CVarDef<bool> NewcomerStories =
        CVarDef.Create("wg.contracts.newcomer_stories", true, CVar.ARCHIVE | CVar.CLIENT | CVar.REPLICATED);

    /// <summary>Whether delivery contracts of one kind pay less the more of them an account or its crew did this round.</summary>
    public static readonly CVarDef<bool> RepeatFalloff =
        CVarDef.Create("wg.contracts.repeat_falloff", true, CVar.SERVERONLY);

    /// <summary>How many delivery contracts of one kind pay in full.</summary>
    public static readonly CVarDef<int> RepeatFree =
        CVarDef.Create("wg.contracts.repeat_free", 3, CVar.SERVERONLY);

    /// <summary>The share of the pay each further one takes off.</summary>
    public static readonly CVarDef<float> RepeatStep =
        CVarDef.Create("wg.contracts.repeat_step", 0.15f, CVar.SERVERONLY);

    /// <summary>The least share a repeated delivery contract pays.</summary>
    public static readonly CVarDef<float> RepeatLeast =
        CVarDef.Create("wg.contracts.repeat_least", 0.25f, CVar.SERVERONLY);
}
