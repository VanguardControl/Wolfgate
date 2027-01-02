using System.Numerics;
using Content.Shared.Whitelist;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.News;

/// <summary>One of the Shard's people who notices visitors, and what it makes of each it has noticed.</summary>
[RegisterComponent, Access(typeof(WGCathedralNewsSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGWatcherComponent : Component
{
    /// <summary>Its eyes are always open, and it asks before it strikes.</summary>
    [DataField]
    public bool Beadle;

    /// <summary>What it makes of each visitor, 0 to 100, by <see cref="WGSuspicion"/>.</summary>
    [ViewVariables]
    public readonly Dictionary<EntityUid, float> Known = new();

    /// <summary>It has pointed at this one already.</summary>
    [ViewVariables]
    public readonly HashSet<EntityUid> Pointed = new();

    /// <summary>What it takes from a visitor's hand, and who has given it something already.</summary>
    [DataField]
    public EntityWhitelist? Takes;

    [ViewVariables]
    public readonly HashSet<EntityUid> Given = new();

    /// <summary>The others have come upon it where it lay.</summary>
    [ViewVariables]
    public bool Found;
}

/// <summary>On a player who has set foot on the Shard and isn't of the Choir, on the vehicle they are in, and on a gun that has shot there by itself: what its people see and hear of them.</summary>
[RegisterComponent, Access(typeof(WGCathedralNewsSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralVisitorComponent : Component
{
    /// <summary>The name of the place that is kept for them.</summary>
    [ViewVariables]
    public string Kept = string.Empty;

    /// <summary>The kept place is their own: this character has died before.</summary>
    [ViewVariables]
    public bool Own;

    [ViewVariables]
    public WGConduct Conduct;

    /// <summary>It is a vehicle or a gun and nobody can ask it for a name.</summary>
    [ViewVariables]
    public bool Mute;

    /// <summary>Nobody asks it anything: it is a vehicle, a gun or an animal.</summary>
    public bool Unasked => Mute || (Conduct & WGConduct.Animal) != 0;

    /// <summary>When they set foot on it.</summary>
    [ViewVariables]
    public TimeSpan Came;

    /// <summary>When they last spoke so that it counted, moved on a stroke, and were last called by the name kept for them.</summary>
    public TimeSpan Spoke;
    public long Stroke = -1;

    /// <summary>Shots of theirs that haven't been counted as noise yet, and until when more of them are the same burst.</summary>
    public int Shots;
    public TimeSpan HeardShots;

    /// <summary>The breath in which they last came in with their part.</summary>
    public long Hummed = -1;
    public TimeSpan Called;

    /// <summary>The call that was put to them and waits for its other half, until when, and who put it.</summary>
    public int? Asked;
    public TimeSpan AskedUntil;
    public EntityUid AskedBy;

    /// <summary>The most anybody makes of them now.</summary>
    [ViewVariables]
    public float Worst;

    /// <summary>The least that is made of them where they are, for whoever sees them.</summary>
    [ViewVariables]
    public float Least;

    /// <summary>Until when one of the Shard's people speaks for them.</summary>
    [ViewVariables]
    public TimeSpan Vouched;

    /// <summary>The Sultan's hymn carries to them, and they are so near it that nobody strikes them while their hands are empty.</summary>
    [ViewVariables]
    public bool Hymn, Spared;

    /// <summary>The song doesn't carry to where they are, for that reason or another.</summary>
    [ViewVariables]
    public bool Quiet;

    /// <summary>They are behind the door of a cell that is locked or bolted. Nobody looks for anybody there.</summary>
    [ViewVariables]
    public bool Behind;

    /// <summary>From how many tiles they can be seen where they hide. Null while they don't.</summary>
    [ViewVariables]
    public float? Hides;

    /// <summary>Whoever is after them saw them hide, or has found them since.</summary>
    [ViewVariables]
    public bool Found;

    /// <summary>The most anybody can make of them for what they do now, short of violence.</summary>
    [ViewVariables]
    public float Cap = WGSuspicion.Most;

    /// <summary>They have washed at the font: there is no place kept for them, and nobody has a name for them.</summary>
    [ViewVariables]
    public bool Nameless;

    /// <summary>They have been told once that they are hunted.</summary>
    public bool Told;

    /// <summary>Until when no beadle tells them again that there is no hurry.</summary>
    public TimeSpan Hurries;
}

/// <summary>On somebody who has been to the Shard: the place that is kept for them there, for as long as they live.</summary>
[RegisterComponent, Access(typeof(WGCathedralNewsSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGPlaceKeptComponent : Component
{
    [ViewVariables]
    public string Name = string.Empty;

    /// <summary>The whole of it, as it is on the Wall. Empty if it is nobody's who is on it.</summary>
    [ViewVariables]
    public string Whole = string.Empty;

    [ViewVariables]
    public bool Own;

    /// <summary>When this visit of theirs began, and when they were last on any level of the world.</summary>
    [ViewVariables]
    public TimeSpan Came, Last;
}

/// <summary>Something of the Shard's that can be broken: everybody near hears it, and whoever struck it is blamed.</summary>
[RegisterComponent, Access(typeof(WGCathedralNewsSystem))]
public sealed partial class WGHeardBreakingComponent : Component
{
    /// <summary>Who struck it last, and when.</summary>
    [ViewVariables]
    public EntityUid? By;

    [ViewVariables]
    public TimeSpan At;
}

/// <summary>Raised broadcast when a visitor makes themselves heard: what it is worth to whoever hears it, and how many tiles off that is.</summary>
[ByRefEvent]
public readonly record struct WGCathedralHeardEvent(EntityUid Mob, float Amount, float Reach);

/// <summary>Raised broadcast at a loud noise on the Shard's ground, in the garrison's count.</summary>
[ByRefEvent]
public readonly record struct WGCathedralNoiseEvent(EntityUid Ground, Vector2 At, float Amount);

/// <summary>On a pilgrim who carries the news of a visitor to the nearest beadles, or to the bell.</summary>
[RegisterComponent, Access(typeof(WGCathedralNewsSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGRunnerComponent : Component
{
    [ViewVariables]
    public EntityUid Visitor;

    /// <summary>Where the visitor was when somebody pointed.</summary>
    [ViewVariables]
    public EntityCoordinates Saw;

    /// <summary>Where they run to, and the squad they hope to meet there; the Belfry's door when null.</summary>
    [ViewVariables]
    public EntityCoordinates To;

    [ViewVariables]
    public int? Squad;

    /// <summary>They have come to the Belfry, and the bell is rung then.</summary>
    [ViewVariables]
    public TimeSpan? Rings;

    public TimeSpan NextCry;
    public int Revision;

    /// <summary>Seconds that somebody has stood in their way.</summary>
    [ViewVariables]
    public float Blocked;
}

/// <summary>On a pilgrim who was stopped on the way to tell. Until then they sit where they are and notice nothing.</summary>
[RegisterComponent, Access(typeof(WGCathedralNewsSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGShakenComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}
