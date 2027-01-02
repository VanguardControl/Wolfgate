using System.Threading.Tasks;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.RoundSetup;
using Content.Shared.Humanoid;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.People;

/// <summary>On the Shard's ground: who walks its roads, and those of them who are near enough to somebody to have a body.</summary>
[RegisterComponent, Access(typeof(WGTimetableSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGTimetableComponent : Component
{
    /// <summary>What a walker is, and whose looks and clothes they have.</summary>
    [DataField]
    public EntProtoId Body = "WGMobPilgrim";

    [DataField]
    public ProtoId<WGFolkSetPrototype> Folk = "WGFolkShard";

    /// <summary>The table being drawn, off the main thread.</summary>
    public Task<WGCathedralTimetable>? Drawing;

    /// <summary>The table everybody goes by, and as it was drawn, with no ship lying on it.</summary>
    public WGCathedralTimetable? Table, Drawn;

    /// <summary>The table being taken round the ships on the ground, off the main thread.</summary>
    public Task<WGCathedralTimetable>? Bending;

    /// <summary>Every ship on the ground, as she was at the last look.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, WGGroundedShip> Ships = new();

    /// <summary>Those that have come to rest, and that the lines go round.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, WGGroundedShip> Rounded = new();

    /// <summary>The body of each line, made the first time somebody comes near.</summary>
    [ViewVariables]
    public EntityUid?[] Bodies = Array.Empty<EntityUid?>();

    /// <summary>Lines whose walker is dead or gone for good. Nobody takes their place until the world is under, unless there is a crowd on it.</summary>
    [ViewVariables]
    public bool[] Gone = Array.Empty<bool>();

    /// <summary>When the next of those gets somebody new.</summary>
    [ViewVariables]
    public TimeSpan NextFill;

    /// <summary>The last breath in which squads came back.</summary>
    [ViewVariables]
    public long Relieved;

    /// <summary>How many squads of beadles there are this round, those that have fallen among them.</summary>
    [ViewVariables]
    public int Mustered;

    /// <summary>Packs of hounds that have been let out.</summary>
    [ViewVariables]
    public readonly HashSet<int> Packs = new();

    /// <summary>Squads that were sent somewhere: their lines get no bodies until they are back.</summary>
    [ViewVariables]
    public readonly HashSet<int> Sent = new();

    /// <summary>Squads that stand where they were on their round when they came to a dark stretch of road, by how far into the turn that was.</summary>
    [ViewVariables]
    public readonly Dictionary<int, double> Waits = new();

    /// <summary>Every eye on the world is open: the alarm was rung.</summary>
    [ViewVariables]
    public bool Awake;

    /// <summary>Seconds of walking that everyone is behind the table, up to a whole turn.</summary>
    [ViewVariables]
    public double Late;

    /// <summary>How far into the turn everyone has stopped; null while they go on.</summary>
    [ViewVariables]
    public double? Stopped;

    /// <summary>Until when everybody has been called in.</summary>
    [ViewVariables]
    public TimeSpan CalledIn;

    /// <summary>Until when they all stand where they stopped, and until when they are on their knees there.</summary>
    [ViewVariables]
    public TimeSpan StopUntil, KneelUntil;

    /// <summary>Nothing on the world breathes, and nobody knows where to go.</summary>
    [ViewVariables]
    public bool Still;

    /// <summary>The last breath that ended without a bell. They walked on through it.</summary>
    [ViewVariables]
    public long NoBell = -2;

    /// <summary>Which of the kept lines is whose.</summary>
    [ViewVariables]
    public readonly Dictionary<EntityUid, int> KeptFor = new();

    /// <summary>Kept lines that somebody walks by now, or will from the next bell on: the visitor it was kept for has stayed.</summary>
    [ViewVariables]
    public readonly Dictionary<int, WGStayer> Stayed = new();

    /// <summary>The map that bodies nobody is near wait on.</summary>
    [ViewVariables]
    public EntityUid? Away;

    /// <summary>Lines that somebody has come near, whose bodies are brought one a tick.</summary>
    [ViewVariables]
    public readonly Queue<int> Coming = new();

    /// <summary>How far into the turn it has been asked who meets whom.</summary>
    public double Met;

    public TimeSpan NextLook;
}

/// <summary>A visitor who has stayed, and when their line is first walked.</summary>
public sealed class WGStayer
{
    public required string Name;
    public required Sex Sex;
    public required TimeSpan From;
    public WGCrewPortrait? Look;

    /// <summary>They have set out.</summary>
    public bool Walks;
}

/// <summary>On somebody of the timetable: their line, and what has kept them from it.</summary>
[RegisterComponent, Access(typeof(WGTimetableSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGTimetableWalkerComponent : Component
{
    /// <summary>The ground whose timetable it is, and the line's number in it.</summary>
    [ViewVariables]
    public EntityUid Ground;

    [ViewVariables]
    public int Line;

    /// <summary>The squad of beadles or the pack they walk with, or -1. The garrison sees to it that a squad falls in again.</summary>
    [ViewVariables]
    public int Squad = -1;

    /// <summary>They have lost their place: their own mind moves them until they are back in it.</summary>
    [ViewVariables]
    public bool Lost;

    /// <summary>Somebody else walks them, for as long as they do (<see cref="WGTimetableSystem.Guide"/>).</summary>
    [ViewVariables]
    public bool Led;

    /// <summary>When they last had something else to think of than their place.</summary>
    [ViewVariables]
    public TimeSpan Troubled;

    /// <summary>When their body was last put away.</summary>
    [ViewVariables]
    public TimeSpan PutAway;

    /// <summary>Tiles they were from their place when they were last walked.</summary>
    [ViewVariables]
    public float Off;

    /// <summary>Since when they have been too far from their place; null while they are in it.</summary>
    [ViewVariables]
    public TimeSpan? Astray;

    /// <summary>Until when they stand and wait for an answer.</summary>
    [ViewVariables]
    public TimeSpan StandsUntil;

    /// <summary>Seconds they are late by, since they stood somewhere. They walk their own line as late as that.</summary>
    [ViewVariables]
    public double Behind;

    /// <summary>Where on their line they will fall in again, and when it passes there.</summary>
    [ViewVariables]
    public EntityCoordinates? FallIn;

    [ViewVariables]
    public TimeSpan FallInAt;

    /// <summary>They have been called in, and the spot is their own door.</summary>
    [ViewVariables]
    public bool Called;

    /// <summary>How often they have come too late to such a spot. The way there may be longer than it looks.</summary>
    [ViewVariables]
    public int Late;

    /// <summary>Goes up each time a new spot is chosen, so that no plan is kept for an old one.</summary>
    public int Revision;

    /// <summary>The range this kind of brain sleeps at by itself, given back when it wakes.</summary>
    public float? SleepRange;

    public bool Moving;
}

/// <summary>Raised broadcast when a beadle's line needs a body for the first time. Whoever makes one puts it in <see cref="Body"/>.</summary>
[ByRefEvent]
public record struct WGBeadleBodyEvent(EntityUid Ground, int Squad, int Rank, EntityCoordinates At)
{
    public EntityUid? Body;
}

/// <summary>Raised broadcast when a hound's line needs a body for the first time. Whoever makes one puts it in <see cref="Body"/>.</summary>
[ByRefEvent]
public record struct WGHoundBodyEvent(EntityUid Ground, int Pack, int Rank, EntityCoordinates At)
{
    public EntityUid? Body;
}

/// <summary>What somebody who has lost their place does about it.</summary>
public enum WGFallInStage : byte
{
    None,
    Go,
    Wait,
}
