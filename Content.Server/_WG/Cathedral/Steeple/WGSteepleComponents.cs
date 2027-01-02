using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Steeple;

/// <summary>One of the 48 candles in the steeple's windows, lit or out.</summary>
[RegisterComponent, Access(typeof(WGChandlerSystem))]
public sealed partial class WGSteepleCandleComponent : Component
{
    [DataField]
    public bool Lit;

    /// <summary>What stands there instead once it is put out, or lit.</summary>
    [DataField(required: true)]
    public EntProtoId Other;

    /// <summary>Which it is, from 1: that many are left when it is the next to go.</summary>
    [ViewVariables]
    public int Number;
}

/// <summary>On the Shard's ground: the candles in the steeple, and whoever puts them out.</summary>
[RegisterComponent, Access(typeof(WGChandlerSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGSteepleComponent : Component
{
    /// <summary>The candles, number 1 first.</summary>
    [ViewVariables]
    public readonly List<WGSteeplePlace> Places = new();

    /// <summary>Where the stair up from each storey is, from the crossing's, in the world.</summary>
    [ViewVariables]
    public readonly List<Vector2> Stairs = new();

    /// <summary>The highest number that is lit, going by the order of it.</summary>
    [ViewVariables]
    public int Burning = WGSteepleClock.Candles;

    /// <summary>They are being put out, not lit.</summary>
    [ViewVariables]
    public bool Burns;

    /// <summary>When the last would go out if nobody made it late, the time from one to the next, and how late it has been made.</summary>
    [ViewVariables]
    public TimeSpan First, Every, Won;

    /// <summary>When it went under.</summary>
    [ViewVariables]
    public TimeSpan Since;

    /// <summary>Whoever has the pole.</summary>
    [ViewVariables]
    public EntityUid? Chandler;

    /// <summary>When the next one takes it up, after one that was stopped.</summary>
    [ViewVariables]
    public TimeSpan? Back;

    /// <summary>Candles that somebody has put out or lit out of their order, and when the first of them is seen to.</summary>
    [ViewVariables]
    public readonly List<int> Wrong = new();

    [ViewVariables]
    public TimeSpan? Rights;

    /// <summary>What the Chandler has told whoever walks with them this rising, who that is, and when they say the next of it.</summary>
    [ViewVariables]
    public readonly HashSet<int> Told = new();

    [ViewVariables]
    public readonly HashSet<EntityUid> With = new();

    [ViewVariables]
    public TimeSpan? Tells;

    /// <summary>When the Chandler last gave somebody the number.</summary>
    [ViewVariables]
    public TimeSpan Answered;
}

/// <summary>The place of one candle.</summary>
public sealed class WGSteeplePlace
{
    /// <summary>The storey it is on, 0 for the crossing.</summary>
    public required int Storey;

    /// <summary>Where it stands, and where somebody stands to see to it.</summary>
    public required EntityCoordinates At, Stand;

    /// <summary>What is there when it is lit and when it isn't.</summary>
    public required EntProtoId Lit, Out;

    public EntityUid? Uid;
    public bool IsLit;
}

/// <summary>The door between the stair and the moorings: it opens outward to anybody, and inward to a hand that is the Choir's.</summary>
[RegisterComponent, Access(typeof(WGSteepleSystem))]
public sealed partial class WGHarbourDoorComponent : Component
{
    /// <summary>Which way the stair is from it.</summary>
    [DataField]
    public Vector2 Inside = -Vector2.UnitY;
}

/// <summary>The one seat at the top that nobody's suit is in.</summary>
[RegisterComponent, Access(typeof(WGSteepleSystem))]
public sealed partial class WGNinthSeatComponent : Component
{
    [ViewVariables]
    public EntityUid? Sits;

    /// <summary>When the song asks whoever sits in it.</summary>
    [ViewVariables]
    public TimeSpan Asks;
}

/// <summary>On somebody at the end of the church's roof, who sees further from there.</summary>
[RegisterComponent, Access(typeof(WGSteepleSystem))]
public sealed partial class WGRidgeViewComponent : Component;

/// <summary>The Chandler's snuffer. A returned player can take up one that nobody is using.</summary>
[RegisterComponent, Access(typeof(WGChandlerSystem))]
public sealed partial class WGChandlerPoleComponent : Component;

/// <summary>Whoever puts out the steeple's candles.</summary>
[RegisterComponent, Access(typeof(WGChandlerSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGChandlerComponent : Component
{
    [ViewVariables]
    public WGKeeping State = WGKeeping.Keeps;

    /// <summary>Since when somebody has had hold of them.</summary>
    [ViewVariables]
    public TimeSpan? Held;

    /// <summary>Until when they sit, once they have been stopped.</summary>
    [ViewVariables]
    public TimeSpan Until;

    /// <summary>It was one of the Choir who put them down.</summary>
    [ViewVariables]
    public bool ByChoir;

    /// <summary>What somebody put in their hand to stop them.</summary>
    [ViewVariables]
    public EntityUid? Given;

    /// <summary>The pole, for a player who has taken it up. They walk for themselves, and a candle they are late for waits.</summary>
    [ViewVariables]
    public EntityUid? Pole;

    /// <summary>The last candle such a player was told is due.</summary>
    [ViewVariables]
    public int Called;

    /// <summary>The candle they are at or on the way to; none while there is nothing to do.</summary>
    [ViewVariables]
    public int Candle;

    public int Revision;
}
