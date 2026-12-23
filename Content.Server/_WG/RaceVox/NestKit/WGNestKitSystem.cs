using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.Atmos.Piping.Unary.EntitySystems;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.NodeContainer.Nodes;
using Content.Shared._WG.RaceVox;
using Content.Shared.Atmos;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.NodeContainer;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Content.Shared.Wall;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVox.NestKit;

/// <summary>
/// A flatpack that turns a small sealed room into one a Vox can breathe in. Its machines only run while the alarm that
/// comes with them hangs on a wall and tells everyone else what the air is.
/// </summary>
public sealed partial class WGNestKitSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private DeviceListSystem _devices = default!;
    [Dependency] private GasVentPumpSystem _vents = default!;
    [Dependency] private GasVentScrubberSystem _scrubbers = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly AtmosDirection[] Ways = { AtmosDirection.North, AtmosDirection.South, AtmosDirection.East, AtmosDirection.West };

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNestKitPackComponent, InteractUsingEvent>(OnUnpack, before: new[] { typeof(SharedFlatpackSystem) });
        SubscribeLocalEvent<WGNestKitComponent, MapInitEvent>(OnKitMapInit);
        SubscribeLocalEvent<WGNestMachineComponent, ComponentStartup>(OnMachineStartup);
        SubscribeLocalEvent<WGNestAlarmPackComponent, AfterInteractEvent>(OnAlarmUsed);
        SubscribeLocalEvent<WGNestAlarmPackComponent, WGHangNestAlarmDoAfterEvent>(OnAlarmHung);
        SubscribeLocalEvent<WGNestAlarmComponent, EntityTerminatingEvent>(OnAlarmGone);
        SubscribeLocalEvent<WGNestAlarmComponent, ExaminedEvent>(OnAlarmExamined);
    }

    #region Unpacking

    // Flatpacks and WGFlatpackFootprint look for floor and room; this looks at the air and the pipes.
    private void OnUnpack(Entity<WGNestKitPackComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<FlatpackComponent>(ent, out var flatpack) || !_tool.HasQuality(args.Used, flatpack.QualityNeeded)
            || _container.IsEntityInContainer(ent))
            return;

        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        if (Refusal(ent.Comp, (gridUid, grid), _map.TileIndicesFor(gridUid, grid, xform.Coordinates)) is not { } refusal)
            return;

        _popup.PopupEntity(Loc.GetString(refusal), ent, args.User);
        args.Handled = true;
    }

    /// <summary>Why a nest can't be set out here, or null if it can.</summary>
    private string? Refusal(WGNestKitPackComponent pack, Entity<MapGridComponent> grid, Vector2i center)
    {
        if (FindRoom(grid, center, pack.MaxRoom) is not { } room)
            return "wg-nest-kit-not-sealed";

        foreach (var offset in pack.Tiles)
        {
            if (!room.Contains(center + offset))
                return "flatpack-unpack-no-room";

            if (HasPipe(grid, center + offset))
                return "wg-nest-kit-pipes";
        }

        return null;
    }

    /// <summary>The tiles air can reach from here, or null if it gets out to space or to more tiles than allowed.</summary>
    private HashSet<Vector2i>? FindRoom(Entity<MapGridComponent> grid, Vector2i start, int most)
    {
        var room = new HashSet<Vector2i> { start };
        var open = new Queue<Vector2i>();
        open.Enqueue(start);
        while (open.TryDequeue(out var tile))
        {
            foreach (var way in Ways)
            {
                var next = tile.Offset(way);
                if (room.Contains(next) || _atmosphere.IsTileAirBlocked(grid, tile, way, grid.Comp)
                    || _atmosphere.IsTileAirBlocked(grid, next, way.GetOpposite(), grid.Comp))
                    continue;

                if (!_map.TryGetTileRef(grid.Owner, grid.Comp, next, out var floor) || floor.Tile.IsEmpty || room.Count >= most)
                    return null;

                room.Add(next);
                open.Enqueue(next);
            }
        }

        return room;
    }

    private bool HasPipe(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(grid.Owner, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (TryComp<NodeContainerComponent>(uid.Value, out var nodes) && nodes.Nodes.Values.Any(node => node is PipeNode))
                return true;
        }

        return false;
    }

    private void OnKitMapInit(Entity<WGNestKitComponent> ent, ref MapInitEvent args)
    {
        QueueDel(ent);
        var xform = Transform(ent);
        if (xform.GridUid == null)
            return;

        var coords = xform.Coordinates;
        foreach (var piece in ent.Comp.Pieces)
        {
            // Pipes face the way they are spawned.
            var uid = SpawnAttachedTo(piece.Id, coords.Offset(piece.Offset), rotation: piece.Facing.ToAngle());
            if (piece.Anchor)
                _transform.AnchorEntity(uid);
        }
    }

    #endregion

    #region Machines

    // A vent doesn't save whether it was on.
    private void OnMachineStartup(Entity<WGNestMachineComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<GasVentPumpComponent>(ent, out var vent))
            vent.Enabled = ent.Comp.Running;
    }

    private void SetRunning(Entity<WGNestMachineComponent> ent, bool running)
    {
        ent.Comp.Running = running;
        if (TryComp<GasVentPumpComponent>(ent, out var vent))
            _vents.WgSetEnabled((ent, vent), running);

        if (TryComp<GasVentScrubberComponent>(ent, out var scrubber))
            _scrubbers.WgSetEnabled((ent, scrubber), running);
    }

    #endregion

    #region The alarm

    private void OnAlarmUsed(Entity<WGNestAlarmPackComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } wall || !_tag.HasTag(wall, WallTag))
            return;

        args.Handled = true;
        TryHang(ent, args.User, wall);
    }

    /// <summary>Begins to hang the alarm on a wall, or says why not.</summary>
    public bool TryHang(Entity<WGNestAlarmPackComponent> ent, EntityUid user, EntityUid wall)
    {
        return CanHang(ent, user, wall, out _, out _) && _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.HangTime,
            new WGHangNestAlarmDoAfterEvent(), ent, wall, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private bool CanHang(Entity<WGNestAlarmPackComponent> ent, EntityUid user, EntityUid wall, out Direction facing, out List<Entity<WGNestMachineComponent>> machines)
    {
        facing = Direction.Invalid;
        machines = new List<Entity<WGNestMachineComponent>>();
        var xform = Transform(wall);
        if (!xform.Anchored || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var way = _map.TileIndicesFor(gridUid, grid, _transform.GetMapCoordinates(user)) - tile;
        string? refusal = null;
        if (Math.Abs(way.X) + Math.Abs(way.Y) != 1)
            refusal = "wg-nest-alarm-crooked";
        else if (IsFaceTaken((gridUid, grid), tile, facing = way.AsDirection()))
            refusal = "wg-nest-alarm-taken";
        else if ((machines = FindMachines(ent.Comp, wall, gridUid)).Count == 0)
            refusal = "wg-nest-alarm-no-machines";

        if (refusal == null)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), wall, user);
        return false;
    }

    private bool IsFaceTaken(Entity<MapGridComponent> grid, Vector2i tile, Direction facing)
    {
        var anchored = _map.GetAnchoredEntities(grid.Owner, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<WallMountComponent>(uid.Value) && Transform(uid.Value).LocalRotation.GetCardinalDir() == facing)
                return true;
        }

        return false;
    }

    /// <summary>The nest machines near a wall: those no alarm looks after yet, or all of them if there are none.</summary>
    private List<Entity<WGNestMachineComponent>> FindMachines(WGNestAlarmPackComponent pack, EntityUid wall, EntityUid grid)
    {
        var all = new List<Entity<WGNestMachineComponent>>();
        var free = new List<Entity<WGNestMachineComponent>>();
        var coords = Transform(wall).Coordinates;
        var query = EntityQueryEnumerator<WGNestMachineComponent, DeviceNetworkComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var machine, out var device, out var xform))
        {
            if (xform.GridUid != grid || !_transform.InRange(xform.Coordinates, coords, pack.Range))
                continue;

            all.Add((uid, machine));
            if (device.DeviceLists.Count == 0)
                free.Add((uid, machine));
        }

        return free.Count > 0 ? free : all;
    }

    private void OnAlarmHung(Entity<WGNestAlarmPackComponent> ent, ref WGHangNestAlarmDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } wall || TerminatingOrDeleted(wall)
            || !CanHang(ent, args.User, wall, out var facing, out var machines))
            return;

        args.Handled = true;
        var alarm = SpawnAttachedTo(ent.Comp.Alarm, Transform(wall).Coordinates, rotation: facing.ToAngle());
        _devices.UpdateDeviceList(alarm, machines.Select(machine => machine.Owner));
        foreach (var machine in machines)
        {
            SetRunning(machine, true);
        }

        QueueDel(ent);
    }

    // Before its device list is emptied.
    private void OnAlarmGone(Entity<WGNestAlarmComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TryComp<DeviceListComponent>(ent, out var list))
            return;

        foreach (var device in _devices.GetAllDevices(ent, list))
        {
            if (!TerminatingOrDeleted(device) && TryComp<WGNestMachineComponent>(device, out var machine))
                SetRunning((device, machine), false);
        }
    }

    private void OnAlarmExamined(Entity<WGNestAlarmComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ReadAir(ent)));
    }

    /// <summary>What the alarm says of the air at its machines, for those who breathe oxygen and for Vox.</summary>
    public string ReadAir(Entity<WGNestAlarmComponent> ent)
    {
        if (!TryComp<DeviceListComponent>(ent, out var list))
            return "wg-nest-alarm-nothing";

        foreach (var device in _devices.GetAllDevices(ent, list))
        {
            if (!HasComp<WGNestMachineComponent>(device) || _atmosphere.GetContainingMixture(device) is not { } air || air.TotalMoles <= 0f)
                continue;

            var share = air.GetMoles(Gas.Oxygen) / air.TotalMoles;
            if (share * air.Pressure < ent.Comp.LeastOxygen)
                return share > ent.Comp.MostOxygen ? "wg-nest-alarm-nobody" : "wg-nest-alarm-vox-air";

            return "wg-nest-alarm-oxygen";
        }

        return "wg-nest-alarm-nothing";
    }

    #endregion
}
