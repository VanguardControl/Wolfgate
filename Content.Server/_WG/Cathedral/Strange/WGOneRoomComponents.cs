using System.Numerics;
using Content.Shared.Damage;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>A door of the One Room: the other side of one in the village it is of.</summary>
[RegisterComponent, Access(typeof(WGOneRoomSystem))]
public sealed partial class WGRoomDoorComponent : Component
{
    /// <summary>The number of the village, from 1, as its map has it.</summary>
    [DataField(required: true)]
    public int Village;
}

/// <summary>On the Shard's ground, once the One Room and the doors to it all stand.</summary>
[RegisterComponent, Access(typeof(WGOneRoomSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGOneRoomComponent : Component
{
    /// <summary>The level the room is on, and its middle there.</summary>
    [ViewVariables]
    public EntityUid Level;

    [ViewVariables]
    public Vector2 Middle;

    [ViewVariables]
    public List<WGRoomWay> Ways = new();

    /// <summary>The chairs at the table, from its middle to its ends, and where what is laid for each goes.</summary>
    [ViewVariables]
    public List<WGRoomPlace> Places = new();

    /// <summary>The chair at the head, and who has taken it.</summary>
    [ViewVariables]
    public EntityUid? Head, Taken;

    [ViewVariables]
    public List<EntityUid> Guests = new(), Beadles = new();

    /// <summary>The name of the place that is kept for whoever came in last.</summary>
    [ViewVariables]
    public string? Last;

    /// <summary>Something has still to be laid, or taken away, once nobody looks.</summary>
    [ViewVariables]
    public bool Owes;

    /// <summary>Since when the table isn't laid, and who drew.</summary>
    [ViewVariables]
    public TimeSpan? Broken;

    [ViewVariables]
    public EntityUid? By;

    /// <summary>When somebody was last in there.</summary>
    [ViewVariables]
    public TimeSpan Seen;

    /// <summary>When one of those at the table says something next, and what the last one said.</summary>
    public TimeSpan NextLine;
    public int Line;
}

/// <summary>A village door and its other side in the room. Their places count, even with the doors gone.</summary>
public sealed class WGRoomWay
{
    public required EntityUid Outside, Inside;

    /// <summary>The middles of the two doorways, and the ways from them into the house and into the room.</summary>
    public required Vector2 OutsideAt, InsideAt, HouseWard, RoomWard;

    /// <summary>It leads out of the room and never in.</summary>
    public bool OnlyOut;

    /// <summary>When the door in the room falls shut behind whoever went through, and when the one in the village does.</summary>
    public TimeSpan? Shuts, OutsideShuts;
}

/// <summary>One chair at the table, and what is laid in front of it.</summary>
public sealed class WGRoomPlace
{
    public required EntityUid Chair;
    public required EntityCoordinates Table;
    public EntityUid? Cup, Bread;
}

/// <summary>On somebody in the One Room.</summary>
[RegisterComponent, Access(typeof(WGOneRoomSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGInOneRoomComponent : Component
{
    /// <summary>The number of the way they came in by.</summary>
    [ViewVariables]
    public int Way;

    /// <summary>Since when they have sat at the table, or since that was last counted.</summary>
    [ViewVariables]
    public TimeSpan? Sat;
}

/// <summary>Bread from the One Room. It is always warm.</summary>
[RegisterComponent, Access(typeof(WGOneRoomSystem))]
public sealed partial class WGWarmBreadComponent : Component
{
    /// <summary>What a slice does for whoever eats it, and what it costs them.</summary>
    [DataField(required: true)]
    public DamageSpecifier Mends = new();

    [DataField]
    public float Drift = 3f;

    /// <summary>Whoever is eating it.</summary>
    [ViewVariables]
    public EntityUid? Eats;
}
