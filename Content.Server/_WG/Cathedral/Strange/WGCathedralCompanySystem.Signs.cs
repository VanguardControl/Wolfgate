using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.News;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.Medical.CrewMonitoring;
using Content.Server.Medical.SuitSensors;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Medical.SuitSensor;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>Two more signs of whoever walks with a crew: a reading on their monitor, and a ship's door that waits a moment for one more.</summary>
public sealed partial class WGCathedralCompanySystem
{
    /// <summary>What sends the reading: something with a transmitter and nothing to see.</summary>
    private static readonly EntProtoId Nobody = "WGCathedralNobody";

    /// <summary>Tiles to a door that waits, how soon before it would close it is held, and for how long.</summary>
    private const float DoorWithin = 2.5f;
    private static readonly TimeSpan Closing = TimeSpan.FromSeconds(1.2), Waits = TimeSpan.FromSeconds(3);

    /// <summary>How long a crew has been there before the monitor counts one more, and how often it does.</summary>
    private static readonly TimeSpan Counted = TimeSpan.FromSeconds(WGCathedralBreath.Length * 5), Reads = TimeSpan.FromSeconds(2);

    [Dependency] private DeviceNetworkSystem _network = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SingletonDeviceNetServerSystem _servers = default!;
    [Dependency] private SuitSensorSystem _sensors = default!;

    private readonly HashSet<Entity<AirlockComponent>> _near = new();
    private readonly HashSet<EntityUid> _held = new();
    private readonly Dictionary<string, EntityUid> _nobodies = new();
    private TimeSpan _nextReading;

    private void InitializeSigns()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _held.Clear();
            _nobodies.Clear();
            _voices.Clear();
            _answers.Clear();
        });
    }

    /// <summary>An airlock that is about to close behind a visitor waits, once each time it is opened.</summary>
    private void HoldDoor(EntityUid mob, TimeSpan now)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(mob).Coordinates, DoorWithin, _near);
        foreach (var airlock in _near)
        {
            if (!TryComp<DoorComponent>(airlock, out var door))
                continue;

            if (door.State != DoorState.Open)
                _held.Remove(airlock);
            else if (door.NextStateChange is { } next && next - now <= Closing && _held.Add(airlock))
                _doors.SetNextStateChange(airlock, Waits, door);
        }
    }

    /// <summary>Adds one extra healthy member to a crew monitor for each crew that has been there long enough.</summary>
    private void UpdateReadings(TimeSpan now)
    {
        if (now < _nextReading)
            return;

        _nextReading = now + Reads;
        var crews = new Dictionary<string, List<Entity<WGCathedralVisitorComponent>>>();
        var visitors = EntityQueryEnumerator<WGCathedralCompanyComponent, WGCathedralVisitorComponent>();
        while (visitors.MoveNext(out var uid, out _, out var visitor))
        {
            if (visitor.Quiet || now < visitor.Came + Counted || _crews.CrewRadioName(uid) is var crew && crew == Loc.GetString("wg-round-setup-radio"))
                continue;

            if (!crews.TryGetValue(crew, out var members))
                crews[crew] = members = new List<Entity<WGCathedralVisitorComponent>>();
            members.Add((uid, visitor));
        }

        foreach (var (crew, nobody) in _nobodies.ToArray())
        {
            if (crews.ContainsKey(crew) && !TerminatingOrDeleted(nobody))
                continue;

            QueueDel(nobody);
            _nobodies.Remove(crew);
        }

        foreach (var (crew, members) in crews)
        {
            Read(crew, members);
        }
    }

    private void Read(string crew, List<Entity<WGCathedralVisitorComponent>> members)
    {
        // It is one of them as far as the monitor can tell, so it reads as one of theirs does.
        var one = members[0];
        SuitSensorStatus? theirs = null;
        foreach (var member in members)
        {
            if (!_inventory.TryGetSlotEntity(member, "jumpsuit", out var suit) || !HasComp<SuitSensorComponent>(suit) || _sensors.GetSensorState(suit.Value) is not { } reading)
                continue;

            (one, theirs) = (member, reading);
            break;
        }

        if (theirs == null || Transform(one).MapUid is not { } map
            || !_servers.TryGetActiveServerAddress<CrewMonitoringServerComponent>(Transform(one).MapID, out var address))
            return;

        var middle = Vector2.Zero;
        foreach (var member in members)
        {
            middle += _transform.GetWorldPosition(member) / members.Count;
        }

        if (!_nobodies.TryGetValue(crew, out var nobody))
            _nobodies[crew] = nobody = SpawnAttachedTo(Nobody, new EntityCoordinates(map, middle));
        if (!TryComp<DeviceNetworkComponent>(nobody, out var device) || device.TransmitFrequency == null || !_network.IsAddressPresent(device.DeviceNetId, address))
            return;

        var status = new SuitSensorStatus(GetNetEntity(nobody), one.Comp.Kept, theirs.Job, theirs.JobIcon, theirs.JobDepartments, theirs.LocationName) { IsAlive = true };
        if (theirs.TotalDamage != null)
            (status.TotalDamage, status.TotalDamageThreshold) = (0, theirs.TotalDamageThreshold);
        if (theirs.Coordinates != null)
            status.Coordinates = GetNetCoordinates(new EntityCoordinates(map, middle));
        _network.QueuePacket(nobody, address, _sensors.SuitSensorToPacket(status), device: device);
    }
}
