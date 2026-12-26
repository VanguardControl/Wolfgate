using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Item;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Wall;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.TidyMagnet;

/// <summary>
/// Runs tidy magnets. On a slow timer each looks over its area, notes how long every loose item has lain there, and
/// holds the ones that lay long enough with the ore magnet's arc. An item stays where it is until its hold comes due and
/// is then moved in one step, so whatever breaks the hold leaves it on the floor.
/// </summary>
public sealed partial class WGTidyMagnetSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Time between walks of the magnets.</summary>
    private static readonly TimeSpan WalkInterval = TimeSpan.FromSeconds(0.25);

    /// <summary>Items one scan readies, and items it checks for them.</summary>
    private const int MaxReady = 16;
    private const int MaxChecks = 64;

    /// <summary>How far an item may shift, in metres, and still count as untouched.</summary>
    private const float MovedDistance = 0.1f;

    /// <summary>How far out of its wall a wall unit looks from.</summary>
    private const float WallOffset = 0.6f;

    private readonly HashSet<Entity<ItemComponent>> _nearby = new();
    private readonly List<(EntityUid Item, float Distance)> _waited = new();
    private readonly List<EntityUid> _done = new();

    private TimeSpan _nextWalk;
    private bool _stationOn;
    private bool _hullOn;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTidyMagnetComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGTidyMagnetComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGHullTidyMagnetComponent, MapInitEvent>(OnHullMapInit);
        Subs.CVar(_cfg, WGTidyMagnetCVars.Station, value => _stationOn = value, true);
        Subs.CVar(_cfg, WGTidyMagnetCVars.Hull, value => _hullOn = value, true);
        InitializeRules();
        InitializeUi();
    }

    private void OnMapInit(Entity<WGTidyMagnetComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextScan = _timing.CurTime + ent.Comp.ScanInterval;
    }

    private void OnShutdown(Entity<WGTidyMagnetComponent> ent, ref ComponentShutdown args)
    {
        ReleaseAll(ent.Comp);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextWalk)
            return;

        _nextWalk = now + WalkInterval;
        var query = EntityQueryEnumerator<WGTidyMagnetComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var magnet, out var xform))
        {
            SetStatus((uid, magnet), Step((uid, magnet, xform), CompOrNull<WGHullTidyMagnetComponent>(uid), now));
        }
    }

    /// <summary>One walk's work for a magnet. Returns what it is doing.</summary>
    private WGTidyMagnetStatus Step(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        TimeSpan now)
    {
        var (uid, magnet, xform) = ent;
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return Rest(magnet, WGTidyMagnetStatus.Off);

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        // Speed is noted even while switched off, so a ship that just stopped doesn't count as standing.
        if (hull != null)
            WatchSpeed(hull, gridUid, now);

        if (!xform.Anchored || !(hull == null ? _stationOn : _hullOn))
            return Rest(magnet, WGTidyMagnetStatus.Off);

        if (!this.IsPowered(uid, EntityManager))
            return Rest(magnet, WGTidyMagnetStatus.NoPower);

        // Drawn as soon as there is power, so a hull breached later still counts as inside.
        if (hull != null && hull.MappedGrid != gridUid)
            MapOutside(ent, hull, grid, now);

        if (!magnet.Settings.Enabled && hull?.PassEnd == null)
            return Rest(magnet, hull == null ? WGTidyMagnetStatus.Off : WGTidyMagnetStatus.Ready);

        if (hull != null && HullStop(magnet, hull, xform, now) is { } stop)
            return Rest(magnet, stop);

        if (CheckTarget(ent, grid, out var target) is { } trouble)
        {
            // Lying times run on, so the magnet picks up where it was once the target has room again.
            ReleaseAll(magnet);
            magnet.Ready.Clear();
            return trouble;
        }

        if (now >= magnet.NextScan)
        {
            magnet.NextScan = now + magnet.ScanInterval;
            if (hull != null && now >= hull.NextOutside)
                MapOutside(ent, hull, grid, now);

            Scan(ent, hull, grid, target, now);
        }

        UpdatePulls(ent, hull, grid, target, now);
        var full = magnet.Status == WGTidyMagnetStatus.TargetFull && magnet.Ready.Count > 0;
        if (now >= magnet.NextPickup && magnet.Pulling.Count < magnet.MaxPulls)
        {
            magnet.NextPickup = now + TimeSpan.FromSeconds(magnet.Settings.Wait);
            full = !PickUp(ent, hull, grid, target, now);
        }

        if (magnet.Pulling.Count > 0)
            return WGTidyMagnetStatus.Working;

        return full ? WGTidyMagnetStatus.TargetFull : WGTidyMagnetStatus.Idle;
    }

    /// <summary>Lets everything go and forgets how long it lay.</summary>
    private WGTidyMagnetStatus Rest(WGTidyMagnetComponent magnet, WGTidyMagnetStatus status)
    {
        ReleaseAll(magnet);
        magnet.Ready.Clear();
        magnet.Seen.Clear();
        return status;
    }

    /// <summary>Notes what lies in the area and readies, nearest first, what has lain there long enough.</summary>
    private void Scan(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        Entity<MapGridComponent> grid, TidyTarget target, TimeSpan now)
    {
        var (uid, magnet, xform) = ent;
        magnet.Ready.Clear();
        magnet.ScanCount++;
        _waited.Clear();

        var origin = _transform.GetMapCoordinates(uid, xform);
        var range = AreaRange(magnet.Settings);
        GatherPeople(origin, range + magnet.PeopleRange, hull, grid);

        _nearby.Clear();
        // Approximate skips the exact shape test per item; InArea checks the centre.
        _lookup.GetEntitiesInRange(origin, range, _nearby,
            LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate);
        foreach (var (item, _) in _nearby)
        {
            if (!InArea(ent, hull, grid, target, item, out var position))
                continue;

            // Anything that moved, or that somebody stands beside, starts over. What drifts by a hull never lies still.
            var untouched = magnet.Seen.TryGetValue(item, out var seen) &&
                            (hull != null || Vector2.DistanceSquared(seen.Position, position) <= MovedDistance * MovedDistance);
            var since = untouched && !NearPeople(item, magnet.PeopleRange) ? seen.Since : now;
            magnet.Seen[item] = new WGTidySeen(position, since, magnet.ScanCount);
            if (now - since >= TimeSpan.FromSeconds(magnet.Settings.LyingSeconds) && !magnet.Pulling.ContainsKey(item))
                _waited.Add((item, Vector2.DistanceSquared(_transform.GetMapCoordinates(item).Position, origin.Position)));
        }

        _done.Clear();
        foreach (var (item, seen) in magnet.Seen)
        {
            if (seen.Scan != magnet.ScanCount)
                _done.Add(item);
        }

        foreach (var item in _done)
        {
            magnet.Seen.Remove(item);
        }

        _waited.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        for (var i = 0; i < _waited.Count && i < MaxChecks && magnet.Ready.Count < MaxReady; i++)
        {
            var item = _waited[i].Item;
            if (CanTake(magnet, item, target) && CanSee(ent, hull, item))
                magnet.Ready.Add(item);
        }

        // A pass by hand is over when nothing is left to wait for.
        if (hull != null && (magnet.Seen.Count == 0 || _waited.Count == magnet.Seen.Count && magnet.Ready.Count == 0) &&
            magnet.Pulling.Count == 0)
            hull.PassEnd = null;
    }

    /// <summary>Holds the next ready item the target has room for. Returns false if there were some and it had none.</summary>
    private bool PickUp(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        Entity<MapGridComponent> grid, TidyTarget target, TimeSpan now)
    {
        var (uid, magnet, xform) = ent;
        var full = false;
        for (var i = 0; i < magnet.Ready.Count; i++)
        {
            var item = magnet.Ready[i];
            if (!StillGood(ent, hull, grid, target, item))
            {
                magnet.Ready.RemoveAt(i--);
                continue;
            }

            var room = RoomFor(magnet, target, item);
            if (room == TidyRoom.Full)
            {
                full = true;
                continue;
            }

            magnet.Ready.RemoveAt(i--);
            if (room != TidyRoom.Fits)
                continue;

            var distance = (_transform.GetMapCoordinates(item).Position - _transform.GetMapCoordinates(uid, xform).Position).Length();
            var end = now + TimeSpan.FromSeconds(magnet.PullTimeBase + distance * magnet.PullTimePerMetre);
            var pulled = EnsureComp<WGOreMagnetPulledComponent>(item);
            pulled.Magnet = uid;
            pulled.Start = now;
            pulled.End = end;
            Dirty(item, pulled);
            magnet.Pulling[item] = end;
            return true;
        }

        return !full;
    }

    /// <summary>Delivers the items whose hold came due and lets go of any that were picked up, moved or joined by someone.</summary>
    private void UpdatePulls(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        Entity<MapGridComponent> grid, TidyTarget target, TimeSpan now)
    {
        var magnet = ent.Comp1;
        if (magnet.Pulling.Count == 0)
            return;

        _done.Clear();
        foreach (var (item, end) in magnet.Pulling)
        {
            if (TerminatingOrDeleted(item) || _container.IsEntityInContainer(item) || now >= end)
                _done.Add(item);
        }

        foreach (var item in _done)
        {
            magnet.Pulling.Remove(item);
            if (TerminatingOrDeleted(item))
                continue;

            RemComp<WGOreMagnetPulledComponent>(item);
            if (StillGood(ent, hull, grid, target, item) && RoomFor(magnet, target, item) == TidyRoom.Fits)
                Deliver(ent, target, item);
        }
    }

    /// <summary>Whether an item readied or held a moment ago may still be moved.</summary>
    private bool StillGood(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        Entity<MapGridComponent> grid, TidyTarget target, EntityUid item)
    {
        var magnet = ent.Comp1;
        if (TerminatingOrDeleted(item) || !InArea(ent, hull, grid, target, item, out var position) ||
            !CanTake(magnet, item, target) || !CanSee(ent, hull, item))
            return false;

        if (hull == null && magnet.Seen.TryGetValue(item, out var seen) &&
            Vector2.DistanceSquared(seen.Position, position) > MovedDistance * MovedDistance)
            return false;

        GatherPeople(_transform.GetMapCoordinates(item), magnet.PeopleRange + 1f, hull, grid);
        return !NearPeople(item, magnet.PeopleRange);
    }

    /// <summary>Whether the machine has sight of the item, or doesn't need it.</summary>
    private bool CanSee(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull, EntityUid item)
    {
        var (uid, magnet, xform) = ent;
        // A ship's magnet always works through its own hull.
        if (hull != null || magnet.Settings.ThroughWalls)
            return true;

        var origin = _transform.GetMapCoordinates(uid, xform);
        if (HasComp<WallMountComponent>(uid))
        {
            var facing = _transform.GetWorldRotation(xform).RotateVec(-Vector2.UnitY);
            origin = new MapCoordinates(origin.Position + facing * WallOffset, origin.MapId);
        }

        // The state overload with a static lambda avoids allocating a closure per raycast.
        return _examine.InRangeUnOccluded(origin, _transform.GetMapCoordinates(item), 0f, (Magnet: uid, Item: item),
            static (e, s) => e == s.Magnet || e == s.Item);
    }

    private void ReleaseAll(WGTidyMagnetComponent magnet)
    {
        foreach (var item in magnet.Pulling.Keys)
        {
            if (!TerminatingOrDeleted(item))
                RemComp<WGOreMagnetPulledComponent>(item);
        }

        magnet.Pulling.Clear();
    }

    /// <summary>Notes what the magnet is doing: its sprite, its power draw and any open window follow.</summary>
    private void SetStatus(Entity<WGTidyMagnetComponent> ent, WGTidyMagnetStatus status)
    {
        if (ent.Comp.Status == status)
            return;

        ent.Comp.Status = status;
        _appearance.SetData(ent, WGTidyMagnetVisuals.State, status switch
        {
            WGTidyMagnetStatus.Off or WGTidyMagnetStatus.NoPower => WGTidyMagnetLook.Off,
            WGTidyMagnetStatus.Working => WGTidyMagnetLook.Working,
            WGTidyMagnetStatus.TargetFull or WGTidyMagnetStatus.TargetGone or WGTidyMagnetStatus.TargetLocked =>
                WGTidyMagnetLook.Full,
            _ => WGTidyMagnetLook.Idle,
        });

        if (TryComp<ApcPowerReceiverComponent>(ent, out var receiver))
            receiver.Load = status == WGTidyMagnetStatus.Working ? ent.Comp.WorkingLoad : ent.Comp.IdleLoad;

        UpdateUi(ent);
    }
}
