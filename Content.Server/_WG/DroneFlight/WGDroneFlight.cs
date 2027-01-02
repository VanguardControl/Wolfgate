using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server._WG.DroneFlight;

/// <summary>
/// A drone or another robot that flies through open space by itself, loose on the map and never part of a grid.
/// <see cref="WGDroneFlightSystem"/> gets it where it is told. What it goes there for is up to a component of its own, whose
/// system gives the orders and hears of the flight through the events below.
/// </summary>
[RegisterComponent, Access(typeof(WGDroneFlightSystem))]
public sealed partial class WGDroneFlightComponent : Component
{
    /// <summary>Metres a second at full pace.</summary>
    [DataField(required: true)]
    public float Speed;

    /// <summary>The share of its speed it flies at, unless it flees.</summary>
    [DataField]
    public float Pace = 1f;

    /// <summary>
    /// How far from <see cref="Around"/> the spots may be that it picks itself, to wander or flee to. Null for as far as Dissonance
    /// reaches. The orders it is given aren't bound by it.
    /// </summary>
    [DataField]
    public float? Within;

    /// <summary>The place <see cref="Within"/> counts from, by default the sector's centre.</summary>
    [DataField]
    public Vector2 Around;

    /// <summary>Whether it flies. One that doesn't holds still where it is and takes no notice of anything.</summary>
    [DataField]
    public bool Active = true;

    /// <summary>A shot that passes within this many metres drives it off, and so does a hit. With 0 nothing does. Its own never do.</summary>
    [DataField]
    public float FleeRange = 100f;

    /// <summary>How far it flies from a shot.</summary>
    [DataField]
    public float FleeDistance = 5000f;

    /// <summary>Metres a second in a hull and near the one it works at.</summary>
    [DataField]
    public float HullSpeed = 4f;

    /// <summary>What it has been told to do, where, and how near counts as there.</summary>
    [ViewVariables]
    public WGDroneOrder Order;

    [ViewVariables]
    public EntityCoordinates Target;

    [ViewVariables]
    public float Near;

    /// <summary>Whether it keeps pace with what its order is about, and whether it is near enough to it.</summary>
    [ViewVariables]
    public bool KeepPace;

    [ViewVariables]
    public bool There;

    /// <summary>When it gives up on a spot it was sent to.</summary>
    [ViewVariables]
    public TimeSpan GiveUp;

    /// <summary>Whether it has stopped because its way leads out of Dissonance.</summary>
    [ViewVariables]
    public bool AtEdge;

    /// <summary>Where it was shot at from, until its next step in open space.</summary>
    [ViewVariables]
    public Vector2? Threat;

    /// <summary>Set until it is clear of a shot.</summary>
    [ViewVariables]
    public bool Fleeing;

    /// <summary>The hull whose tiles it goes by, in it or near it, and the spot on it that it heads for now.</summary>
    [ViewVariables]
    public EntityUid? Hull;

    [ViewVariables]
    public Vector2 Aim;

    /// <summary>The tiles that lead it out of the hull or to its work there, the tile where its work is, and when it may look for others.</summary>
    [ViewVariables]
    public List<Vector2i> Way = new();

    [ViewVariables]
    public Vector2i? WayEnd;

    [ViewVariables]
    public TimeSpan NextWay;

    /// <summary>Whether its way is so narrow that it has to squeeze past the corners of a hull that lies askew.</summary>
    [ViewVariables]
    public bool Tight;

    /// <summary>A hull it has to get out of first, since it found no way from there to its work.</summary>
    [ViewVariables]
    public EntityUid? Leaving;
}

/// <summary>What a drone has been told to do. It has one order at a time, and the last one given counts.</summary>
public enum WGDroneOrder : byte
{
    /// <summary>Nothing. It hovers.</summary>
    None,

    /// <summary>Go to a spot. That order is over once it is there.</summary>
    FlyTo,

    /// <summary>Stay near something, until another order comes.</summary>
    Follow,

    /// <summary>Go right up to a spot at a hull or in one, and hold it until another order comes.</summary>
    WorkAt,
}

/// <summary>
/// Raised on a drone four times a second, before it moves on. This is where its system looks about, does its work and changes its
/// orders. Not while it flees, nor while it finds its way out of a hull with any order but <see cref="WGDroneOrder.WorkAt"/>.
/// <paramref name="There"/> is whether it is near enough to what it follows or works at.
/// </summary>
[ByRefEvent]
public readonly record struct WGDroneStepEvent(EntityUid Map, Vector2 At, bool There);

/// <summary>
/// Raised on a drone that has nothing to do: it has reached its spot, given up on it, lost what it followed, got clear of a shot or
/// never had an order. Without a new one it hovers, and asks again with its next step.
/// </summary>
/// <param name="Arrived">Whether it has reached the spot it was sent to.</param>
[ByRefEvent]
public readonly record struct WGDroneIdleEvent(bool Arrived);

/// <summary>Raised on a drone that a shot has driven off. It has dropped its orders and is on its way.</summary>
[ByRefEvent]
public readonly record struct WGDroneDrivenOffEvent;
