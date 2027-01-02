using Content.Shared._WG.Cathedral.Nave;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Server._WG.Cathedral.Nave;

/// <summary>Who has a seat in the nave.</summary>
public enum WGPewKind : byte
{
    /// <summary>One of those the round began with.</summary>
    Old,

    /// <summary>A prisoner who gave in.</summary>
    Taken,

    /// <summary>Somebody dead, kept whole.</summary>
    Body,

    /// <summary>A player who answered the song. The seat is empty, and a candle burns on it.</summary>
    Convert,
}

/// <summary>One who sits in the pews, or whose place there is kept warm.</summary>
public sealed class WGPewSitter
{
    public required WGPewKind Kind;
    public required string Name;
    public NetUserId? User;

    /// <summary>A player was in them. Nobody is brought in for the sake of anybody else.</summary>
    public bool Played;

    /// <summary>The body of a convert, who is out there somewhere.</summary>
    public EntityUid? Mob;
    public TimeSpan Since;

    /// <summary>They have stood up, and this is who fights.</summary>
    public EntityUid? Standing;

    /// <summary>They were killed. The seat is empty until the world has gone under.</summary>
    public bool Down;
}

/// <summary>A seat in the nave that counts.</summary>
[RegisterComponent, Access(typeof(WGCathedralPewSystem), typeof(WGCathedralPrecentorSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralPewComponent : Component
{
    /// <summary>It is on the left of the aisle as one faces the altar.</summary>
    [ViewVariables]
    public bool Left;

    [ViewVariables]
    public WGPewSitter? Sitter;

    /// <summary>What is to be seen on it: whoever sits there, or a candle.</summary>
    [ViewVariables]
    public EntityUid? Shown;

    /// <summary>The body of whoever sits here, with everything they had.</summary>
    [ViewVariables]
    public ContainerSlot Body = default!;
}

/// <summary>The seat at the aisle end of a row. One of them is always yours, and none of them counts.</summary>
[RegisterComponent, Access(typeof(WGCathedralPewSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGKeptSeatComponent : Component
{
    /// <summary>Whom it is kept for now.</summary>
    [ViewVariables]
    public EntityUid? For;

    /// <summary>Who sits in it, since when, and whether they sat down by themselves.</summary>
    [ViewVariables]
    public EntityUid? Sits;

    [ViewVariables]
    public TimeSpan Since;

    [ViewVariables]
    public bool Willing;

    /// <summary>When the song next asks.</summary>
    [ViewVariables]
    public TimeSpan Asks;
}

/// <summary>On whoever is seen to sit in a pew: which.</summary>
[RegisterComponent, Access(typeof(WGCathedralPewSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGSeatedComponent : Component
{
    [ViewVariables]
    public EntityUid Seat;
}

/// <summary>On one of the congregation who has stood up to fight.</summary>
[RegisterComponent, Access(typeof(WGCathedralPrecentorSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGRisenComponent : Component
{
    [ViewVariables]
    public EntityUid Seat;

    [ViewVariables]
    public bool Left;

    /// <summary>They are on their way back to their seat, and sit down there by this time wherever they have got to.</summary>
    [ViewVariables]
    public TimeSpan? SitsBy;

    /// <summary>When they are next told where everybody in the nave is.</summary>
    [ViewVariables]
    public TimeSpan NextTold;
}

/// <summary>The slate in the porch: how many of the pews are filled, in chalk.</summary>
[RegisterComponent]
public sealed partial class WGPewSlateComponent : Component;

/// <summary>On the Shard's ground: its nave, its pews and whoever leads the singing there.</summary>
[RegisterComponent, Access(typeof(WGCathedralPewSystem), typeof(WGCathedralPrecentorSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralNaveComponent : Component
{
    /// <summary>The seats that count, row by row from the altar.</summary>
    [ViewVariables]
    public readonly List<EntityUid> Seats = new();

    [ViewVariables]
    public readonly List<EntityUid> Kept = new();

    /// <summary>Seats that are filled.</summary>
    [ViewVariables]
    public int Count;

    [ViewVariables]
    public EntityUid? Precentor;

    /// <summary>Where it stands.</summary>
    [ViewVariables]
    public EntityCoordinates? Post;

    /// <summary>Whose robe the next one is, once somebody has given the last beat.</summary>
    [ViewVariables]
    public string? Successor;

    /// <summary>It is a stroke in the nave.</summary>
    [ViewVariables]
    public bool Held;

    /// <summary>How loud it has been in there, in the garrison's count. It dies away.</summary>
    [ViewVariables]
    public float Noise;

    public TimeSpan NextLook, NextAsk, NextListen;
}

/// <summary>Raised broadcast once the seats of the nave are known and filled.</summary>
[ByRefEvent]
public readonly record struct WGNaveReadyEvent(Entity<WGCathedralNaveComponent> Nave);
