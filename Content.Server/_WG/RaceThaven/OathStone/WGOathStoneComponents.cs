using Content.Shared._WG.RaceThaven.OathStone;
using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceThaven.OathStone;

/// <summary>Carves promises into rocks. One that someone else marked becomes a Mood of the carver's.</summary>
[RegisterComponent, Access(typeof(WGOathStoneSystem))]
public sealed partial class WGOathCarverComponent : Component
{
    [DataField]
    public EntProtoId Stone = "WGThavenOathStone";

    [DataField]
    public TimeSpan CarveTime = TimeSpan.FromSeconds(15);

    /// <summary>The most characters a promise has.</summary>
    [DataField]
    public int MaxLength = 200;

    /// <summary>The most oaths held at once.</summary>
    [DataField]
    public int MaxOaths = 2;

    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGThavenOathOffer";

    /// <summary>How long the other person has to answer.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(45);

    /// <summary>How close the other person has to be, in tiles.</summary>
    [DataField]
    public float Range = 2f;

    /// <summary>What is being carved right now.</summary>
    [ViewVariables]
    public string? Words;

    /// <summary>The stone each person was last asked to mark.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, EntityUid> Offers = new();
}

/// <summary>
/// A promise in stone. What it says is made of data fields, so it still reads the same after a deposit box or a saved ship.
/// Who may settle it isn't, so an oath stored away stays open for good.
/// </summary>
[RegisterComponent, Access(typeof(WGOathStoneSystem))]
public sealed partial class WGOathStoneComponent : Component
{
    [DataField]
    public string Words = string.Empty;

    /// <summary>The one who promised, as they looked when they carved it.</summary>
    [DataField]
    public string Carver = string.Empty;

    /// <summary>The other one, as they looked when they set their mark.</summary>
    [DataField]
    public string Marker = string.Empty;

    [DataField]
    public WGOathState State = WGOathState.Carved;

    /// <summary>When it was declared kept or broken, as the stone says it.</summary>
    [DataField]
    public string Settled = string.Empty;

    /// <summary>Whether the one who promised declared it, and not the other.</summary>
    [DataField]
    public bool SettledByCarver;

    [ViewVariables]
    public EntityUid? CarverPerson;

    [ViewVariables]
    public EntityUid? MarkerPerson;

    /// <summary>The carver's Mood that this oath is.</summary>
    [ViewVariables]
    public int MoodId;
}
