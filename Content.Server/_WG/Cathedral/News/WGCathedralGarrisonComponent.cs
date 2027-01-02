using System.Numerics;
using Content.Server._WG.Cathedral.Prisoners;

namespace Content.Server._WG.Cathedral.News;

/// <summary>How far a squad that was sent somewhere has got.</summary>
public enum WGErrandStage : byte
{
    /// <summary>On its way. With nobody near to see them they have no bodies, and only a time at which they come.</summary>
    March,

    /// <summary>A few tiles short of the place, where they wait for the bell.</summary>
    Stand,

    /// <summary>They have gone in, and look about them.</summary>
    In,
}

/// <summary>Where a squad was sent, in the ground's own frame, and how far it has got.</summary>
public sealed class WGBeadleErrand
{
    public Vector2 To;
    public Vector2 From;

    /// <summary>Somebody told them of a visitor there, so whoever they find there is asked at once.</summary>
    public bool Told;

    public WGErrandStage Stage;

    /// <summary>When they come, go in or have looked for long enough, by the stage.</summary>
    public TimeSpan Due;

    /// <summary>Where they stand until the bell, once that has been chosen.</summary>
    public Vector2? Short;

    /// <summary>Where they come into view if nobody looks there, for a squad that was called: it is there in seconds, and waits for no bell.</summary>
    public Vector2? Door;

    /// <summary>They were told to search round about, and don't wait for any bell.</summary>
    public WGBeadleSearch? Search;
}

/// <summary>A squad's part of a search: from the middle outwards, each squad its own way round.</summary>
public sealed class WGBeadleSearch
{
    public Vector2 Middle;
    public Angle Angle;

    /// <summary>How many places they have been to, the middle among them.</summary>
    public int Leg;

    public TimeSpan Until;
}

/// <summary>The question one squad has put to one visitor.</summary>
public sealed class WGChallenge
{
    public EntityUid Visitor;
    public EntityUid Asker;
    public Vector2 At;
    public TimeSpan Until;

    /// <summary>They have been asked a second time.</summary>
    public bool Again;

    /// <summary>They walked off without a word.</summary>
    public bool Moved;
}

/// <summary>Whom a squad is taking to the Cells, and how far they have got.</summary>
public sealed class WGTaking
{
    public required EntityUid Who;
    public required WGCell Cell;

    /// <summary>The beadle who has them over a shoulder.</summary>
    public EntityUid? By;

    /// <summary>The wheelchair they were lifted from. The others see that it comes along.</summary>
    public EntityUid? Chair;

    /// <summary>Since when they have been after them, since when they have carried them, and when they are next told where to go.</summary>
    public TimeSpan Since, Lifted, Next;
}

/// <summary>One squad of beadles: what it has been told to do, and whom it has asked.</summary>
public sealed class WGBeadleSquad
{
    public int Index;

    /// <summary>The squad's order, while its people think for themselves; null while they walk their round.</summary>
    public EntityUid? Order;

    public WGBeadleErrand? Errand;
    public WGChallenge? Question;
    public WGTaking? Taking;

    /// <summary>When each visitor was last asked, and until when each is let by.</summary>
    public readonly Dictionary<EntityUid, TimeSpan> Asked = new(), Passed = new();

    /// <summary>The player of the Choir they go with, until when, and where they stand if they were told to hold.</summary>
    public EntityUid? Leader;
    public TimeSpan Until, NextLed;
    public Vector2? Holds;

    /// <summary>Where they were last told to come to, and when.</summary>
    public Vector2? LedTo;
    public TimeSpan LedSince;

    /// <summary>Whoever carries the Sultan's hymn that they walk beside, where that was when they last looked, and when one of them next says something to it.</summary>
    public EntityUid? Hymn;
    public Vector2 HymnAt;
    public TimeSpan NextWord;

    /// <summary>When it last saw somebody it hunts, or was hurt or shot at by them; null once that is over.</summary>
    public TimeSpan? Met;

    /// <summary>When something last troubled them, and when they next look for somebody who is down.</summary>
    public TimeSpan Troubled, NextTake;

    /// <summary>When they will all step back into their round, at the spots they stand on.</summary>
    public TimeSpan? FallIn;
}

/// <summary>On the Shard's ground: its beadles, and what they have heard of late and where.</summary>
[RegisterComponent, Access(typeof(WGCathedralGarrisonSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralGarrisonComponent : Component
{
    public readonly List<WGBeadleSquad> Squads = new();

    /// <summary>How loud it has been in each square of the ground, and where in it last.</summary>
    [ViewVariables]
    public readonly Dictionary<Vector2i, (float Amount, Vector2 At)> Noise = new();

    /// <summary>What will be heard again across the world, and when.</summary>
    public readonly List<(TimeSpan When, Vector2 At, float Amount)> Echoes = new();

    public TimeSpan NextLook, NextShare;
}
