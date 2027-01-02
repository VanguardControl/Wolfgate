using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.Dissenters;

/// <summary>Somebody of the Shard who has opened their eyes for good and wants to be gone from it.</summary>
[RegisterComponent, Access(typeof(WGDissenterSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGDissenterComponent : Component
{
    /// <summary>What they say as soon as they are themselves, and when.</summary>
    [ViewVariables]
    public string? Line;

    [ViewVariables]
    public TimeSpan? Says;

    /// <summary>Who they go with.</summary>
    [ViewVariables]
    public EntityUid? By;

    /// <summary>When they came to a station, and when they tell what they know.</summary>
    [ViewVariables]
    public TimeSpan? Ashore, Tells;

    /// <summary>They have said that it has gone quiet.</summary>
    [ViewVariables]
    public bool Quiet;

    /// <summary>When a beadle next calls out that it has seen them.</summary>
    [ViewVariables]
    public TimeSpan NextSeen;
}

/// <summary>One who has gone to live where the song doesn't carry. They talk, and come along if they are asked.</summary>
[RegisterComponent, Access(typeof(WGDissenterSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGInHidingComponent : Component
{
    /// <summary>Which of them they are. The first two know where a box stands that somebody could be woken with.</summary>
    [ViewVariables]
    public int Number;

    /// <summary>They live on the roads, and hum with the rest so as not to be noticed. It isn't in tune.</summary>
    [DataField]
    public bool Hums;

    [ViewVariables]
    public TimeSpan NextHum;
}

/// <summary>One whom the beadles have taken back. They walk off, and are gone once nobody sees them.</summary>
[RegisterComponent, Access(typeof(WGDissenterSystem))]
public sealed partial class WGTakenBackComponent : Component
{
    [ViewVariables]
    public TimeSpan Since;
}

/// <summary>On the Shard's ground: where its people hide, and who is there.</summary>
[RegisterComponent, Access(typeof(WGDissenterSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGHidesComponent : Component
{
    [ViewVariables]
    public readonly List<WGHide> Hides = new();
}

/// <summary>One place somebody hides in.</summary>
public sealed class WGHide
{
    public required EntityCoordinates At;
    public required bool Road;
    public EntityUid? Who;
}

/// <summary>Raised broadcast when one of the Shard's people has been brought to a station alive.</summary>
[ByRefEvent]
public readonly record struct WGDissenterHomeEvent(EntityUid Mob, EntityUid? By);
