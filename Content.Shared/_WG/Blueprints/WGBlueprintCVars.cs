using Robust.Shared.Configuration;

namespace Content.Shared._WG.Blueprints;

/// <summary>Settings for pattern hunts and for what points buy beside them. None of them matters while hunts are off.</summary>
[CVarDefs]
public sealed class WGBlueprintCVars
{
    /// <summary>Whether technology is recovered by pattern hunts. Off, points research works as it did before, old window included.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.blueprints.enabled", true, CVar.SERVERONLY);

    /// <summary>The fee for a Recovered hunt.</summary>
    public static readonly CVarDef<int> FeeRecovered =
        CVarDef.Create("wg.blueprints.fee_recovered", 5000, CVar.SERVERONLY);

    /// <summary>The fee for a Lost hunt.</summary>
    public static readonly CVarDef<int> FeeLost =
        CVarDef.Create("wg.blueprints.fee_lost", 15000, CVar.SERVERONLY);

    /// <summary>The fee for a Forgotten hunt.</summary>
    public static readonly CVarDef<int> FeeForgotten =
        CVarDef.Create("wg.blueprints.fee_forgotten", 40000, CVar.SERVERONLY);

    /// <summary>The largest share of a Lost or Forgotten fee research points may pay; a bank pays the rest.</summary>
    public static readonly CVarDef<float> PointsShare =
        CVarDef.Create("wg.blueprints.points_share", 0.5f, CVar.SERVERONLY);

    /// <summary>Minutes between the end of a hunt and the next one from the same server or ship.</summary>
    public static readonly CVarDef<float> WaitMinutes =
        CVarDef.Create("wg.blueprints.wait_minutes", 5f, CVar.SERVERONLY);

    /// <summary>Minutes a crew has to reach its site.</summary>
    public static readonly CVarDef<float> ArriveMinutes =
        CVarDef.Create("wg.blueprints.arrive_minutes", 30f, CVar.SERVERONLY);

    /// <summary>Minutes a crew has to find its shards once one of them has been at the site.</summary>
    public static readonly CVarDef<float> SearchMinutes =
        CVarDef.Create("wg.blueprints.search_minutes", 45f, CVar.SERVERONLY);

    /// <summary>Minutes a hunt runs on once no shard is left at its site; then its server is free, and shards already taken stay good.</summary>
    public static readonly CVarDef<float> ReturnMinutes =
        CVarDef.Create("wg.blueprints.return_minutes", 30f, CVar.SERVERONLY);

    /// <summary>Most derelicts placed in space for hunts at once; 0 for none, so hunts only go to worlds.</summary>
    public static readonly CVarDef<int> SpaceSites =
        CVarDef.Create("wg.blueprints.space_sites", 4, CVar.SERVERONLY);

    /// <summary>Whether a round without worlds still hunts, on derelicts alone. Off, points research takes over in such a round.</summary>
    public static readonly CVarDef<bool> SpaceOnly =
        CVarDef.Create("wg.blueprints.space_only", false, CVar.SERVERONLY);

    /// <summary>The chance a hunt goes to a derelict in space while a world has a free site too.</summary>
    public static readonly CVarDef<float> SpaceChance =
        CVarDef.Create("wg.blueprints.space_chance", 0.25f, CVar.SERVERONLY);

    /// <summary>Whether Lost and Forgotten sites on worlds are given guards when a hunt takes them.</summary>
    public static readonly CVarDef<bool> Guards =
        CVarDef.Create("wg.blueprints.guards", true, CVar.SERVERONLY);

    /// <summary>Whether a Forgotten hunt is announced to the sector.</summary>
    public static readonly CVarDef<bool> PublicSignal =
        CVarDef.Create("wg.blueprints.public_signal", true, CVar.SERVERONLY);

    /// <summary>Minutes from the start of a Forgotten hunt to its public signal.</summary>
    public static readonly CVarDef<float> SignalMinutes =
        CVarDef.Create("wg.blueprints.signal_minutes", 10f, CVar.SERVERONLY);

    /// <summary>Most shards fully opened artifacts give up for one ship or station in a round; 0 for none.</summary>
    public static readonly CVarDef<int> ArtifactShards =
        CVarDef.Create("wg.blueprints.artifact_shards", 3, CVar.SERVERONLY);

    /// <summary>The most points one anomaly gives a normal vessel; an experimental one doubles it.</summary>
    public static readonly CVarDef<int> AnomalyLimit =
        CVarDef.Create("wg.blueprints.anomaly_limit", 50000, CVar.SERVERONLY);

    /// <summary>Minutes into the round when technology starts to get cheaper for everybody.</summary>
    public static readonly CVarDef<float> PriceDropStart =
        CVarDef.Create("wg.blueprints.price_drop_start_minutes", 60f, CVar.SERVERONLY);

    /// <summary>Minutes into the round when it has got as cheap as the round makes it.</summary>
    public static readonly CVarDef<float> PriceDropEnd =
        CVarDef.Create("wg.blueprints.price_drop_end_minutes", 150f, CVar.SERVERONLY);

    /// <summary>The share of its list price a technology costs from then on.</summary>
    public static readonly CVarDef<float> PriceRoundLowest =
        CVarDef.Create("wg.blueprints.price_round_lowest", 0.4f, CVar.SERVERONLY);

    /// <summary>The share of its list price a technology loses for each other ship or station that has bought it this round.</summary>
    public static readonly CVarDef<float> PriceBuyerCut =
        CVarDef.Create("wg.blueprints.price_buyer_cut", 0.2f, CVar.SERVERONLY);

    /// <summary>The lowest share of a list price other buyers bring it down to.</summary>
    public static readonly CVarDef<float> PriceBuyersLowest =
        CVarDef.Create("wg.blueprints.price_buyers_lowest", 0.4f, CVar.SERVERONLY);

    /// <summary>The lowest share of a list price a technology ever costs, all cuts together.</summary>
    public static readonly CVarDef<float> PriceLowest =
        CVarDef.Create("wg.blueprints.price_lowest", 0.25f, CVar.SERVERONLY);

    /// <summary>A faction with this many members online or fewer gets the whole cut for a small crew.</summary>
    public static readonly CVarDef<int> CrewSmall =
        CVarDef.Create("wg.blueprints.crew_small", 4, CVar.SERVERONLY);

    /// <summary>A faction with this many members online or more gets none.</summary>
    public static readonly CVarDef<int> CrewFull =
        CVarDef.Create("wg.blueprints.crew_full", 12, CVar.SERVERONLY);

    /// <summary>The share of prices and fees the smallest faction crew pays, and of guards it meets.</summary>
    public static readonly CVarDef<float> CrewLowest =
        CVarDef.Create("wg.blueprints.crew_lowest", 0.5f, CVar.SERVERONLY);

    /// <summary>Minutes a faction's highest number of members online counts, so logging off for a moment makes nothing cheaper.</summary>
    public static readonly CVarDef<float> CrewMinutes =
        CVarDef.Create("wg.blueprints.crew_minutes", 30f, CVar.SERVERONLY);
}
