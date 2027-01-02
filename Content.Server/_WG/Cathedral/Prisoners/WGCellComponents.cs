using Content.Server._WG.Cathedral.Chapels;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Prisoners;

/// <summary>One of the twelve cells.</summary>
public sealed class WGCell
{
    public required int Index;

    /// <summary>Its door, where that hangs, and what makes it again.</summary>
    public required EntityUid? Door;
    public required EntityCoordinates DoorAt;
    public required Angle DoorTurn;
    public required EntProtoId DoorProto;

    /// <summary>In the middle of it, and before its door in the street.</summary>
    public required EntityCoordinates Inside, Front;

    /// <summary>The tiles of its floor, on the ground's grid.</summary>
    public required HashSet<Vector2i> Tiles;

    /// <summary>The part of the chapel that runs through its door, in the chapel's order.</summary>
    public required int Part;

    /// <summary>It is locked from the street; it is bolted from the inside.</summary>
    public bool Locked, Bolted;

    /// <summary>Somebody has had the loose bar out of the door. The next won't find it loose.</summary>
    public bool Loosened;

    /// <summary>It is the one at the end, with a drain in its floor.</summary>
    public bool Last;

    /// <summary>Whoever is being brought to it.</summary>
    public EntityUid? For;
}

/// <summary>On the Shard's ground: its cells, and the chests that what prisoners had on them goes into.</summary>
[RegisterComponent, Access(typeof(WGCathedralCellSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralCellsComponent : Component
{
    public readonly List<WGCell> Cells = new();

    [ViewVariables]
    public readonly List<EntityUid> Chests = new();

    /// <summary>How often each has been asked. Being locked up again doesn't start it over, only being let go.</summary>
    [ViewVariables]
    public readonly Dictionary<EntityUid, int> Asked = new();

    /// <summary>When the hand next lies over the Cells, and those in them are asked.</summary>
    [ViewVariables]
    public TimeSpan NextHand;
}

/// <summary>On whoever is kept in a cell, until they are out of it.</summary>
[RegisterComponent, Access(typeof(WGCathedralCellSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralPrisonerComponent : Component
{
    [ViewVariables]
    public int Cell;

    [ViewVariables]
    public TimeSpan Since;

    /// <summary>How often the hand has come round to them.</summary>
    [ViewVariables]
    public int Asked;
}

/// <summary>Raised broadcast when a player is locked in the Cells. Sought is set if a rescue contract is posted for them.</summary>
[ByRefEvent]
public record struct WGPlayerImprisonedEvent(EntityUid Mob, bool Brought, bool Sought = false);

/// <summary>Raised broadcast when somebody has opened cells from outside, by a bolt of the chapel's, with these in them.</summary>
[ByRefEvent]
public readonly record struct WGPrisonersFreedEvent(WGCathedralChapel Chapel, List<EntityUid> Freed);

/// <summary>A drain in a cell's floor, wide enough for somebody who has to.</summary>
[RegisterComponent]
public sealed partial class WGCellDrainComponent : Component
{
    [DataField]
    public TimeSpan Takes = TimeSpan.FromSeconds(12);
}
