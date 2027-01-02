using System.Linq;
using System.Numerics;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Performance;
using Content.Server._WG.PlanetPois;
using Content.Server.Atmos.Components;
using Content.Server.Construction.Components;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Storage.Components;
using Content.Server.Traitor.Uplink.SurplusBundle;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Lattice;
using Content.Shared.Access.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Climbing.Components;
using Content.Shared.Containers;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.Lock;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Paper;
using Content.Shared.Power.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>On the ship that lies in the Mirror Dock.</summary>
[RegisterComponent, Access(typeof(WGMirrorDockSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGMirrorShipComponent : Component
{
    /// <summary>The door that is by the path, and what is still hot.</summary>
    [ViewVariables]
    public EntityUid? Door, Cup;

    /// <summary>What has been aboard from the beginning. Anything else was brought.</summary>
    public readonly HashSet<EntityUid> Own = new();
}

/// <summary>A ship that has landed on the Shard, and who came in her.</summary>
public sealed record WGMirroredShip(ProtoId<VesselPrototype> Hull, string Name, List<string> Crew, bool Dead, bool Hunted);

/// <summary>The Mirror Dock: a rotted copy of the last ship to land, laid out while nobody is near.</summary>
public sealed partial class WGMirrorDockSystem : EntitySystem
{
    /// <summary>Tiles from the berth within which nothing about it changes while a visitor is there, and the widest hull it takes.</summary>
    private const float Unseen = 40f, Widest = 60f;

    /// <summary>The share of her windows and of her walls that are gone, and of her deck that the ash has come over.</summary>
    private const float Broken = 0.35f, Holed = 0.05f, Ashen = 0.3f, Webbed = 0.05f;

    /// <summary>Last entries for each way a visit can be going.</summary>
    private const int Entries = 4;

    private const float Hot = 345f;

    private static readonly ProtoId<VesselPrototype> Dinghy = "Bucket";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly ProtoId<ContentTileDefinition> Ash = "WGFloorCathedralAsh";
    private static readonly EntProtoId Console = "ComputerBroken", Pilot = "WGCathedralMirrorPilot", Tea = "DrinkTeaGlass", Diary = "Paper";
    private static readonly EntProtoId[] Useful = { "MedkitFilled", "Flare" }, Webs = { "Cobweb1", "Cobweb2" };
    private static readonly EntProtoId Locker = "ClosetEmergency";
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedEntityStorageSystem _storage = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGGridDeleteSystem _deletes = default!;
    [Dependency] private WGPlanetPoiSystem _pois = default!;

    private readonly HashSet<EntityUid> _under = new();

    /// <summary>The middle of the berth, and which way the path comes to it.</summary>
    private (EntityCoordinates At, Vector2 Path)? _berth;

    /// <summary>The last to have landed, whose ship lies there, and that ship.</summary>
    private WGMirroredShip? _last, _lies;
    private EntityUid? _ship;

    /// <summary>The ship that is being made to lie there next, and what she is like.</summary>
    private (WGWreckInMaking Wreck, WGMirroredShip Like)? _coming;
    private readonly HashSet<EntityUid> _seen = new();
    private List<Entity<MapGridComponent>> _met = new();
    private TimeSpan _next;

    /// <summary>The ship that lies there now.</summary>
    public EntityUid? Ship => _ship is { } ship && !TerminatingOrDeleted(ship) ? ship : null;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent((ref WGCathedralBuiltEvent args) => _chores.Add(args.Ground, OnBuilt));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Forget());
    }

    private void Forget()
    {
        (_berth, _last, _lies, _ship, _coming) = (null, null, null, null, null);
        _making.Clear();
        _seen.Clear();
        _aboard.Clear();
    }

    private void OnBuilt(Entity<WGCathedralLandComponent> ground)
    {
        if (ground.Comp.Plan is not { } plan || plan.Sites.Where(site => site.Kind == WGCathedralSiteKind.Mirror).Select(site => (WGCathedralSite?) site).FirstOrDefault() is not { } dock)
            return;

        // Its lane is the only path that runs into its box.
        var lane = plan.Cells.Where(cell => cell.Value == WGCathedralCell.Path && dock.Bounds.Enlarged(2).Contains(cell.Key))
            .Select(cell => cell.Key - dock.Heart).OrderByDescending(cell => cell.LengthSquared).FirstOrDefault(new Vector2i(0, -30));
        SetBerth(new EntityCoordinates(ground, Comp<WGCathedralLayerComponent>(ground).Centre + dock.Heart), lane);
    }

    /// <summary>Says where the berth is, and which way the path to it comes from.</summary>
    public void SetBerth(EntityCoordinates at, Vector2 path)
    {
        _berth = (at, path);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        Mind(now);
        if (_coming is { } unmoored && _berth is { } gone && TerminatingOrDeleted(gone.At.EntityId))
        {
            Drop(unmoored.Wreck);
            _coming = null;
        }

        Make();
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        if (_berth is not { } berth || TerminatingOrDeleted(berth.At.EntityId))
            return;

        LookForLanded(berth.At.EntityId);
        KeepWarm();

        // The shipwright keeps it: without them it is only an apron.
        var wanted = _chapels.Kept(WGCathedralChapelKind.Slipway) ? _last : null;
        if (_coming is { } other && other.Like != wanted)
        {
            Drop(other.Wreck);
            _coming = null;
        }

        if (wanted == _lies)
            return;

        // She is made where nobody sees it, and put down when nobody would see that either.
        if (wanted != null)
            _coming ??= (Begin(wanted.Hull), wanted);
        if (_coming is { Wreck: { Ready: false, Failed: false } } || !Alone(berth.At) || !IsFree(berth.At))
            return;

        Clear();
        _lies = wanted;
        if (_coming is { } next)
            Lay(next.Like, next.Wreck);
        _coming = null;
    }

    /// <summary>Remembers each ship that lands with a crew who aren't of the Choir.</summary>
    private void LookForLanded(EntityUid ground)
    {
        var hulls = EntityQueryEnumerator<VesselComponent, MapGridComponent, TransformComponent>();
        while (hulls.MoveNext(out var uid, out var vessel, out _, out var xform))
        {
            if (xform.MapUid != ground || _seen.Contains(uid) || HasComp<WGMirrorShipComponent>(uid))
                continue;

            var crew = _world.Present().Where(visitor => Transform(visitor.Outside).GridUid == uid && !HasComp<WGChoirMemberComponent>(visitor.Mob) && HasComp<MobStateComponent>(visitor.Mob))
                .Select(visitor => Name(visitor.Mob)).ToList();
            if (crew.Count == 0)
                continue;

            _seen.Add(uid);
            _last = new WGMirroredShip(Hull(uid, vessel), Name(uid), crew, false, false);
        }
    }

    /// <summary>What lies there for a ship: her own hull, or a dinghy if she is too big for it.</summary>
    private ProtoId<VesselPrototype> Hull(EntityUid ship, VesselComponent vessel)
    {
        return !TryComp<MapGridComponent>(ship, out var plates) || Fits(plates) ? vessel.VesselId : Dinghy;
    }

    /// <summary>Has a ship lie there that need never have landed, with whoever is aboard now.</summary>
    public void Remember(EntityUid hull)
    {
        if (!TryComp<VesselComponent>(hull, out var vessel))
            return;

        var crew = new List<string>();
        var players = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.GridUid == hull)
                crew.Add(Name(uid));
        }

        if (crew.Count > 0)
            _last = new WGMirroredShip(Hull(hull, vessel), Name(hull), crew, false, false);
    }

    /// <summary>Whether nobody has set a ship of their own down there.</summary>
    private bool IsFree(EntityCoordinates berth)
    {
        var at = _transform.ToMapCoordinates(berth);
        _met.Clear();
        _maps.FindGridsIntersecting(at.MapId, Box2.CenteredAround(at.Position, new Vector2(Widest, Widest)), ref _met, approx: true, includeMap: false);
        return _met.TrueForAll(grid => grid.Owner == berth.EntityId || grid.Owner == _ship || TerminatingOrDeleted(grid));
    }

    /// <summary>Whether no visitor is near enough to see the berth.</summary>
    private bool Alone(EntityCoordinates berth)
    {
        var at = _transform.ToMapCoordinates(berth);
        return _world.Present().All(visitor => HasComp<GhostComponent>(visitor.Mob) || _transform.GetMapCoordinates(visitor.Outside) is var mob && (mob.MapId != at.MapId || (mob.Position - at.Position).Length() > Unseen));
    }

    /// <summary>It is hot whenever anyone looks.</summary>
    private void KeepWarm()
    {
        if (Ship is { } ship && CompOrNull<WGMirrorShipComponent>(ship)?.Cup is { } cup && !TerminatingOrDeleted(cup) && _solutions.TryGetSolution(cup, "drink", out var tea))
            _solutions.SetTemperature(tea.Value, Hot);
    }

    /// <summary>Takes away whatever lies there, but nobody and nothing that was brought there. That is left where the path begins.</summary>
    public void Clear()
    {
        if (Ship is not { } ship)
            return;

        var own = CompOrNull<WGMirrorShipComponent>(ship)?.Own;
        var (at, path) = _berth!.Value;
        // What somebody put away in one of her lockers was brought as well.
        foreach (var uid in Loose(ship).SelectMany(uid => own?.Contains(uid) == true ? Kept(uid) : new[] { uid }).Distinct().ToList())
        {
            if (own?.Contains(uid) == true)
                continue;

            if (HasComp<BuckleComponent>(uid))
                _buckle.TryUnbuckle(uid, null, popup: false);
            _transform.SetCoordinates(uid, at.Offset(path + _random.NextVector2(0.8f)));
        }

        _deletes.QueueDel(ship);
        _ship = null;
    }

    /// <summary>Lays a ship out in the berth as she would be if she had been there for a very long time. Null if her wreck isn't ready.</summary>
    public EntityUid? Lay(WGMirroredShip like, WGWreckInMaking wreck)
    {
        if (_berth is not { } berth || TerminatingOrDeleted(berth.At.EntityId) || !wreck.Ready || TerminatingOrDeleted(wreck.Ship))
            return null;

        var (turn, door) = Berth(wreck.Ship, berth.Path);
        PutDown(wreck, berth.At, turn, door);
        var ship = wreck.Ship;
        var comp = EnsureComp<WGMirrorShipComponent>(ship);
        comp.Door = door;
        _meta.SetEntityName(ship, Loc.GetString("wg-cathedral-mirror-name", ("name", like.Name)));
        Furnish((ship, comp, ship), wreck.Helms, like);
        Crew((ship, comp, ship), like);
        Light(wreck.Lamps);
        foreach (var uid in Loose(ship))
        {
            comp.Own.Add(uid);
            comp.Own.UnionWith(Kept(uid));
        }

        _ship = ship;
        Log.Info($"The Mirror Dock has {ToPrettyString(ship)}, as {like.Hull}.");
        return ship;
    }

    /// <summary>Ages a wreck that is ready and puts it down at a point. What is round a door that is given is left alone.</summary>
    public void PutDown(WGWreckInMaking wreck, EntityCoordinates at, Angle turn, EntityUid? door = null)
    {
        Ruin(wreck.Ship, door);
        Put(wreck.Ship, at, turn);
        Wake(wreck.Ship);
        _pois.SettleWreck(wreck.Ship);
        Close(wreck);
    }

    /// <summary>Makes a loaded hull no ship any more. She is open to the world, so its air does for her.</summary>
    private void Unship(Entity<MapGridComponent> ship)
    {
        EnsureComp<CleanupImmuneComponent>(ship);
        RemComp<VesselComponent>(ship);
        RemComp<GridAtmosphereComponent>(ship);
        RemComp<GasTileOverlayComponent>(ship);
        ship.Comp.CanSplit = false;
    }

    /// <summary>Puts a hull down with her middle on a point and her plates along the ground's tiles. What lay there is moved beside her.</summary>
    public void Put(Entity<MapGridComponent> ship, EntityCoordinates at, Angle turn)
    {
        MakeRoom(ship, at, turn);
        var corner = at.Position - turn.RotateVec(ship.Comp.LocalAABB.Center);
        _transform.SetCoordinates(ship, new EntityCoordinates(at.EntityId, new Vector2(MathF.Round(corner.X), MathF.Round(corner.Y))));
        _transform.SetLocalRotation(ship, turn);
    }

    /// <summary>Moves people, bodies and gear on the ground out from under where a hull is about to be.</summary>
    private void MakeRoom(Entity<MapGridComponent> ship, EntityCoordinates at, Angle turn)
    {
        var middle = _transform.ToMapCoordinates(at);
        var size = ship.Comp.LocalAABB.Size;
        var half = (Math.Abs(MathF.Round((float) Math.Sin(turn))) > 0.5f ? new Vector2(size.Y, size.X) : size) / 2f + new Vector2(1f, 1f);
        _under.Clear();
        _lookup.GetEntitiesIntersecting(middle.MapId, Box2.CenteredAround(middle.Position, half * 2f), _under, LookupFlags.Uncontained);
        foreach (var uid in _under)
        {
            var xform = Transform(uid);
            if (xform.ParentUid != at.EntityId || xform.Anchored || !HasComp<ItemComponent>(uid) && !HasComp<MobStateComponent>(uid) && !HasComp<EntityStorageComponent>(uid))
                continue;

            // Over the nearer side.
            var off = _transform.GetWorldPosition(xform) - middle.Position;
            if (half.X - Math.Abs(off.X) < half.Y - Math.Abs(off.Y))
                off.X = off.X < 0f ? -half.X : half.X;
            else
                off.Y = off.Y < 0f ? -half.Y : half.Y;
            _transform.SetWorldPosition(uid, middle.Position + off);
        }
    }

    private List<EntityUid> Children(EntityUid grid)
    {
        var all = new List<EntityUid>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
            all.Add(child);
        return all;
    }

    /// <summary>What is shut away in a locker or a crate, or in a bag or a box.</summary>
    private EntityUid[] Kept(EntityUid uid)
    {
        if (TryComp<EntityStorageComponent>(uid, out var locker))
            return locker.Contents.ContainedEntities.ToArray();

        return TryComp<StorageComponent>(uid, out var bag) ? bag.Container.ContainedEntities.ToArray() : Array.Empty<EntityUid>();
    }

    /// <summary>Everybody aboard, wherever they sit or hide, and what lies or stands about loose.</summary>
    private List<EntityUid> Loose(EntityUid ship)
    {
        var all = Children(ship).Where(uid => HasComp<ItemComponent>(uid) || HasComp<EntityStorageComponent>(uid) || HasComp<StorageComponent>(uid) || !Transform(uid).Anchored).ToList();
        var mobs = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == ship)
                all.Add(uid);
        }

        return all.Distinct().ToList();
    }

    /// <summary>Takes one thing off a hull unless it is a wall, a door, a window or furniture, and notes where a helm or a lamp was.</summary>
    private void Strip(EntityUid thing, WGWreckInMaking wreck)
    {
        var xform = Transform(thing);
        if (HasComp<ShuttleConsoleComponent>(thing))
        {
            wreck.Helms.Add(xform.Coordinates);
            var dead = SpawnAttachedTo(Console, xform.Coordinates);
            _transform.SetLocalRotation(dead, xform.LocalRotation);
            Del(thing);
            return;
        }

        if (!Stays(thing))
        {
            if (HasComp<PoweredLightComponent>(thing))
                wreck.Lamps.Add((xform.Coordinates, xform.LocalRotation));
            Del(thing);
            return;
        }

        // Lockers are empty and nothing is locked, whatever was saved in them with her.
        if (TryComp<ContainerManagerComponent>(thing, out var manager))
        {
            foreach (var inside in _containers.GetAllContainers(thing, manager).SelectMany(container => container.ContainedEntities).ToArray())
            {
                Del(inside);
            }
        }

        RemComp<StorageFillComponent>(thing);
        RemComp<EntityTableContainerFillComponent>(thing);
        RemComp<ContainerFillComponent>(thing);
        RemComp<SurplusBundleComponent>(thing);
        RemComp<LockComponent>(thing);
        RemComp<AccessReaderComponent>(thing);
        if (HasComp<DoorComponent>(thing))
            _doors.SetState(thing, DoorState.Open);
    }

    /// <summary>Whether something is still there after all that time: what she is made of, and what people sat, lay and ate at.</summary>
    private bool Stays(EntityUid uid)
    {
        if (HasComp<DoorComponent>(uid))
            return !HasComp<FirelockComponent>(uid);

        // An engine is a wall as well.
        return !HasComp<ThrusterComponent>(uid) && !HasComp<ApcPowerReceiverComponent>(uid) && !HasComp<PowerSupplierComponent>(uid)
               // Nothing that shoots, or is worth something to whoever takes it apart.
               && !HasComp<GunComponent>(uid) && !HasComp<BatteryComponent>(uid) && !HasComp<GasCanisterComponent>(uid) && !HasComp<MachineComponent>(uid)
               && (HasComp<OccluderComponent>(uid) || _tags.HasTag(uid, WindowTag) || HasComp<StrapComponent>(uid) || HasComp<ClimbableComponent>(uid) || HasComp<EntityStorageComponent>(uid));
    }

    /// <summary>The quarter turn that brings an outer door nearest to where the path comes in, and that door.</summary>
    private (Angle Turn, EntityUid? Door) Berth(Entity<MapGridComponent> ship, Vector2 path)
    {
        var middle = ship.Comp.LocalAABB.Center;
        var best = (Turn: Angle.Zero, Door: (EntityUid?) null);
        var nearest = float.MaxValue;
        foreach (var child in Children(ship))
        {
            if (!HasComp<DockingComponent>(child))
                continue;

            for (var k = 0; k < 4; k++)
            {
                var turn = Angle.FromDegrees(k * 90);
                var away = (turn.RotateVec(Transform(child).LocalPosition - middle) - path).Length();
                if (away >= nearest)
                    continue;

                (nearest, best) = (away, (turn, child));
            }
        }

        return best;
    }

    /// <summary>What the years would have done, away from the door they are to come in by.</summary>
    private void Ruin(Entity<MapGridComponent> ship, EntityUid? door)
    {
        var entry = door is { } way ? Transform(way).LocalPosition : (Vector2?) null;
        foreach (var child in Children(ship))
        {
            var pane = _tags.HasTag(child, WindowTag);
            if (!pane && (!HasComp<OccluderComponent>(child) || HasComp<DoorComponent>(child)) || entry is { } by && (Transform(child).LocalPosition - by).Length() < 4f)
                continue;

            if (_random.Prob(pane ? Broken : Holed))
                Del(child);
        }

        var solid = _pois.SolidTiles(ship);
        var open = _maps.GetAllTiles(ship, ship.Comp).Select(tile => tile.GridIndices).Where(tile => !solid.Contains(tile)).ToList();
        var ash = _tiles[Ash].TileId;
        _maps.SetTiles(ship, ship.Comp, open.Where(_ => _random.Prob(Ashen)).Select(tile => (tile, new Tile(ash))).ToList());
        foreach (var tile in open.Where(_ => _random.Prob(Webbed)))
        {
            SpawnAttachedTo(_random.Pick(Webs), new EntityCoordinates(ship, tile + new Vector2(0.5f, 0.5f)));
        }
    }

    /// <summary>She was made ready on a map that never started: starts everything that is left aboard.</summary>
    private void Wake(EntityUid ship)
    {
        var all = new List<EntityUid> { ship };
        for (var i = 0; i < all.Count; i++)
        {
            all.AddRange(Children(all[i]));
            var meta = MetaData(all[i]);
            if (meta.EntityLifeStage < EntityLifeStage.MapInitialized)
                EntityManager.RunMapInit(all[i], meta);
        }

        foreach (var one in all)
        {
            if (!TerminatingOrDeleted(one))
                _meta.SetEntityPaused(one, false);
        }
    }

    /// <summary>Whoever was at the helm, their tea, the log with the crew's own names, and the one locker that has something in it.</summary>
    private void Furnish(Entity<WGMirrorShipComponent, MapGridComponent> ship, List<EntityCoordinates> helms, WGMirroredShip like)
    {
        var chairs = Children(ship).Where(child => HasComp<StrapComponent>(child)).ToList();
        var helm = helms.Count > 0 ? helms[0] : chairs.Count > 0 ? Transform(chairs[0]).Coordinates : new EntityCoordinates(ship, ship.Comp2.LocalAABB.Center);
        var chair = chairs.OrderBy(one => (Transform(one).LocalPosition - helm.Position).Length()).Cast<EntityUid?>().FirstOrDefault();
        var seat = chair is { } near && (Transform(near).LocalPosition - helm.Position).Length() < 3f ? near : (EntityUid?) null;
        var pilot = SpawnAttachedTo(Pilot, seat is { } strap ? Transform(strap).Coordinates : helm);
        if (seat != null)
            _buckle.TryBuckle(pilot, null, seat.Value, popup: false);

        ship.Comp1.Cup = SpawnAttachedTo(Tea, helm);
        KeepWarm();

        var (hunted, dead) = (like.Hunted, like.Dead);
        foreach (var (_, mob, outside) in _world.Present())
        {
            if (!like.Crew.Contains(Name(mob)))
                continue;

            dead |= CompOrNull<MobStateComponent>(mob)?.CurrentState == MobState.Dead;
            hunted |= CompOrNull<WGCathedralVisitorComponent>(outside)?.Worst >= WGSuspicion.Hunted;
        }

        var paper = SpawnAttachedTo(Diary, helm);
        _meta.SetEntityName(paper, Loc.GetString("wg-cathedral-mirror-log"));
        var crew = like.Crew.Select(FormattedMessage.EscapeText).ToList();
        var last = Loc.GetString($"wg-cathedral-mirror-{(dead ? "dead" : hunted ? "hunted" : "well")}-{_random.Next(1, Entries + 1)}", ("name", _random.Pick(crew)));
        _paper.SetContent((paper, Comp<PaperComponent>(paper)), Loc.GetString("wg-cathedral-mirror-page", ("ship", FormattedMessage.EscapeText(like.Name)), ("crew", string.Join("\n", crew)), ("date", DateTime.UtcNow.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)), ("last", last)));

        var door = ship.Comp1.Door is { } entry && !TerminatingOrDeleted(entry) ? Transform(entry).Coordinates : helm;
        var locker = Children(ship).Where(child => HasComp<EntityStorageComponent>(child)).OrderBy(child => (Transform(child).LocalPosition - door.Position).Length()).Cast<EntityUid?>().FirstOrDefault()
            ?? SpawnAttachedTo(Locker, helm);
        foreach (var thing in Useful)
        {
            _storage.Insert(SpawnAttachedTo(thing, Transform(locker).Coordinates), locker);
        }
    }
}
