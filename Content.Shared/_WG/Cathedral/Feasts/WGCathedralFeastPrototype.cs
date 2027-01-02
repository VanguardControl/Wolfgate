using System.Linq;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared.Weather;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Cathedral.Feasts;

/// <summary>One feast: how that rising differs from an ordinary one. Anything left out is unchanged.</summary>
[Prototype("wgCathedralFeast")]
public sealed partial class WGCathedralFeastPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>The sentence that goes with the warning. It says the rule, so that a crew can plan by it.</summary>
    [DataField(required: true)]
    public LocId Announce;

    /// <summary>What whoever sets foot on it is told.</summary>
    [DataField(required: true)]
    public LocId Arrive;

    /// <summary>The colour of the light in the church's and the chapels' windows.</summary>
    [DataField(required: true)]
    public Color Colour;

    /// <summary>Whether the first rising of a round may keep it.</summary>
    [DataField]
    public bool First = true;

    /// <summary>What everyone has with them. A visitor in a robe who hasn't is looked at twice.</summary>
    [DataField]
    public WGFeastWorn Worn;

    /// <summary>What everyone has in their hands instead as it is sung. With nothing here it is what it is.</summary>
    [DataField]
    public List<PrototypeLayerData> WornSung = new();

    /// <summary>What the ash is as it is sung.</summary>
    [DataField]
    public Color AshSung = Color.FromHex("#e2cf96");

    /// <summary>What stands by the road for whatever is left by the lamps.</summary>
    [DataField]
    public EntProtoId? Table;

    /// <summary>Everybody who has ever hurt them is on a wall, and not only the worst.</summary>
    [DataField]
    public bool AllFaces;

    /// <summary>Nobody sings, nobody speaks, and the stroke has no sound.</summary>
    [DataField]
    public bool Mute;

    /// <summary>What a word aloud adds to suspicion, and the tiles from which it is heard, if not what they always are.</summary>
    [DataField]
    public float? Word;

    [DataField]
    public float? WordReach;

    /// <summary>Every lamp and window of the world's own is out, the beadles' lanterns too, and nothing shines from below.</summary>
    [DataField]
    public bool Dark;

    /// <summary>The light of the sky, if not its own.</summary>
    [DataField]
    public Color? Sky;

    /// <summary>The stones go up with the first breath and don't come down.</summary>
    [DataField]
    public bool StonesUp;

    /// <summary>The dead are up in the graveyards, and every sarcophagus in the crypts opens before anybody is near it.</summary>
    [DataField]
    public bool DeadWalk;

    /// <summary>The ash goes out with the wind and isn't called home.</summary>
    [DataField]
    public bool AshStays;

    /// <summary>What falls all evening, if not what always does.</summary>
    [DataField]
    public ProtoId<WeatherPrototype>? Weather;

    /// <summary>How many of the squads are out.</summary>
    [DataField]
    public float Patrols = 1f;

    /// <summary>How fast suspicion fades, how much a right answer takes off it, and how far they see.</summary>
    [DataField]
    public float Fades = 1f;

    [DataField]
    public float Answers = 1f;

    [DataField]
    public float Sight = 1f;

    /// <summary>Tiles from which a light in somebody's hand is seen, if it is seen at all.</summary>
    [DataField]
    public float LightSeen;

    /// <summary>The doors ask no Toll.</summary>
    [DataField]
    public bool TollFree;

    /// <summary>A covered face counts as a robe.</summary>
    [DataField]
    public bool MaskIsRobe;

    /// <summary>What the beadles want to hear.</summary>
    [DataField]
    public WGFeastChallenge Challenge = WGFeastChallenge.Kept;

    /// <summary>The names on the stones are alight.</summary>
    [DataField]
    public bool NamesLit;

    /// <summary>What is left by the lamps. Whoever takes any of it is a thief, and whoever gives something is done a good turn.</summary>
    [DataField]
    public List<EntProtoId> Gifts = new();
}

/// <summary>What each of the Shard's people has with them for a feast.</summary>
public enum WGFeastWorn : byte
{
    None,

    /// <summary>One hand held over the mouth.</summary>
    Hand,

    /// <summary>A paper face.</summary>
    Mask,

    /// <summary>A bowl with a stub of candle burning in it.</summary>
    Bowl,
}

/// <summary>What a beadle's question wants for an answer.</summary>
public enum WGFeastChallenge : byte
{
    /// <summary>The name of the place that is kept for whoever is asked.</summary>
    Kept,

    /// <summary>Nothing: nobody is asked.</summary>
    None,

    /// <summary>Their own name.</summary>
    Own,
}

/// <summary>Which feast a rising keeps. Pure functions.</summary>
public static class WGCathedralFeast
{
    /// <summary>The next feast: the chosen one, else one not kept this round or just before it, else one not kept this round, else any but the last.</summary>
    public static string? Next(IReadOnlyDictionary<string, bool> feasts, IReadOnlyList<string> kept, string? chosen, int seed, IReadOnlyList<string>? before = null)
    {
        if (chosen != null && feasts.ContainsKey(chosen))
            return chosen;

        var left = feasts.Keys.Where(feast => !kept.Contains(feast) && before?.Contains(feast) != true && (kept.Count > 0 || feasts[feast])).ToList();
        if (left.Count == 0)
            left = feasts.Keys.Where(feast => !kept.Contains(feast) && (kept.Count > 0 || feasts[feast])).ToList();
        if (left.Count == 0)
            left = feasts.Keys.Where(feast => feasts.Count == 1 || kept.Count == 0 || feast != kept[^1]).ToList();
        if (left.Count == 0)
            return null;

        left.Sort(StringComparer.Ordinal);
        return left[(int) ((uint) seed % (uint) left.Count)];
    }

    /// <summary>The feast that is kept on a level now, or null on an ordinary evening.</summary>
    public static WGCathedralFeastPrototype? On(WGCathedralLayerComponent? layer, IPrototypeManager prototypes)
    {
        return layer?.Feast is { } feast && prototypes.TryIndex(feast, out var found) ? found : null;
    }
}
