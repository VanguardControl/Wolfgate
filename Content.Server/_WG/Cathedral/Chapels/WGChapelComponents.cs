using Content.Server._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.DoAfter;
using Content.Shared.Tools;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Chapels;

/// <summary>On the Shard's ground: how its six chapels stand.</summary>
[RegisterComponent, Access(typeof(WGCathedralChapelSystem), typeof(WGCathedralKeeperSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralChapelsComponent : Component
{
    /// <summary>In the plan's order.</summary>
    [ViewVariables]
    public readonly List<WGCathedralChapel> Chapels = new();

    /// <summary>Whoever is still to come to an empty post before the world goes under again.</summary>
    [ViewVariables]
    public int Replacements;

    /// <summary>None of the six is the Choir's: nothing on the world breathes.</summary>
    [ViewVariables]
    public bool Still;
}

/// <summary>One chapel.</summary>
public sealed class WGCathedralChapel
{
    public required WGCathedralChapelKind Kind;

    /// <summary>Its road, in the plan's order, which is the order the hand goes in.</summary>
    public required int Road;

    /// <summary>Its middle, on the ground's map.</summary>
    public required EntityCoordinates Centre;

    public WGChapelState State = WGChapelState.Stands;
    public readonly List<WGChapelPart> Parts = new();
    public readonly List<WGChapelPost> Posts = new();

    /// <summary>Strokes on which somebody has looked at a cut part of it since the last one went.</summary>
    public int Strokes;

    /// <summary>Its law held at the last stroke, and holds until the next.</summary>
    public bool Kept = true;

    /// <summary>How far the masons have come with what is broken, 0 to 1.</summary>
    public float Mended;

    /// <summary>What the masons stand on meanwhile.</summary>
    public readonly List<EntityUid> Scaffolding = new();

    /// <summary>When it was broken, for those who mend the first first.</summary>
    public TimeSpan Broke;

    /// <summary>Stretches of time a hand has lain on its altar for.</summary>
    public int Hands;

    /// <summary>The hand that lies on it now. There is room for one.</summary>
    public DoAfterId? Hand;

    /// <summary>What hangs from its parts and falls with the last of them, and where it lies then.</summary>
    public WGChapelPiece? Hung;
    public EntityUid? Fallen;

    /// <summary>How many times more it goes under turned before the Choir have it back.</summary>
    public int TurnedFor;

    /// <summary>Who turned it last.</summary>
    public EntityUid? TurnedBy;

    /// <summary>The lamps by the road that say it is turned.</summary>
    public readonly List<EntityUid> Lamps = new();

    /// <summary>The share of its parts that is whole or at least still hangs.</summary>
    public float Whole
    {
        get
        {
            if (Parts.Count == 0)
                return 1f;

            var left = 0;
            foreach (var part in Parts)
            {
                if (part.State != WGPartState.Gone)
                    left++;
            }

            return left / (float) Parts.Count;
        }
    }
}

/// <summary>One of the things a chapel hangs on: a chain, a gate of three tiles, a pipe.</summary>
public sealed class WGChapelPart
{
    /// <summary>Its place among its chapel's.</summary>
    public required int Index;

    public WGPartState State;
    public float Damage;

    /// <summary>Seconds of this stroke that somebody has looked at it, and seconds it has burned.</summary>
    public float Seen, Burned;

    /// <summary>It was through, and nobody looked.</summary>
    public bool Healed;

    public readonly List<WGChapelPiece> Pieces = new();
}

/// <summary>One tile of a part, and what makes it again.</summary>
public sealed class WGChapelPiece
{
    public EntityUid? Uid;
    public required EntProtoId Proto;
    public required EntityCoordinates At;
    public required Angle Turn;

    /// <summary>What it left behind.</summary>
    public EntityUid? Left;
}

/// <summary>A place at a chapel where somebody works.</summary>
public sealed class WGChapelPost
{
    /// <summary>Where they stand, or go round, in order.</summary>
    public required List<EntityCoordinates> Round;

    public EntityUid? Keeper;

    /// <summary>Whoever is on the way to it.</summary>
    public EntityUid? Coming;

    /// <summary>When it last fell empty.</summary>
    public TimeSpan Left;
}

/// <summary>On each tile of a part: which it is of, and what it takes to get through it.</summary>
[RegisterComponent, Access(typeof(WGCathedralChapelSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGChapelPartComponent : Component
{
    /// <summary>The damage that gets through it, all its tiles taken together; null for one that only burns.</summary>
    [DataField]
    public float? Strength;

    /// <summary>The tools that get through it, and the seconds each takes.</summary>
    [DataField]
    public Dictionary<ProtoId<ToolQualityPrototype>, float> Tools = new();

    /// <summary>The seconds it has to burn; null if it doesn't.</summary>
    [DataField]
    public float? Burns;

    /// <summary>What is heard as it goes, near it and, faintly, all over the world.</summary>
    [DataField]
    public SoundSpecifier? Goes;

    /// <summary>What there is to see in its place once it has gone, on each of its tiles.</summary>
    [DataField]
    public EntProtoId? Leaves;

    [ViewVariables]
    public WGCathedralChapelKind Kind;

    [ViewVariables]
    public int Index;
}

/// <summary>On what hangs from a chapel's parts: what lies on the floor under it once the last has gone.</summary>
[RegisterComponent]
public sealed partial class WGChapelHungComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Fallen;

    [DataField]
    public SoundSpecifier? Falls;
}

/// <summary>On a chapel's altar: which chapel's.</summary>
[RegisterComponent, Access(typeof(WGCathedralChapelSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGChapelAltarComponent : Component
{
    [ViewVariables]
    public WGCathedralChapelKind Kind;
}

/// <summary>What a keeper is about.</summary>
public enum WGKeeping : byte
{
    /// <summary>On the way to an empty post.</summary>
    Coming,
    Keeps,

    /// <summary>Has let go, and sits on the floor.</summary>
    Sits,

    /// <summary>Gets up and goes to the nearest village.</summary>
    Leaves,
}

/// <summary>On whoever does a chapel's work.</summary>
[RegisterComponent, Access(typeof(WGCathedralKeeperSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralKeeperComponent : Component
{
    [ViewVariables]
    public WGCathedralChapelKind Kind;

    [ViewVariables]
    public int Post;

    [ViewVariables]
    public WGKeeping State;

    /// <summary>The station of their round they are at or on the way to, and until when they stay there.</summary>
    [ViewVariables]
    public int Station;

    [ViewVariables]
    public TimeSpan Until;

    /// <summary>Since when somebody has had hold of them.</summary>
    [ViewVariables]
    public TimeSpan? Held;

    /// <summary>Where they go once they leave.</summary>
    [ViewVariables]
    public EntityCoordinates? Home;

    /// <summary>What somebody put in their hand to stop them.</summary>
    [ViewVariables]
    public EntityUid? Given;

    public int Revision;
}

/// <summary>Raised broadcast as a chapel changes hands, is broken or mended, and as each of its parts goes.</summary>
[ByRefEvent]
public readonly record struct WGCathedralChapelEvent(Entity<WGCathedralLandComponent> Ground, WGCathedralChapel Chapel, WGChapelState From, WGChapelPart? Part);

/// <summary>Raised broadcast as the Shard falls still, none of its chapels being the Choir's, or stirs again.</summary>
[ByRefEvent]
public readonly record struct WGCathedralStillEvent(Entity<WGCathedralLandComponent> Ground, bool Still);
