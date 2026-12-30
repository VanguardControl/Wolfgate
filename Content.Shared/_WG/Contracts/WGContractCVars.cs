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

    /// <summary>
    /// How many delivery orders of one kind a lone player can fill before they have to wait for the next, and one more for each
    /// crewmate. 0 sets no limit.
    /// </summary>
    public static readonly CVarDef<int> RestockOrders =
        CVarDef.Create("wg.contracts.restock_orders", 4, CVar.SERVERONLY);

    /// <summary>Minutes until one filled delivery order opens again. 0 sets no limit.</summary>
    public static readonly CVarDef<float> RestockMinutes =
        CVarDef.Create("wg.contracts.restock_minutes", 30f, CVar.SERVERONLY);
}
