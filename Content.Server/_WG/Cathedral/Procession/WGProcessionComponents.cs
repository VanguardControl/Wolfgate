using System.Numerics;
using Content.Server._WG.Cathedral.Nave;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.Procession;

/// <summary>On whatever sings the Sultan's hymn: who follows it, and the way it has come.</summary>
[RegisterComponent, Access(typeof(WGCathedralProcessionSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGProcessionComponent : Component
{
    /// <summary>Who follows, in the order they walk in.</summary>
    [ViewVariables]
    public readonly List<EntityUid> Followers = new();

    /// <summary>A place for each tile that whoever carries it has walked, the last one last.</summary>
    [ViewVariables]
    public readonly List<EntityCoordinates> Trail = new();

    /// <summary>The player who last carried it.</summary>
    [ViewVariables]
    public EntityUid? By;

    /// <summary>When it last moved on.</summary>
    [ViewVariables]
    public TimeSpan Moved;

    /// <summary>There was a shot, a blast or a blow by it: until then nobody holds back from those who walk with it, and nobody follows.</summary>
    [ViewVariables]
    public TimeSpan Broken;

    /// <summary>When whoever follows it may next turn back for the alarm.</summary>
    public TimeSpan NextDoubt;
}

/// <summary>On one of the Shard's people who hears the Sultan's hymn: for how long, and what has come of it.</summary>
[RegisterComponent, Access(typeof(WGCathedralProcessionSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGHearsHerComponent : Component
{
    /// <summary>Seconds they have heard it for, and when they last did.</summary>
    [ViewVariables]
    public float For;

    [ViewVariables]
    public TimeSpan Last;

    /// <summary>They have made up their mind, and won't be moved again before then.</summary>
    [ViewVariables]
    public TimeSpan Again;
}

/// <summary>On one of the Shard's people who follows the Sultan's hymn.</summary>
[RegisterComponent, Access(typeof(WGCathedralProcessionSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGFollowsHerComponent : Component
{
    /// <summary>What they follow.</summary>
    [ViewVariables]
    public EntityUid Source;

    /// <summary>The seat they got up from, and who they were there; null for one who walked the roads.</summary>
    [ViewVariables]
    public EntityUid? Seat;

    public WGPewSitter? Sitter;

    /// <summary>They have left the Shard, and who led them off it.</summary>
    [ViewVariables]
    public bool Off;

    [ViewVariables]
    public EntityUid? By;

    /// <summary>When they came to a station. They stay there.</summary>
    [ViewVariables]
    public TimeSpan? Ashore;

    /// <summary>They turned back, and are in their seat by this time wherever they have got to.</summary>
    [ViewVariables]
    public TimeSpan? SitsBy;

    /// <summary>Since when they have been too far from their place.</summary>
    [ViewVariables]
    public TimeSpan? Astray;

    /// <summary>They find their own way back to the others.</summary>
    [ViewVariables]
    public bool Seeks;

    public bool Moving;
}

/// <summary>On an altar of the Sultan's from which her icon is lent, once a round and against a deposit.</summary>
[RegisterComponent, Access(typeof(WGSultanIconSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGSultanIconLenderComponent : Component
{
    [DataField]
    public Robust.Shared.Prototypes.EntProtoId Icon = "WGSultanIcon";

    /// <summary>What is left for it, and given back for the icon whole.</summary>
    [DataField]
    public int Deposit = 20000;

    /// <summary>The icon that was lent.</summary>
    [ViewVariables]
    public EntityUid? Lent;

    /// <summary>It has been lent this round.</summary>
    [ViewVariables]
    public bool Gave;
}

/// <summary>Raised broadcast as some of those who follow somebody have been brought to a station.</summary>
[ByRefEvent]
public readonly record struct WGProcessionBroughtEvent(EntityUid By, int Count);
