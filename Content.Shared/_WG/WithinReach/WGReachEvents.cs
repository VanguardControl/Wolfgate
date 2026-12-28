using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.WithinReach;

/// <summary>What a player asks for in the Within Reach window.</summary>
[Serializable, NetSerializable]
public enum WGReachAction : byte
{
    /// <summary>Takes the first item into a hand.</summary>
    Hand,
    /// <summary>Puts the items into the target, a storage.</summary>
    Store,
    /// <summary>Puts those of the items that belong in the target, a worn belt, into it.</summary>
    Fill,
    /// <summary>Puts the items onto the target, a rack or an open crate.</summary>
    Place,
    /// <summary>Puts the first item down at a point.</summary>
    Drop,
    /// <summary>Opens the target.</summary>
    Open,
}

/// <summary>The one request of the Within Reach window. The server checks everything in it.</summary>
[Serializable, NetSerializable]
public sealed class WGReachRequestEvent : EntityEventArgs
{
    /// <summary>The most items one request may name.</summary>
    public const int MaxItems = 300;

    /// <summary>The most items one run takes. What is over <see cref="MaxItems"/> comes in more requests, right after the first.</summary>
    public const int MaxRun = 900;

    public readonly WGReachAction Action;
    public readonly List<NetEntity> Items;
    public readonly NetEntity? Target;
    public readonly string? Hand;
    public readonly NetCoordinates? At;

    /// <summary>Whether the items go on the end of the run that is on, and start none of their own.</summary>
    public readonly bool More;

    /// <summary>Whether another request with <see cref="More"/> follows, so that the run waits for it a moment.</summary>
    public readonly bool Unfinished;

    public WGReachRequestEvent(WGReachAction action, List<NetEntity> items, NetEntity? target = null, string? hand = null, NetCoordinates? at = null,
        bool more = false, bool unfinished = false)
    {
        Action = action;
        Items = items;
        Target = target;
        Hand = hand;
        At = at;
        More = more;
        Unfinished = unfinished;
    }
}

/// <summary>The wait before a run moves its next ten items.</summary>
[Serializable, NetSerializable]
public sealed partial class WGReachRunDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Asks for what only the server knows of the kinds of items.</summary>
[Serializable, NetSerializable]
public sealed class WGItemFactsRequestEvent : EntityEventArgs;

/// <summary>What only the server knows of the kinds of items, by prototype.</summary>
[Serializable, NetSerializable]
public sealed class WGItemFactsEvent(Dictionary<string, WGItemFacts> facts) : EntityEventArgs
{
    public readonly Dictionary<string, WGItemFacts> Facts = facts;
}
