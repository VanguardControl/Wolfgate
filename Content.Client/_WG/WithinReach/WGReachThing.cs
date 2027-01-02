using System.Numerics;
using Content.Shared._WG.WithinReach;

namespace Content.Client._WG.WithinReach;

/// <summary>A sort of entry in the window's column.</summary>
public enum WGReachPlaceKind : byte
{
    /// <summary>All that lies in reach, without the player's own bags.</summary>
    Everything,
    /// <summary>What lies where the player right-clicked.</summary>
    Spot,
    Floor,
    /// <summary>A rack, table or the like.</summary>
    Surface,
    /// <summary>An open crate or locker. What it held lies in it.</summary>
    Crate,
    /// <summary>Another storage in the world, with its window open.</summary>
    Storage,
    /// <summary>Something that has to be opened before anybody can say what it holds.</summary>
    Closed,
    /// <summary>A storage the player wears or holds.</summary>
    Bag,
}

/// <summary>An entry of the window's column. Only those that are an entity have an owner.</summary>
public readonly record struct WGReachPlaceId(WGReachPlaceKind Kind, EntityUid Owner = default)
{
    public static readonly WGReachPlaceId Everything = new(WGReachPlaceKind.Everything);
    public static readonly WGReachPlaceId Spot = new(WGReachPlaceKind.Spot);
    public static readonly WGReachPlaceId Floor = new(WGReachPlaceKind.Floor);
}

/// <summary>A place that is an entity.</summary>
public sealed class WGReachPlace(WGReachPlaceId id, string name, int number)
{
    public readonly WGReachPlaceId Id = id;
    public readonly string Name = name;

    /// <summary>Which of the places with this name it is, in the order they came into reach.</summary>
    public readonly int Number = number;

    public int Count;
    internal int Seen;
}

/// <summary>What makes two things the same to somebody who looks at them. Nothing in it may tell more than that.</summary>
public readonly record struct WGReachKey(string Name, string Description, ulong Looks);

/// <summary>An item in reach.</summary>
public sealed class WGReachThing(EntityUid uid)
{
    public readonly EntityUid Uid = uid;
    public WGReachPlaceId Place;
    public bool AtSpot;
    public WGReachKey Key;
    public WGItemKinds Kinds;

    internal int Seen;
    internal TimeSpan LookAgainAt;
}

/// <summary>Whether something was in reach, and from where that was worked out.</summary>
internal sealed class WGReachCheck
{
    public bool Reachable;
    public EntityUid Parent;
    public EntityUid UserParent;
    public Vector2 Position;
    public Vector2 UserPosition;
    public TimeSpan Until;
    public int Seen;

    /// <summary>When it was last worked out, and when it may be again, as numbers of refreshes.</summary>
    public int CheckedIn;
    public int Turn;
}
