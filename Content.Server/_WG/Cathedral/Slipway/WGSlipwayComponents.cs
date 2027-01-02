using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Encounters;
using Content.Server._WG.Performance;

namespace Content.Server._WG.Cathedral.Slipway;

/// <summary>What the shipwright is about to do, on the next stroke that nobody watches.</summary>
public enum WGSlipWork : byte
{
    None,

    /// <summary>Puts up the length that is next.</summary>
    Raises,

    /// <summary>All three go, and she is at the top.</summary>
    Launches,
}

/// <summary>On the Shard's ground: the ship in the Slipway, and what has come of those before her.</summary>
[RegisterComponent, Access(typeof(WGSlipwaySystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGSlipwayComponent : Component
{
    /// <summary>Bow, middle and stern. Each lies on the chapel's part of the same number.</summary>
    [ViewVariables]
    public readonly List<WGSlipLength> Lengths = new();

    /// <summary>Those that are tied up at the top of the steeple.</summary>
    [ViewVariables]
    public readonly List<WGMooredShip> Moored = new();

    /// <summary>The encounters of those that are out.</summary>
    [ViewVariables]
    public readonly List<EntityUid> Raiders = new();

    /// <summary>The round's lost who have been put together again.</summary>
    [ViewVariables]
    public readonly HashSet<WGLostShip> Found = new();

    [ViewVariables]
    public WGSlipWork Work;

    /// <summary>The length that is next, while one is being put up.</summary>
    [ViewVariables]
    public int Next;

    /// <summary>Strokes it has waited for people to look away, and whether one is on now.</summary>
    [ViewVariables]
    public int Waited;

    [ViewVariables]
    public bool Held;

    /// <summary>Whether something was done on this stroke. The rest waits for the next.</summary>
    [ViewVariables]
    public bool Done;

    /// <summary>When the hand next lies over the chapel.</summary>
    [ViewVariables]
    public TimeSpan NextHand;

    /// <summary>She who has left the hall and isn't at the top yet: her file as it loads, who she is, whose, and when she is tried next.</summary>
    [ViewVariables]
    public WGGridLoad? Coming;

    [ViewVariables]
    public WGEncounterHull? ComingAs;

    [ViewVariables]
    public bool ComingOurs;

    [ViewVariables]
    public TimeSpan NextTry;

    /// <summary>Ships put together so far.</summary>
    [ViewVariables]
    public int Built;
}

/// <summary>One length of the ship in the hall.</summary>
public sealed class WGSlipLength
{
    public bool Stands = true;
    public readonly List<WGChapelPiece> Pieces = new();
}

/// <summary>A ship at the moorings: its grid, what it was and its name, and whether the visitors own it.</summary>
public sealed record WGMooredShip(EntityUid Grid, WGEncounterHull As, bool Ours);

/// <summary>On each tile of the hull in the Slipway: which length it is of.</summary>
[RegisterComponent]
public sealed partial class WGSlipHullComponent : Component
{
    [DataField(required: true)]
    public int Length;
}
