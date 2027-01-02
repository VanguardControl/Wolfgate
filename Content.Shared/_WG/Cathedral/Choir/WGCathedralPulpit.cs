using Content.Shared._WG.Cathedral.Land;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Choir;

[Serializable, NetSerializable]
public enum WGCathedralPulpitUiKey : byte
{
    Key,
}

/// <summary>What is known at the pulpit: what the world was told, and never where a visitor is now.</summary>
[Serializable, NetSerializable]
public sealed class WGCathedralPulpitState(List<WGPulpitChapel> chapels, int beadles, int mustered, int seated, int seats, List<WGPulpitNoise> noises, TimeSpan next, TimeSpan? sermon, bool preached,
    TimeSpan? calledIn, TimeSpan nextCall)
    : BoundUserInterfaceState
{
    public readonly List<WGPulpitChapel> Chapels = chapels;

    /// <summary>Beadles on their feet, and as many as there were.</summary>
    public readonly int Beadles = beadles, Mustered = mustered;

    /// <summary>Pews that are filled, of so many.</summary>
    public readonly int Seated = seated, Seats = seats;

    public readonly List<WGPulpitNoise> Noises = noises;

    /// <summary>When the squads can next be sent.</summary>
    public readonly TimeSpan Next = next;

    /// <summary>Until when whoever preaches is heard in the sector; null while nobody does.</summary>
    public readonly TimeSpan? Sermon = sermon;

    /// <summary>There has been a sermon this rising, or the world is under.</summary>
    public readonly bool Preached = preached;

    /// <summary>Until when the world's people are called in; null while they walk about.</summary>
    public readonly TimeSpan? CalledIn = calledIn;

    /// <summary>When they can next be called in.</summary>
    public readonly TimeSpan NextCall = nextCall;
}

/// <summary>One chapel, as the pulpit shows it.</summary>
[Serializable, NetSerializable]
public record struct WGPulpitChapel(WGCathedralChapelKind Kind, WGPulpitChapelState State, int Left, int Parts);

[Serializable, NetSerializable]
public enum WGPulpitChapelState : byte
{
    Stands,
    Turned,
    Broken,
}

/// <summary>A place something was heard at: near which chapel, or the church when null, and how loud.</summary>
[Serializable, NetSerializable]
public record struct WGPulpitNoise(WGCathedralChapelKind? Near, float Amount);

/// <summary>Sends the idle squads to a chapel, or to the church when null. Half of them if they are to search.</summary>
[Serializable, NetSerializable]
public sealed class WGPulpitSendMessage(WGCathedralChapelKind? to, bool search) : BoundUserInterfaceMessage
{
    public readonly WGCathedralChapelKind? To = to;
    public readonly bool Search = search;
}

/// <summary>Calls the world's people in, or lets them out again.</summary>
[Serializable, NetSerializable]
public sealed class WGPulpitCallInMessage : BoundUserInterfaceMessage;

/// <summary>Begins the sermon.</summary>
[Serializable, NetSerializable]
public sealed class WGPulpitPreachMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public enum WGChapterTableUiKey : byte
{
    Key,
}

/// <summary>The next rising as it lies on the Chapter House's table. Sent to each reader, for not all of them see the same.</summary>
[Serializable, NetSerializable]
public sealed class WGChapterTableState(List<WGChapterPlace> places, List<string> feasts, WGChapterPlan plan, WGChapterPlan? proposed, string? by, TimeSpan until, bool mayPlan, bool under, bool torn)
    : BoundUserInterfaceMessage
{
    /// <summary>The worlds it can rise near.</summary>
    public readonly List<WGChapterPlace> Places = places;

    /// <summary>The feasts it can keep, by prototype.</summary>
    public readonly List<string> Feasts = feasts;

    /// <summary>What has been settled, and what somebody has put forward, who, and until when another can agree.</summary>
    public readonly WGChapterPlan Plan = plan;
    public readonly WGChapterPlan? Proposed = proposed;
    public readonly string? By = by;
    public readonly TimeSpan Until = until;

    /// <summary>Whoever looks at it may plan. Anybody else only reads.</summary>
    public readonly bool MayPlan = mayPlan;

    /// <summary>The world is under, and what is settled counts for its next rising.</summary>
    public readonly bool Under = under;

    /// <summary>Somebody has torn it up. It is put together again once the world is under.</summary>
    public readonly bool Torn = torn;
}

/// <summary>A world of the sector, and where it is from the sector's middle.</summary>
[Serializable, NetSerializable]
public record struct WGChapterPlace(string Name, float X, float Y);

/// <summary>The world the next rising is to be near, by name, and the feast it keeps; null for wherever and whatever it likes.</summary>
[Serializable, NetSerializable]
public record struct WGChapterPlan(string? World, string? Feast);

/// <summary>The window is open and can be told what lies on the table. Anything sent before that is lost.</summary>
[Serializable, NetSerializable]
public sealed class WGChapterReadMessage : BoundUserInterfaceMessage;

/// <summary>Puts a plan forward, or agrees to the one that lies there if it is the same.</summary>
[Serializable, NetSerializable]
public sealed class WGChapterPlanMessage(WGChapterPlan plan) : BoundUserInterfaceMessage
{
    public readonly WGChapterPlan Plan = plan;
}

[Serializable, NetSerializable]
public enum WGChapterTableVisuals : byte
{
    /// <summary>How the chart lies there: <see cref="WGChapterChart"/>.</summary>
    Chart,
}

[Serializable, NetSerializable]
public enum WGChapterChart : byte
{
    Bare,
    Pinned,
    Torn,
}

/// <summary>Somebody has had long enough to tear the chart up.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTearChartDoAfterEvent : SimpleDoAfterEvent;

/// <summary>One of the Choir has prayed at the altar for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCathedralPrayDoAfterEvent : SimpleDoAfterEvent;
