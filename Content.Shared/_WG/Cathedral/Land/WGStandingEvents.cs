using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Land;

/// <summary>Who somebody in the close is to whoever looks at them.</summary>
[Serializable, NetSerializable]
public enum WGStandingWho : byte
{
    /// <summary>One of those who were lost before this round.</summary>
    Waiting,

    /// <summary>One of those who died in it.</summary>
    Fresh,

    /// <summary>Themselves.</summary>
    You,
}

/// <summary>A client asks who stands on a tile of the close, counted from the middle of the church.</summary>
[Serializable, NetSerializable]
public sealed class WGStandingAskEvent(Vector2i tile) : EntityEventArgs
{
    public readonly Vector2i Tile = tile;
}

/// <summary>Who that is.</summary>
[Serializable, NetSerializable]
public sealed class WGStandingNameEvent(Vector2i tile, string name, WGStandingWho who) : EntityEventArgs
{
    public readonly Vector2i Tile = tile;
    public readonly string Name = name;
    public readonly WGStandingWho Who = who;
}
