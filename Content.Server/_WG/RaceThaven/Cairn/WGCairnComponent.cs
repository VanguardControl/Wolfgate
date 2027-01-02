namespace Content.Server._WG.RaceThaven.Cairn;

/// <summary>A stack of rocks with the names of those who laid them, as they looked at the time.</summary>
[RegisterComponent, Access(typeof(WGCairnSystem))]
public sealed partial class WGCairnComponent : Component
{
    /// <summary>How many rocks it is built from.</summary>
    [DataField]
    public int BaseStones = 5;

    /// <summary>How many it can grow to.</summary>
    [DataField]
    public int MaxStones = 12;

    /// <summary>From how many on it looks taller.</summary>
    [DataField]
    public int MiddleStones = 8;

    [DataField]
    public string Builder = string.Empty;

    /// <summary>A name for each rock laid on top since.</summary>
    [DataField]
    public List<string> Added = new();

    /// <summary>Everyone who has laid a rock here this round. One each.</summary>
    [ViewVariables]
    public HashSet<EntityUid> People = new();
}
