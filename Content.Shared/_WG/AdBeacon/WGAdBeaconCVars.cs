using Robust.Shared.Configuration;

namespace Content.Shared._WG.AdBeacon;

/// <summary>Tuning for ad beacons, replicated so the client shows the price the server charges.</summary>
[CVarDefs]
public sealed class WGAdBeaconCVars
{
    /// <summary>Thalers for each base character, whitespace not counted, before the range multiplier.</summary>
    public static readonly CVarDef<float> PricePerCharacter =
        CVarDef.Create("wg.ad_beacon.price_per_character", 1f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Characters an advert gets at the base price. Any after these cost the extra price.</summary>
    public static readonly CVarDef<int> BaseCharacters =
        CVarDef.Create("wg.ad_beacon.base_characters", 50, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Thalers for each character past the base ones.</summary>
    public static readonly CVarDef<float> PricePerExtraCharacter =
        CVarDef.Create("wg.ad_beacon.price_per_extra_character", 5f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most thalers a beacon holds.</summary>
    public static readonly CVarDef<int> MaxCash =
        CVarDef.Create("wg.ad_beacon.max_cash", 50000, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Longest advert text, in characters.</summary>
    public static readonly CVarDef<int> MaxTextLength =
        CVarDef.Create("wg.ad_beacon.max_text_length", 200, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Metres an advert reaches ships at the base price, and the least it can be set to.</summary>
    public static readonly CVarDef<float> ShipRange =
        CVarDef.Create("wg.ad_beacon.ship_range", 500f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Farthest an advert can reach ships, in metres.</summary>
    public static readonly CVarDef<float> ShipRangeMax =
        CVarDef.Create("wg.ad_beacon.ship_range_max", 3000f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Price multiplier at the farthest ship range. It rises evenly from 1 at the base range.</summary>
    public static readonly CVarDef<float> ShipRangeMultiplierMax =
        CVarDef.Create("wg.ad_beacon.ship_range_multiplier_max", 3f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Seconds before an advertiser can reach the same ship again.</summary>
    public static readonly CVarDef<float> Cooldown =
        CVarDef.Create("wg.ad_beacon.cooldown", 900f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Seconds a ship gets between adverts from all beacons together.</summary>
    public static readonly CVarDef<float> RecipientGap =
        CVarDef.Create("wg.ad_beacon.recipient_gap", 60f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>How far out a ship has to go to count as having left, as a multiple of the range.</summary>
    public static readonly CVarDef<float> LeaveMultiplier =
        CVarDef.Create("wg.ad_beacon.leave_multiplier", 1.25f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>How long Block Ads stays on.</summary>
    public static readonly TimeSpan BlockAdsDuration = TimeSpan.FromHours(2);
}
