using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.SearchDrone;

/// <summary>A console that sells the Viper Group's search drones and runs the ones they own.</summary>
[RegisterComponent]
public sealed partial class WGSearchDroneConsoleComponent : Component
{
    /// <summary>The packed drones on sale, cheapest first.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Drones = new();
}

/// <summary>A search drone as it is delivered, too big to carry. Activated in open space, it launches and is spent.</summary>
[RegisterComponent]
public sealed partial class WGSearchDronePackedComponent : Component
{
    /// <summary>What a Viper pays for it.</summary>
    [DataField(required: true)]
    public int Price;

    /// <summary>What it becomes once it is launched.</summary>
    [DataField(required: true)]
    public EntProtoId Flying;
}

/// <summary>A launched search drone. It scans the ships it comes across for its target. How it flies is on its flight component.</summary>
[RegisterComponent]
public sealed partial class WGSearchDroneComponent : Component
{
    /// <summary>Within this many metres it notices any ship, however cold.</summary>
    [DataField]
    public float NoticeRange = 1000f;

    /// <summary>How close it has to be to scan a ship.</summary>
    [DataField]
    public float ScanRange = 500f;

    /// <summary>How long a scan takes.</summary>
    [DataField]
    public TimeSpan ScanTime = TimeSpan.FromSeconds(10);

    /// <summary>How long it goes after one ship before it gives up on it, on top of the straight flight there.</summary>
    [DataField]
    public TimeSpan ChaseTime = TimeSpan.FromMinutes(2);

    /// <summary>How long it leaves a ship alone after a find, or once one has got away from it, as by docking or cloaking.</summary>
    [DataField]
    public TimeSpan IgnoreTime = TimeSpan.FromMinutes(10);

    /// <summary>How long it shadows its target.</summary>
    [DataField]
    public TimeSpan ShadowTime = TimeSpan.FromMinutes(5);

    /// <summary>How often it reports while it shadows.</summary>
    [DataField]
    public TimeSpan ShadowReport = TimeSpan.FromMinutes(1);

    /// <summary>Damage it repairs each second.</summary>
    [DataField]
    public float Repair = 1f;

    /// <summary>How far off it shows on radar.</summary>
    [DataField]
    public float RadarRange = 1000f;

    /// <summary>The same in quiet flight.</summary>
    [DataField]
    public float QuietRadarRange = 500f;
}

[Serializable, NetSerializable]
public enum WGSearchDroneUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum WGSearchDroneVisuals : byte
{
    /// <summary>Whether the lens and the engine are lit.</summary>
    Running,
}

/// <summary>The toggles a Viper sets on a drone, before launch or in flight.</summary>
[Flags, Serializable, NetSerializable]
public enum WGSearchDroneOptions : byte
{
    None = 0,

    /// <summary>Stop and scan nothing.</summary>
    Pause = 1 << 0,

    /// <summary>Keep to the middle of the sector, where the stations are.</summary>
    StayCentral = 1 << 1,

    /// <summary>Half speed, and a shorter reach on radar.</summary>
    QuietFlight = 1 << 2,

    /// <summary>Stay with the target for a while after a find.</summary>
    Shadow = 1 << 3,

    /// <summary>Destroy itself after a find.</summary>
    RetireOnFind = 1 << 4,

    /// <summary>Call each sighting on the Viper channel.</summary>
    RadioCall = 1 << 5,
}

/// <summary>What the console says of a drone.</summary>
[Serializable, NetSerializable]
public enum WGSearchDroneStatus : byte
{
    /// <summary>Delivered and not launched yet.</summary>
    Waiting,
    Flying,
    Paused,

    /// <summary>The ship or the body it is set to find no longer exists, or the person is in cryosleep and may yet wake up.</summary>
    Gone,
}

/// <summary>A drone on sale. <paramref name="Sensors"/> is its reach against a ship's own radar, 1 for the same.</summary>
[Serializable, NetSerializable]
public readonly record struct WGSearchDroneOffer(EntProtoId Drone, int Price, float Speed, float Sensors);

/// <summary>A drone the Vipers own. <paramref name="Flying"/> is the drone in flight, null until it is launched.</summary>
[Serializable, NetSerializable]
public readonly record struct WGSearchDroneRow(int Id, EntProtoId Drone, string Target, WGSearchDroneStatus Status,
    WGSearchDroneOptions Options, NetEntity? Flying = null);

/// <summary>
/// Where a drone saw its target, or where the drone itself was lost. <paramref name="Ship"/> is the ship a person was aboard.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct WGSearchDroneSighting(TimeSpan At, EntProtoId Drone, string Target, string? Ship, Vector2 Position,
    bool Lost = false);

/// <summary>Something a drone can be set to find. <paramref name="Lit"/> is a ship already showing its IFF.</summary>
[Serializable, NetSerializable]
public readonly record struct WGSearchDroneTarget(string Name, bool Person, bool Lit);

/// <summary>What the console shows, sent to each viewer alone, since the balance is theirs.</summary>
[Serializable, NetSerializable]
public sealed class WGSearchDroneStateMessage(
    List<WGSearchDroneOffer> offers,
    List<WGSearchDroneRow> drones,
    List<WGSearchDroneSighting> sightings,
    int places,
    int? balance,
    NetEntity? camera = null) : BoundUserInterfaceMessage
{
    public readonly List<WGSearchDroneOffer> Offers = offers;
    public readonly List<WGSearchDroneRow> Drones = drones;

    /// <summary>The latest sightings, newest first.</summary>
    public readonly List<WGSearchDroneSighting> Sightings = sightings;

    /// <summary>How many drones the Group may own at once.</summary>
    public readonly int Places = places;

    /// <summary>The viewer's bank balance, or null when they have no account the console can use.</summary>
    public readonly int? Balance = balance;

    /// <summary>The drone whose camera the viewer has on.</summary>
    public readonly NetEntity? Camera = camera;
}

/// <summary>Everything a drone can be set to find, sent once the console is open.</summary>
[Serializable, NetSerializable]
public sealed class WGSearchDroneTargetsMessage(List<WGSearchDroneTarget> targets) : BoundUserInterfaceMessage
{
    public readonly List<WGSearchDroneTarget> Targets = targets;
}

/// <summary>Sent by the window once it is open, for the state and the targets.</summary>
[Serializable, NetSerializable]
public sealed class WGSearchDroneRefreshMessage : BoundUserInterfaceMessage;

/// <summary>Buys a drone, set to a ship or a person by name.</summary>
[Serializable, NetSerializable]
public sealed class WGSearchDroneBuyMessage(EntProtoId drone, string target, bool person) : BoundUserInterfaceMessage
{
    public readonly EntProtoId Drone = drone;
    public readonly string Target = target;
    public readonly bool Person = person;
}

/// <summary>Turns one toggle of a drone on or off.</summary>
[Serializable, NetSerializable]
public sealed class WGSearchDroneOptionMessage(int id, WGSearchDroneOptions option, bool on) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
    public readonly WGSearchDroneOptions Option = option;
    public readonly bool On = on;
}

/// <summary>Turns the camera on for a drone in flight, or off with none.</summary>
[Serializable, NetSerializable]
public sealed class WGSearchDroneCameraMessage(int? id) : BoundUserInterfaceMessage
{
    public readonly int? Id = id;
}

/// <summary>Destroys a drone, launched or not.</summary>
[Serializable, NetSerializable]
public sealed class WGSearchDroneDestroyMessage(int id) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
}
