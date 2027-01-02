using System.Linq;
using System.Numerics;
using Content.Server._Mono.Drone.Components;
using Content.Server._WG.AsteroidMining;
using Content.Server._WG.BoardingAction;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Lattice;
using Content.Server._WG.ShipAdmin;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.NPC.Pathfinding;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.ShipShields;
using Content.Shared.Damage;
using Content.Shared.Doors.Components;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.Station.Components;
using Robust.Server.GameObjects;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.DroneFlight;

/// <summary>
/// Flies everything that has a <see cref="WGDroneFlightComponent"/> where its orders send it: to a spot, after a ship, to its work in
/// one, or from one random spot to the next. It goes round stations, ships, wrecks and rocks, finds the way out of a hull that has
/// closed round it, flees from gunfire and never flies out of Dissonance by itself.
/// </summary>
public sealed partial class WGDroneFlightSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WGFtlDisruptionSystem _disruption = default!;
    [Dependency] private WGPlayerShipSystem _flown = default!;
    [Dependency] private WGLatticeSystem _lattice = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private PathfindingSystem _pathfinding = default!;
    [Dependency] private PhysicsSystem _physics = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private WGShipAdminSystem _ships = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The outermost band a drone flies in, Dissonance.</summary>
    public const int LastBand = 2;

    /// <summary>How far out the spots it wanders between are picked, before the bands rule them out.</summary>
    private const float SectorRange = 50000f;

    /// <summary>Past the outer edge of Dissonance all round, which isn't a perfect circle.</summary>
    private const float OuterLimit = 55000f;

    /// <summary>How far a drone keeps from a station's hull.</summary>
    private const float StationMargin = 150f;

    /// <summary>How far a drone keeps from any other hull it has no work at, and how many seconds before one it turns aside.</summary>
    private const float HullMargin = 5f;
    private const float LookAhead = 0.35f;

    /// <summary>The width of the square round a drone in which it looks for hulls to turn aside for.</summary>
    private const float HullsNear = 400f;

    /// <summary>What a tile costs on the way through a hull. A shut door is only on it if there is no open way.</summary>
    private const float OpenTile = 1f;
    private const float ShutDoor = 10000f;

    /// <summary>How far round itself and its work a drone looks for a way over a planet's ground, and from how far off it goes that way.</summary>
    private const float GroundMargin = 20f;
    private const float GroundReach = 150f;

    /// <summary>The width of the square round a drone caught in a wall in which it comes free.</summary>
    private const float WallReach = 10f;

    /// <summary>What stops a drone inside a ship: walls, windows and shut doors, but no furniture.</summary>
    private const int Walls = (int) CollisionGroup.FlyingMobMask;

    /// <summary>How near a spot counts as reached if an order doesn't say, and the nearest one can ask for.</summary>
    private const float Arrived = 100f;
    private const float Nearest = 0.1f;

    /// <summary>How long one step of a flight lasts.</summary>
    public static readonly TimeSpan FlightStep = TimeSpan.FromSeconds(Seconds);
    private const float Seconds = 0.25f;

    private static readonly TimeSpan ChartStep = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan TidyStep = TimeSpan.FromSeconds(1);

    /// <summary>What a drone gets to reach a spot on top of twice the straight flight there.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromMinutes(1);

    /// <summary>The most tiles it looks at for a way through hulls. A big station with ships docked to it takes up to 34,000.</summary>
    private const int MostTiles = 40000;

    /// <summary>How long a drone shut in a hull waits before it looks for another way. The door it waits at it watches all the time.</summary>
    private static readonly TimeSpan WayStep = TimeSpan.FromSeconds(5);

    /// <summary>How long it keeps to its way to where its work was, when that has moved on.</summary>
    private static readonly TimeSpan MovedStep = TimeSpan.FromSeconds(1);

    /// <summary>Where a drone in the middle of a tile reaches, for hulls that don't lie on the same tiles.</summary>
    private static readonly Vector2[] Corners = { new(0.35f, 0.35f), new(0.35f, -0.35f), new(-0.35f, 0.35f), new(-0.35f, -0.35f) };
    private static readonly Vector2[] Middle = { Vector2.Zero };

    /// <summary>The ways past a hull, from straight on to straight back.</summary>
    private static readonly Angle[] Turns = Enumerable.Range(-17, 36).OrderBy(Math.Abs).Select(i => Angle.FromDegrees(i * 10)).ToArray();

    /// <summary>The ways it may flee, from straight away from the shot. Off to a side first, out of the line of fire.</summary>
    private static readonly Angle[] FleeTurns =
        new[] { 45, -45, 0, 90, -90, 135, -135, 180 }.Select(degrees => Angle.FromDegrees(degrees)).ToArray();

    /// <summary>
    /// The ships players fly, the stations, and the circles round those that drones keep out of. Redrawn every few seconds
    /// while a drone flies.
    /// </summary>
    private readonly List<EntityUid> _shipChart = new();
    private readonly List<Entity<MapGridComponent>> _stations = new();
    private readonly List<(EntityUid Map, Vector2 Centre, float Radius)> _stationChart = new();

    /// <summary>The grids that may be ships or stations, filled anew each time.</summary>
    private readonly HashSet<EntityUid> _hulls = new();

    /// <summary>What floats near a drone, and the hulls round it, filled anew for each look.</summary>
    private readonly HashSet<EntityUid> _near = new();
    private List<Entity<MapGridComponent>> _around = new();

    /// <summary>The hull a drone passes through with all that touches it, and the ships docked to it, filled anew for each step.</summary>
    private List<Entity<MapGridComponent>> _joined = new();
    private readonly HashSet<EntityUid> _docked = new();

    /// <summary>
    /// Those hulls as seen from the tiles of the one it goes by, each with the way from there to its own tiles. A belt rock is one body
    /// that stands on a single tile, so it comes with its middle and radius.
    /// </summary>
    private readonly List<(Entity<MapGridComponent> Grid, Matrix3x2 FromHull, Vector2 Rock, float Radius)> _aligned = new();

    /// <summary>What the tiles cost that one search has looked at.</summary>
    private readonly Dictionary<Vector2i, float> _costs = new();

    /// <summary>The drones in flight, filled anew each tick, since an order may launch or delete one.</summary>
    private readonly List<Entity<WGDroneFlightComponent>> _flying = new();

    private TimeSpan _nextFlight;
    private TimeSpan _nextChart;
    private TimeSpan _nextTidy;

    /// <summary>Every ship players fly, as last charted.</summary>
    public IReadOnlyList<EntityUid> Ships => _shipChart;

    /// <summary>Every station, as last charted.</summary>
    public IReadOnlyList<Entity<MapGridComponent>> Stations => _stations;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDroneFlightComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGDroneFlightComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGDroneFlightComponent, ContainerGettingInsertedAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<WGDroneFlightComponent, PreventCollideEvent>(OnPreventCollide);
        SubscribeLocalEvent<WGShipShieldHitscanTraceEvent>(OnBeam, after: [typeof(WGShipShieldHitscanSystem)]);
    }

    /// <summary>One that takes off finds the sector as it is, not as it was charted for the others.</summary>
    private void OnStartup(Entity<WGDroneFlightComponent> ent, ref ComponentStartup args) => _nextChart = TimeSpan.Zero;

    // Orders.

    /// <summary>
    /// Sends a drone to a spot, on the map or on something that moves. It gives up on one it can't reach. By default it is there once
    /// it is within 100 m. A spot closer to a hull than it keeps from one is for <see cref="WorkAt"/>.
    /// </summary>
    public void FlyTo(Entity<WGDroneFlightComponent?> ent, EntityCoordinates spot, float near = Arrived)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        Head((ent, ent.Comp), spot, near);
    }

    /// <summary>
    /// Has a drone stay near something, a ship or a person or a thing adrift, until it gets another order or that is gone from its
    /// map. The distance counts from the middle of a ship, wreck or rock. One that doesn't keep pace holds still while it is near
    /// enough, and flies after it when it isn't. Less than half a ship's diagonal and 10 m may be nearer than it goes.
    /// </summary>
    public void Follow(Entity<WGDroneFlightComponent?> ent, EntityUid target, float distance, bool keepPace = false)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        SetOrder((ent, ent.Comp), WGDroneOrder.Follow, new EntityCoordinates(target, Vector2.Zero), distance, keepPace);
    }

    /// <summary>
    /// Sends a drone right up to a spot at a ship, station, rock or planet, or in it, and has it hold there while the hull moves and
    /// turns. It goes in by open doors and holes, and waits at a shut door until that opens. It stays until it gets another order or
    /// the spot is gone from its map or out of Dissonance, whether it finds a way or not. This is the only order that takes it near a
    /// station, and right up to what is adrift there. By default it is there on the tile next to the spot, which may be a wall.
    /// </summary>
    public void WorkAt(Entity<WGDroneFlightComponent?> ent, EntityCoordinates spot, float near = 1.5f)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        SetOrder((ent, ent.Comp), WGDroneOrder.WorkAt, spot, near, true);
    }

    /// <summary>Sends a drone to a random spot, inside Dissonance and clear of the stations.</summary>
    public void Wander(Entity<WGDroneFlightComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp) || Transform(ent).MapUid is not { } map)
            return;

        var goal = Vector2.Zero;
        for (var i = 0; i < 20; i++)
        {
            // The root spreads the spots evenly over the disc.
            goal = _random.NextAngle().ToVec() * MathF.Sqrt(_random.NextFloat());
            goal = ent.Comp.Within is { } within ? ent.Comp.Around + goal * within : goal * SectorRange;
            if (InBounds(ent.Comp, map, goal) && Clear(map, goal))
                break;
        }

        FlyTo(ent, new EntityCoordinates(map, goal));
    }

    /// <summary>
    /// Stops a drone where it is, or has it fly on. It forgets the shots fired at it and what it followed or worked at. A spot it was
    /// on its way to it keeps.
    /// </summary>
    public void SetActive(Entity<WGDroneFlightComponent?> ent, bool active)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        var comp = ent.Comp;
        if (comp.Order != WGDroneOrder.FlyTo || comp.Fleeing)
            comp.Order = WGDroneOrder.None;
        comp.Threat = null;
        comp.Fleeing = false;
        comp.Hull = null;
        if (!active)
            _physics.SetLinearVelocity(ent, Vector2.Zero);
        else if (!comp.Active && comp.Order == WGDroneOrder.FlyTo)
            Head((ent, comp), comp.Target, comp.Near); // the time it stood still doesn't count

        comp.Active = active;
    }

    /// <summary>Sets the share of its speed a drone flies at.</summary>
    public void SetPace(Entity<WGDroneFlightComponent?> ent, float pace)
    {
        if (Resolve(ent, ref ent.Comp))
            ent.Comp.Pace = pace;
    }

    /// <summary>
    /// Keeps the spots a drone picks within some metres of a place, by default the sector's centre, or lets it go as far as Dissonance
    /// reaches again.
    /// </summary>
    public void SetWithin(Entity<WGDroneFlightComponent?> ent, float? within, Vector2 around = default)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        ent.Comp.Within = within;
        ent.Comp.Around = around;
    }

    /// <summary>How long a drone takes for a straight flight as it flies now.</summary>
    public TimeSpan FlightTime(WGDroneFlightComponent comp, float metres)
    {
        var speed = Speed(comp);
        return speed > 0f ? TimeSpan.FromSeconds(metres / speed) : TimeSpan.Zero;
    }

    private static float Speed(WGDroneFlightComponent comp) => comp.Fleeing ? comp.Speed : comp.Speed * comp.Pace;

    /// <summary>Sends a drone to a spot for a while, so one it can't reach doesn't hold it for long.</summary>
    private void Head(Entity<WGDroneFlightComponent> ent, EntityCoordinates spot, float near, bool fleeing = false)
    {
        SetOrder(ent, WGDroneOrder.FlyTo, spot, near, true, fleeing);
        var way = (_transform.ToWorldPosition(spot, false) - _transform.GetWorldPosition(ent)).Length();
        ent.Comp.GiveUp = _timing.CurTime + Slack + 2 * FlightTime(ent.Comp, way);
    }

    private static void SetOrder(Entity<WGDroneFlightComponent> ent, WGDroneOrder order, EntityCoordinates target, float near, bool keepPace,
        bool fleeing = false)
    {
        // Something that is followed closely gets the same order again and again.
        if (order != ent.Comp.Order || target.EntityId != ent.Comp.Target.EntityId)
            ent.Comp.NextWay = TimeSpan.Zero;

        near = MathF.Max(near, Nearest);
        ent.Comp.There &= order == ent.Comp.Order && target == ent.Comp.Target && near == ent.Comp.Near;
        ent.Comp.Order = order;
        ent.Comp.Target = target;
        ent.Comp.Near = near;
        ent.Comp.KeepPace = keepPace;
        ent.Comp.Fleeing = fleeing;
    }

    /// <summary>
    /// The spot on its map that a drone's order is about. Null with no order, and once what it is about is gone from the map or aboard
    /// the drone itself. Work that is carried out of Dissonance it leaves.
    /// </summary>
    private Vector2? Spot(Entity<WGDroneFlightComponent> ent, EntityUid map)
    {
        var comp = ent.Comp;
        var target = comp.Target.EntityId;
        if (comp.Order == WGDroneOrder.None || TerminatingOrDeleted(target) || Transform(target).MapUid != map
            || _transform.ContainsEntity(ent, target))
            return null;

        if (comp.Order == WGDroneOrder.Follow && TryComp<MapGridComponent>(target, out var grid))
            return Centre((target, grid));

        var spot = _transform.ToWorldPosition(comp.Target);
        return comp.Order == WGDroneOrder.WorkAt && !InDissonance(map, spot) ? null : spot;
    }

    // What there is to fly to and to keep clear of.

    /// <summary>
    /// Every grid that carries something of what <see cref="WGShipAdminSystem"/> tells a ship or a station by. The rocks and
    /// wrecks, most of the sector's grids, have none of it and aren't looked at.
    /// </summary>
    public IReadOnlySet<EntityUid> Hulls()
    {
        _hulls.Clear();
        Collect<ShuttleDeedComponent>();
        Collect<ShipOwnershipComponent>();
        Collect<WGShipAccessComponent>();
        Collect<VesselComponent>();
        Collect<StationMemberComponent>();
        Collect<WGTradeStationComponent>();
        return _hulls;
    }

    private void Collect<T>() where T : IComponent
    {
        var grids = EntityQueryEnumerator<T, MapGridComponent>();
        while (grids.MoveNext(out var uid, out _, out _))
        {
            _hulls.Add(uid);
        }
    }

    /// <summary>Whether a grid is a ship a player flies, not a station, a wild drone or an encounter's ship.</summary>
    public bool IsPlayerShip(EntityUid grid)
    {
        return _ships.IsPlayerShip(grid) && _flown.IsPlayerShip(grid) && !HasComp<HostileDroneGridComponent>(grid);
    }

    /// <summary>The middle of a grid's bounds on its map.</summary>
    public Vector2 Centre(Entity<MapGridComponent> grid)
    {
        return Vector2.Transform(grid.Comp.LocalAABB.Center, _transform.GetWorldMatrix(grid));
    }

    /// <summary>Whether a spot is where a drone may go, near a station or not.</summary>
    public bool InBounds(WGDroneFlightComponent comp, EntityUid map, Vector2 spot)
    {
        return NearHome(comp, spot) && InDissonance(map, spot);
    }

    /// <summary>Whether a spot is within the distance of a place that a drone is kept to, if it is.</summary>
    private static bool NearHome(WGDroneFlightComponent comp, Vector2 spot)
    {
        return comp.Within == null || (spot - comp.Around).Length() <= comp.Within;
    }

    /// <summary>Whether a spot is no further out than Dissonance. An anchor far beyond it holds a pocket of its own, which doesn't count.</summary>
    public bool InDissonance(EntityUid map, Vector2 spot)
    {
        return spot.Length() <= OuterLimit && _lattice.BandAt(map, spot) <= LastBand;
    }

    /// <summary>Whether a spot is clear of the stations.</summary>
    private bool Clear(EntityUid map, Vector2 spot)
    {
        return !_stationChart.Any(s => s.Map == map && (s.Centre - spot).Length() <= s.Radius);
    }

    /// <summary>Notes where every player's ship and every station is.</summary>
    private void Chart()
    {
        _nextChart = _timing.CurTime + ChartStep;
        _shipChart.Clear();
        _stations.Clear();
        _stationChart.Clear();
        foreach (var uid in Hulls())
        {
            if (TerminatingOrDeleted(uid) || !TryComp<MapGridComponent>(uid, out var grid))
                continue;

            if (_ships.IsPort(uid) && Transform(uid).MapUid is { } map)
            {
                _stations.Add((uid, grid));
                Encircle(map, Centre((uid, grid)), grid.LocalAABB.Size.Length() / 2f + StationMargin);
            }
            else if (IsPlayerShip(uid))
            {
                _shipChart.Add(uid);
            }
        }
    }

    /// <summary>
    /// Adds a circle to keep out of. One that overlaps another grows to take both in, or a drone could be sent back and
    /// forth between the two.
    /// </summary>
    private void Encircle(EntityUid map, Vector2 centre, float radius)
    {
        for (var i = 0; i < _stationChart.Count; i++)
        {
            var (otherMap, other, otherRadius) = _stationChart[i];
            var distance = (other - centre).Length();
            if (otherMap != map || distance >= radius + otherRadius)
                continue;

            _stationChart.RemoveAt(i);
            if (distance + otherRadius > radius)
            {
                var both = MathF.Max(otherRadius, (distance + radius + otherRadius) / 2f);
                centre = both > otherRadius ? centre + (other - centre) * ((both - radius) / distance) : other;
                radius = both;
            }

            // The larger circle may reach one already passed over.
            i = -1;
        }

        _stationChart.Add((map, centre, radius));
    }

    // What is done to a drone. It is loose, so it can't be stowed, scorched or carried off.

    /// <summary>A drone in flight can't be put into anything, not by a mech's clamp either.</summary>
    private void OnInsertAttempt(Entity<WGDroneFlightComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        args.Cancel();
    }

    /// <summary>A ship only shoves it, so what is built into one and isn't solid, such as a thruster's flame or a belt, passes it by.</summary>
    private void OnPreventCollide(Entity<WGDroneFlightComponent> ent, ref PreventCollideEvent args)
    {
        args.Cancelled |= !args.OtherFixture.Hard && args.OtherBody.BodyType == BodyType.Static;
    }

    /// <summary>
    /// Puts a drone that an admin set down on a hull back in open space, or the ship would carry it off. A ship may also have shoved
    /// one that should hold still.
    /// </summary>
    private void Tidy(Entity<WGDroneFlightComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.MapUid is { } map && xform.ParentUid != map)
            _transform.SetCoordinates(ent, new EntityCoordinates(map, _transform.GetWorldPosition(xform)));

        if (!ent.Comp.Active)
            _physics.SetLinearVelocity(ent, Vector2.Zero);
    }

    // Being shot at. Whoever fires, a hit or a shot close by drives a drone off.

    private void OnDamaged(Entity<WGDroneFlightComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || ent.Comp.FleeRange <= 0f)
            return;

        // A blast has no origin, and it flees that any way it can.
        var xform = Transform(ent);
        ent.Comp.Threat = _transform.GetWorldPosition(args.Origin is { } origin && !TerminatingOrDeleted(origin)
            && Transform(origin).MapID == xform.MapID ? Transform(origin) : xform);
    }

    /// <summary>A beam is gone as soon as it is fired, so it is noticed there and then, as far as it went.</summary>
    private void OnBeam(ref WGShipShieldHitscanTraceEvent args)
    {
        if (args.ProbeOnly)
            return;

        MapCoordinates? muzzle = null;
        var path = args.Trace.ShotDirection * args.Trace.DistanceTried;
        var drones = EntityQueryEnumerator<WGDroneFlightComponent, TransformComponent>();
        while (drones.MoveNext(out var uid, out var comp, out var xform))
        {
            // Where it was fired from is worked out for the first drone, and for no beam while there are none.
            var from = muzzle ??= _transform.ToMapCoordinates(args.Trace.FromCoordinates);
            if (comp.FleeRange > 0f && xform.MapID == from.MapId && args.Trace.Gun != uid && args.Trace.Shooter != uid
                && Passes(from.Position, path, _transform.GetWorldPosition(xform), comp.FleeRange) && !Indoors(from, path))
                comp.Threat = from.Position;
        }
    }

    /// <summary>Whether a beam ends aboard the ship it was fired in, as in a gunfight inside. The ground of a planet is no ship.</summary>
    private bool Indoors(MapCoordinates from, Vector2 path)
    {
        return _map.TryFindGridAt(from, out var start, out _) && _map.TryFindGridAt(from.Offset(path), out var end, out _) && start == end
            && !HasComp<MapComponent>(start);
    }

    /// <summary>
    /// Where a shot comes from that passes a drone before its next step, or null. Only what floats loose near it is looked
    /// at, so neither a battle far away nor a gunfight inside a ship costs or alarms it.
    /// </summary>
    private Vector2? ShotFrom(Entity<WGDroneFlightComponent> ent, EntityUid map, Vector2 at)
    {
        var range = ent.Comp.FleeRange;
        if (range <= 0f)
            return null;

        var reach = 2f * (range + _cfg.GetCVar(CVars.MaxLinVelocity) * Seconds);
        _near.Clear();
        _lookup.GetLocalEntitiesIntersecting(map, Box2.CenteredAround(at, new Vector2(reach, reach)), _near,
            LookupFlags.Dynamic | LookupFlags.Sensors | LookupFlags.Approximate); // most rounds are sensors
        foreach (var uid in _near)
        {
            // One that has landed lies still, and its own are no threat to it.
            if (!TryComp<ProjectileComponent>(uid, out var shot) || shot.Weapon == null || shot.ProjectileSpent
                || shot.Weapon == ent.Owner || shot.Shooter == ent.Owner
                || !TryComp<PhysicsComponent>(uid, out var body) || body.LinearVelocity.LengthSquared() < 1f)
                continue;

            var spot = _transform.GetWorldPosition(uid);
            if (Passes(spot, body.LinearVelocity * Seconds, at, range))
                return spot - Vector2.Normalize(body.LinearVelocity) * SectorRange;
        }

        return null;
    }

    /// <summary>Whether something that moves along a path comes within a range of a spot.</summary>
    private static bool Passes(Vector2 from, Vector2 path, Vector2 spot, float range)
    {
        var length = path.LengthSquared();
        var along = length > 0f ? Math.Clamp(Vector2.Dot(spot - from, path) / length, 0f, 1f) : 0f;
        return (from + path * along - spot).LengthSquared() <= range * range;
    }

    /// <summary>Sends a drone away from a shot, whatever its orders were.</summary>
    private void Flee(Entity<WGDroneFlightComponent> ent, EntityUid map, Vector2 at, Vector2 from)
    {
        var comp = ent.Comp;
        var away = at - from;
        away = away.LengthSquared() < 1f ? _random.NextAngle().ToVec() : Vector2.Normalize(away);

        // Nowhere to go, as when the edge has come in over it: towards the middle of where it is kept.
        var home = comp.Within == null ? Vector2.Zero : comp.Around;
        var goal = home + (at - home) * MathF.Max(0f, 1f - comp.FleeDistance / (at - home).Length());

        // One that is further out than it should be already isn't kept in.
        var kept = NearHome(comp, at);
        foreach (var turn in FleeTurns)
        {
            var spot = at + turn.RotateVec(away) * comp.FleeDistance;
            if (kept && !NearHome(comp, spot) || !InDissonance(map, spot) || !Clear(map, spot))
                continue;

            goal = spot;
            break;
        }

        Head(ent, new EntityCoordinates(map, goal), Arrived, true);
    }

    // The flight.

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var tidy = now >= _nextTidy;
        if (tidy)
            _nextTidy = now + TidyStep;

        _flying.Clear();
        var drones = EntityQueryEnumerator<WGDroneFlightComponent>();
        while (drones.MoveNext(out var uid, out var comp))
        {
            if (tidy)
                Tidy((uid, comp));

            if (!comp.Active)
                continue;

            Ride((uid, comp), frameTime);
            _flying.Add((uid, comp));
        }

        if (now < _nextFlight || _flying.Count == 0)
            return;

        // Counted from when it was due, so steps don't stretch to the server's ticks.
        _nextFlight = _nextFlight + FlightStep > now ? _nextFlight + FlightStep : now + FlightStep;
        if (now >= _nextChart)
            Chart();

        foreach (var ent in _flying)
        {
            if (!TerminatingOrDeleted(ent))
                Step(ent, now);
        }
    }

    /// <summary>One step of a flight: out of a hull, away from a shot, or on with its order.</summary>
    private void Step(Entity<WGDroneFlightComponent> ent, TimeSpan now)
    {
        var comp = ent.Comp;
        var xform = Transform(ent);
        if (xform.MapUid is not { } map)
            return;

        // Caught in a hull it has no work in, it looks for the way out and does nothing else meanwhile.
        var at = _transform.GetWorldPosition(xform);
        var hull = HullAt(map, at);
        if (hull is { } shut && comp.Order != WGDroneOrder.WorkAt)
        {
            LeaveHull(ent, map, shut, at, now);
            return;
        }

        // Aboard a ship no shot drives it off, since it couldn't get away.
        Vector2? shot = null;
        if (hull == null)
        {
            shot = comp.Fleeing ? null : comp.Threat ?? ShotFrom(ent, map, at);
            comp.Threat = null;
        }

        if (shot is { } from)
        {
            Flee(ent, map, at, from);
            var driven = new WGDroneDrivenOffEvent();
            RaiseLocalEvent(ent, ref driven);
        }
        else if (!comp.Fleeing)
        {
            var step = new WGDroneStepEvent(map, at, comp.There && Spot(ent, map) != null);
            RaiseLocalEvent(ent, ref step);
        }

        // Its system may have taken it to another map. It goes on there with its next step.
        if (xform.MapUid != map)
        {
            comp.Hull = null;
            return;
        }

        var spot = Spot(ent, map);
        var arrived = comp.Order == WGDroneOrder.FlyTo && spot is { } goal && (goal - at).Length() <= comp.Near;
        if (spot == null || arrived || comp.Order == WGDroneOrder.FlyTo && now >= comp.GiveUp)
        {
            var idle = new WGDroneIdleEvent(arrived && !comp.Fleeing);
            comp.Order = WGDroneOrder.None;
            comp.Fleeing = false;
            RaiseLocalEvent(ent, ref idle);
            spot = Spot(ent, map);
        }

        // An order may have stopped it.
        if (!comp.Active)
            return;

        if (comp.Order == WGDroneOrder.WorkAt && spot is { } work && SiteAt(comp, map, work) is { } site)
        {
            GoToWork(ent, map, site, hull, work, at, now);
            return;
        }

        if (hull is { } left)
        {
            LeaveHull(ent, map, left, at, now);
            return;
        }

        comp.Hull = null;
        Steer(ent, map, at, spot);
    }

    /// <summary>Flies towards a spot, round whatever is in the way and never out of Dissonance, or holds where it is.</summary>
    /// <param name="spot">What its order is about, or null for one that hovers.</param>
    /// <param name="site">Where the hull it works at lies with all that is round it, if there is one. It stops there and goes on tile by tile.</param>
    private void Steer(Entity<WGDroneFlightComponent> ent, EntityUid map, Vector2 at, Vector2? spot, Box2? site = null)
    {
        var comp = ent.Comp;
        comp.AtEdge = false;
        var offset = spot is { } goal ? goal - at : _transform.GetWorldRotation(ent).ToWorldVec();
        var hold = spot == null || comp.Order != WGDroneOrder.FlyTo && site == null && offset.Length() <= comp.Near;
        var pace = spot != null && comp.KeepPace ? PaceOf(comp.Target.EntityId, spot.Value) : Vector2.Zero;
        comp.There = spot != null && hold;
        if (offset.LengthSquared() < Nearest * Nearest)
        {
            _physics.SetLinearVelocity(ent, pace);
            return;
        }

        // It slows down in time to stop at its spot, and before the hulls round its work.
        var reach = site is { } hulls ? (hulls.ClosestPoint(at) - at).Length() : offset.Length();
        var speed = Speed(comp);
        if (!hold)
            speed = MathF.Min(speed, MathF.Max(site == null ? 0f : comp.HullSpeed, (site == null ? reach : reach - HullMargin / 2f) / Seconds));

        // What lies behind its work isn't in the way, and neither are the hulls round it. For any other order all hulls are.
        var working = comp.Order == WGDroneOrder.WorkAt;
        var heading = PastHulls(map, at, Detour(map, at, offset, working ? spot : null), speed, pace, working ? reach : float.MaxValue, site != null);

        // It doesn't hold still for a ship that comes at it.
        hold &= !_around.Exists(near => RunsInto(near, at, pace));

        // The edge comes in when an anchor is lost. A drone caught outside it flies for the middle, or waits where it is
        // once the last one is gone and there is no middle left.
        if (!InDissonance(map, at))
        {
            pace = Vector2.Zero;
            hold = !InDissonance(map, Vector2.Zero);
            if (!hold)
                heading = PastHulls(map, at, Detour(map, at, -at, null), speed, pace);
        }
        // Where it would be in a second, also when it only keeps in step with what it follows.
        else if (!InDissonance(map, at + (hold ? pace : heading * speed + pace)))
        {
            comp.AtEdge = true;
            comp.GiveUp = TimeSpan.Zero;
            pace = Vector2.Zero;
            hold = true;
        }

        _physics.SetLinearVelocity(ent, hold ? pace : heading * speed + pace);
        _transform.SetWorldRotation(ent, (hold ? offset : heading).ToWorldAngle());
    }

    /// <summary>How fast something moves at a spot on its map. What is aboard a ship moves as the ship does there.</summary>
    private Vector2 PaceOf(EntityUid uid, Vector2 spot)
    {
        var carrier = Transform(uid).GridUid ?? uid;
        if (HasComp<MapComponent>(carrier))
            return Vector2.Zero;

        return HasComp<MapGridComponent>(carrier)
            ? _physics.GetLinearVelocity(carrier, Vector2.Transform(spot, _transform.GetInvWorldMatrix(carrier)))
            : _physics.GetMapLinearVelocity(carrier);
    }

    /// <summary>The way to go to get round the nearest station in the path, or straight on. It may go near one that its work is close to.</summary>
    private Vector2 Detour(EntityUid map, Vector2 at, Vector2 offset, Vector2? work)
    {
        var length = offset.Length();
        var straight = offset / length;
        var heading = straight;
        var nearest = float.MaxValue;
        foreach (var (stationMap, centre, radius) in _stationChart)
        {
            if (stationMap != map || work is { } spot && (centre - spot).Length() <= radius)
                continue;

            var to = centre - at;
            var distance = to.Length();
            if (distance <= radius)
                return distance > 0.01f ? -to / distance : Vector2.UnitX;

            var along = Vector2.Dot(to, straight);
            var side = Vector2Helpers.Cross(straight, to);
            if (along <= 0f || along - radius > length || MathF.Abs(side) >= radius || distance >= nearest)
                continue;

            nearest = distance;

            // Along the edge of the circle, on the side the path already leans to.
            var turn = new Angle(MathF.Asin(MathF.Min(1f, radius / distance)));
            heading = (side > 0f ? -turn : turn).RotateVec(to / distance);
        }

        return heading;
    }

    /// <summary>
    /// Turns a heading as little as it takes to miss the ships, wrecks and rocks ahead, as a ship's autopilot does. With no way
    /// past, the heading stays.
    /// </summary>
    /// <param name="reach">How far the drone goes at most.</param>
    /// <param name="toSite">Whether it stops at the hulls that are joined, which then aren't in its way.</param>
    private Vector2 PastHulls(EntityUid map, Vector2 at, Vector2 heading, float speed, Vector2 pace, float reach = float.MaxValue, bool toSite = false)
    {
        _around.Clear();
        _map.FindGridsIntersecting(Transform(map).MapID, Box2.CenteredAround(at, new Vector2(HullsNear, HullsNear)), ref _around, true, false);
        if (toSite)
            _around.RemoveAll(hull => _joined.Exists(joined => joined.Owner == hull.Owner));

        foreach (var turn in Turns)
        {
            var way = turn.RotateVec(heading);
            if (!_around.Exists(hull => RunsInto(hull, at, way * speed + pace, reach)))
                return way;
        }

        return heading;
    }

    /// <summary>
    /// Whether a drone at this velocity soon runs into a hull, if it goes that far. A big one counts from further off, as it takes longer
    /// to get round.
    /// </summary>
    private bool RunsInto(Entity<MapGridComponent> hull, Vector2 at, Vector2 velocity, float reach = float.MaxValue)
    {
        // As seen from the hull, which may be under way itself.
        velocity -= _physics.GetMapLinearVelocity(hull);
        var speed = velocity.Length();
        if (speed < 1f)
            return false;

        var inverse = _transform.GetInvWorldMatrix(hull);
        var ray = new Ray(Vector2.Transform(at, inverse), Vector2.TransformNormal(velocity / speed, inverse));
        var bounds = hull.Comp.LocalAABB;
        var wide = bounds.Enlarged(HullMargin);
        // One that is nearer than it should be may still fly along the hull or away from it.
        return ray.Intersects(wide.Contains(ray.Position) ? bounds : wide, out var distance, out _)
            && distance < MathF.Min(reach, speed * LookAhead + bounds.Size.Length() / 2f);
    }

    // In a hull and right beside one. A ship can fly over a drone and leave it inside, or it has work there.

    /// <summary>
    /// The ship, wreck or rock whose deck is under a spot, or else one whose bounds it lies within, give or take a margin. The ground of
    /// a planet is no hull.
    /// </summary>
    private Entity<MapGridComponent>? HullAt(EntityUid map, Vector2 at, float margin = 0f)
    {
        var id = Transform(map).MapID;
        if (_map.TryFindGridAt(id, at, out var under, out var deck) && under != map)
            return (under, deck);

        _around.Clear();
        _map.FindGridsIntersecting(id, Box2.CenteredAround(at, Vector2.One).Enlarged(margin), ref _around, true, false);
        foreach (var grid in _around)
        {
            if (Beside(grid, at, margin))
                return grid;
        }

        return null;
    }

    /// <summary>Whether a spot is within a margin of a hull's bounds.</summary>
    private bool Beside(Entity<MapGridComponent> hull, Vector2 spot, float margin = HullMargin)
    {
        return hull.Comp.LocalAABB.Enlarged(margin).Contains(Vector2.Transform(spot, _transform.GetInvWorldMatrix(hull)));
    }

    /// <summary>
    /// The hull that a drone's work is at: the one the spot is on, a planet's ground too, or else one it is right beside. Null for work
    /// in open space.
    /// </summary>
    private Entity<MapGridComponent>? SiteAt(WGDroneFlightComponent comp, EntityUid map, Vector2 spot)
    {
        // A planet's map isn't on a grid, it is one.
        var uid = Transform(comp.Target.EntityId).GridUid ?? comp.Target.EntityId;
        return TryComp<MapGridComponent>(uid, out var grid) && (uid == map || Beside((uid, grid), spot))
            ? (uid, grid)
            : HullAt(map, spot, HullMargin);
    }

    /// <summary>
    /// Gathers a hull, all that touches it or lies in an area, and the rest of a row of docked ships. The walls on a planet's ground
    /// count too.
    /// </summary>
    private void Join(EntityUid map, Entity<MapGridComponent> hull, Box2 area)
    {
        _joined.Clear();
        _map.FindGridsIntersecting(Transform(map).MapID, area, ref _joined, true, false);
        _docked.Clear();
        _disruption.GetDockedShips(hull, _docked);
        _docked.Add(map);
        foreach (var uid in _docked)
        {
            if (TryComp<MapGridComponent>(uid, out var docked) && !_joined.Exists(grid => grid.Owner == uid))
                _joined.Add((uid, docked));
        }
    }

    /// <summary>
    /// Gathers the hull a drone works at and all that lies round it, such as the station it is docked at and the other ships there.
    /// Returns the box on the map that holds them.
    /// </summary>
    private Box2 JoinSite(EntityUid map, Entity<MapGridComponent> site, Vector2 at, Vector2 work)
    {
        // A planet's ground reaches far beyond what matters here.
        var ground = site.Owner == map;
        var bounds = ground
            ? Box2.CenteredAround(at, Vector2.One).ExtendToContain(work).Enlarged(GroundMargin)
            : _lookup.GetWorldAABB(site).ExtendToContain(work);

        // On a planet there may be walls and other ships on the way to a landed one.
        if (!ground && HasComp<MapGridComponent>(map) && (bounds.ClosestPoint(at) - at).Length() <= GroundReach)
            bounds = bounds.ExtendToContain(at);

        // Each hull may lie close to another, up to the far side of a station. It stops there, or a whole field of rocks would count.
        for (var i = 0; i < 3; i++)
        {
            Join(map, site, bounds.Enlarged(HullMargin));
            foreach (var grid in _joined)
            {
                if (grid.Owner != map)
                    bounds = bounds.Union(_lookup.GetWorldAABB(grid));
            }
        }

        return bounds;
    }

    /// <summary>
    /// Takes a drone to its work at a hull. Near that hull and all that lies round it, inside and outside, it goes tile by tile on the
    /// tiles of the hull it works at.
    /// </summary>
    /// <param name="hull">The hull the drone is in, if it is in one.</param>
    private void GoToWork(Entity<WGDroneFlightComponent> ent, EntityUid map, Entity<MapGridComponent> site, Entity<MapGridComponent>? hull,
        Vector2 work, Vector2 at, TimeSpan now)
    {
        var comp = ent.Comp;
        if (comp.Leaving != hull?.Owner || comp.Leaving == site.Owner)
            comp.Leaving = null;

        work = BesideRock(site, work, at);

        // Once it is that near it stays so, or it would turn back as the hulls turn.
        var bounds = JoinSite(map, site, at, work);
        var near = bounds.Enlarged(comp.Hull == site.Owner ? 2f * HullMargin : HullMargin).Contains(at);
        if (near && comp.Leaving == null)
        {
            // A ship that lies askew may have no way out on the tiles of another hull, only on its own.
            if (!PassHull(ent, map, site, work, bounds.Enlarged(HullMargin), at, now) && hull is { } askew && askew.Owner != site.Owner)
                comp.Leaving = askew;

            return;
        }

        if (hull is { } other)
        {
            LeaveHull(ent, map, other, at, now);
            return;
        }

        comp.Hull = null;
        Steer(ent, map, at, work, bounds);
    }

    /// <summary>Sets a drone on its way out of a hull and all that touches it or is docked to it, or it would turn back in the next one.</summary>
    private void LeaveHull(Entity<WGDroneFlightComponent> ent, EntityUid map, Entity<MapGridComponent> hull, Vector2 at, TimeSpan now)
    {
        var area = _lookup.GetWorldAABB(hull);
        Join(map, hull, area);
        PassHull(ent, map, hull, null, area, at, now);
    }

    /// <summary>
    /// Sets a drone on its way through the hulls that are joined, tile by tile through open doors and holes: to its work, or out of
    /// them. With every way shut it waits at the first door on the shortest one. False if it finds no way at all.
    /// </summary>
    /// <param name="hull">The hull whose tiles it goes by.</param>
    /// <param name="work">The spot on the map to go to, or null for the way out.</param>
    /// <param name="area">The box on the map in which to look for a way to its work. The way out isn't bound by it.</param>
    private bool PassHull(Entity<WGDroneFlightComponent> ent, EntityUid map, Entity<MapGridComponent> hull, Vector2? work, Box2 area, Vector2 at,
        TimeSpan now)
    {
        var comp = ent.Comp;
        Align(hull);
        var inverse = _transform.GetInvWorldMatrix(hull);
        var spot = Vector2.Transform(at, inverse);
        var here = _map.LocalToTile(hull, hull, new EntityCoordinates(hull, spot));

        // Caught in a wall as the hull closed round it, it comes free on the nearest side.
        if (CostOf(hull, here, Middle) != OpenTile && OpenNear(hull, spot) is { } open)
        {
            here = open;
            spot = _map.TileCenterToVector(hull, open);

            // Loose on the map still. SetWorldPosition would make it part of the hull.
            _transform.SetCoordinates(ent, new EntityCoordinates(map, Vector2.Transform(spot, _transform.GetWorldMatrix(hull))));
        }

        // A tile is passed once the drone is in the middle of it, so it doesn't cut a corner.
        comp.Way.RemoveRange(0, Math.Max(0, comp.Way.IndexOf(here)));
        if (comp.Way.Count > 0 && (_map.TileCenterToVector(hull, comp.Way[0]) - spot).Length() < 0.2f)
            comp.Way.RemoveAt(0);

        Vector2? goal = work is { } far ? Vector2.Transform(far, inverse) : null;
        Vector2i? end = goal is { } target ? _map.LocalToTile(hull, hull, new EntityCoordinates(hull, target)) : null;

        // Beside work that has moved on it looks again at once, as that way is short. Further off, or with no way there, it waits.
        var beside = comp.WayEnd is { } was && (here == was || comp.Way.Count > 0 && comp.Way.Count <= comp.Near + 1f);
        var due = comp.WayEnd == end ? comp.NextWay : beside ? now : comp.NextWay - WayStep + MovedStep;
        if (comp.Hull != hull.Owner || now >= due && here != end && (comp.WayEnd != end || !Open(comp, hull, here)))
        {
            comp.Way = WayThrough(hull, here, end, area, Corners);
            comp.Tight = false;

            // It keeps clear of the corners of hulls that lie askew. Only on the way out it squeezes past, if that spares it a shut door.
            if (end == null && _joined.Count > 1 && (comp.Way.Count == 0 || comp.Way.Exists(tile => CostOf(hull, tile, Corners) != OpenTile)))
            {
                var tight = WayThrough(hull, here, end, area, Middle);
                if (tight.Count > 0 && (comp.Way.Count == 0 || tight.TrueForAll(tile => CostOf(hull, tile, Middle) == OpenTile)))
                {
                    comp.Way = tight;
                    comp.Tight = true;
                }
            }

            comp.WayEnd = end;
            comp.NextWay = now + WayStep;
        }

        // Near enough counts by the way there too, or it would stop on the wrong side of a wall.
        comp.Hull = hull;
        comp.There = goal is { } place && (place - spot).Length() <= comp.Near && (here == end || comp.Way.Count > 0 && comp.Way[^1] == end
            && comp.Way.Count <= comp.Near + 1f && comp.Way.TrueForAll(tile => tile == end || CostOf(hull, tile, Corners) == OpenTile));

        // With no way on, as at a shut door, it waits in the middle of its tile.
        comp.Aim = comp.There ? spot
            : Open(comp, hull, here) ? _map.TileCenterToVector(hull, comp.Way[Stride(comp, hull, spot)])
            : goal is { } own && here == end ? own
            : CostOf(hull, here, Middle) == OpenTile ? _map.TileCenterToVector(hull, here)
            : spot;

        // At once, or it would fly on through the ship for another tick.
        Ride(ent, (float) _timing.TickPeriod.TotalSeconds);
        return here == end || comp.Way.Count > 0;
    }

    /// <summary>The body of a belt rock, which fills the whole of its grid. Null for any other hull.</summary>
    private Entity<WGAsteroidComponent>? RockOf(EntityUid hull)
    {
        return TryComp<WGAsteroidGridComponent>(hull, out var grid) && TryComp<WGAsteroidComponent>(grid.RockUid, out var rock)
            ? (grid.RockUid.Value, rock)
            : null;
    }

    /// <summary>Where to work at a spot inside a belt rock: right beside it, and for the middle of it on the side the drone is on.</summary>
    private Vector2 BesideRock(EntityUid site, Vector2 work, Vector2 at)
    {
        if (RockOf(site) is not { } rock)
            return work;

        var middle = _transform.GetWorldPosition(rock);
        var way = work - middle;
        if (way.Length() >= rock.Comp.Radius)
            return work;

        if (way.Length() < 1f)
            way = at - middle;

        return middle + way.ToAngle().ToVec() * rock.Comp.Radius;
    }

    /// <summary>Works out how the joined hulls lie to the tiles of the one a drone goes by.</summary>
    private void Align(Entity<MapGridComponent> hull)
    {
        _aligned.Clear();
        var toWorld = _transform.GetWorldMatrix(hull);
        foreach (var grid in _joined)
        {
            var fromHull = toWorld * _transform.GetInvWorldMatrix(grid);
            if (RockOf(grid) is { } rock)
                _aligned.Add((grid, fromHull, Transform(rock).LocalPosition, rock.Comp.Radius));
            else
                _aligned.Add((grid, fromHull, default, 0f));
        }
    }

    /// <summary>The open tile of a hull nearest to a spot on it, if there is one close by.</summary>
    private Vector2i? OpenNear(Entity<MapGridComponent> hull, Vector2 spot)
    {
        return _map.GetLocalTilesIntersecting(hull, hull, Box2.CenteredAround(spot, new Vector2(WallReach, WallReach)), false)
            .Select(tile => tile.GridIndices)
            .Where(tile => CostOf(hull, tile, Middle) == OpenTile)
            .OrderBy(tile => (_map.TileCenterToVector(hull, tile) - spot).LengthSquared())
            .Cast<Vector2i?>()
            .FirstOrDefault();
    }

    /// <summary>Whether a drone can go on to the next tile of its way. It can't once a wall has swept it away from there.</summary>
    private bool Open(WGDroneFlightComponent comp, Entity<MapGridComponent> hull, Vector2i here)
    {
        return comp.Way.Count > 0 && (comp.Way[0] - here).LengthSquared <= 1f && CostOf(hull, comp.Way[0], comp.Tight ? Middle : Corners) == OpenTile;
    }

    /// <summary>How many tiles of its way past the next one a drone can fly straight on to within a step, without cutting a corner.</summary>
    private int Stride(WGDroneFlightComponent comp, Entity<MapGridComponent> hull, Vector2 spot)
    {
        var tiles = Math.Min(comp.Way.Count, (int) (comp.HullSpeed * Seconds));
        if (tiles < 2)
            return 0;

        var run = comp.Way[1] - comp.Way[0];
        if (MathF.Abs(Vector2Helpers.Cross(run, _map.TileCenterToVector(hull, comp.Way[0]) - spot)) > 0.2f)
            return 0;

        var stride = 1;
        var reach = comp.Tight ? Middle : Corners;
        while (stride < tiles && comp.Way[stride] - comp.Way[stride - 1] == run && CostOf(hull, comp.Way[stride], reach) == OpenTile)
        {
            stride++;
        }

        return stride - 1;
    }

    /// <summary>
    /// Moves a drone along with the hull it is in and towards its next tile. That takes every tick, or a ship that turns or
    /// brakes would sweep it against a wall.
    /// </summary>
    private void Ride(Entity<WGDroneFlightComponent> ent, float frameTime)
    {
        if (ent.Comp.Hull is not { } hull || TerminatingOrDeleted(hull))
            return;

        var at = _transform.GetWorldPosition(ent);
        var velocity = PaceOf(hull, at);
        var way = ent.Comp.Aim - Vector2.Transform(at, _transform.GetInvWorldMatrix(hull));
        if (way.LengthSquared() > 0.0001f)
        {
            var heading = _transform.GetWorldRotation(hull).RotateVec(Vector2.Normalize(way));
            velocity += heading * MathF.Min(ent.Comp.HullSpeed, way.Length() / frameTime);
            if (way.LengthSquared() > 0.04f)
                _transform.SetWorldRotation(ent, heading.ToWorldAngle());
        }

        _physics.SetLinearVelocity(ent, velocity);
    }

    /// <summary>
    /// The tiles from one in a hull to another, or else to the nearest side of it and of all that is joined to it. None if there is no way.
    /// </summary>
    private List<Vector2i> WayThrough(Entity<MapGridComponent> hull, Vector2i from, Vector2i? to, Box2 area, Vector2[] reach)
    {
        var inverse = _transform.GetInvWorldMatrix(hull);
        var bounds = hull.Comp.LocalAABB;
        if (to is { } end)
        {
            bounds = inverse.TransformBox(area).ExtendToContain(from).ExtendToContain(end);
        }
        else
        {
            foreach (var grid in _joined)
            {
                if (!HasComp<MapComponent>(grid))
                    bounds = bounds.Union(inverse.TransformBox(_lookup.GetWorldAABB(grid)));
            }
        }

        // The hulls with a row of tiles round them. Past that it is out, whatever stands there on a planet.
        var box = new Box2i(bounds.BottomLeft.Floored() - Vector2i.One, bounds.TopRight.Ceiled());
        var sides = new Vector2i[] { new(box.Left - 1, from.Y), new(box.Right + 1, from.Y), new(from.X, box.Bottom - 1), new(from.X, box.Top + 1) };
        _costs.Clear();
        var path = _pathfinding.GetPath(new PathfindingSystem.SimplePathArgs
        {
            Start = from,
            End = to ?? sides.MinBy(side => (side - from).LengthSquared),
            Limit = MostTiles,
            // Its work may be a wall. With no way to it, it looks no further than round the hulls.
            TileCost = tile => tile == to ? OpenTile
                : !box.Contains(tile) ? to == null ? OpenTile : 0f
                : _costs.TryGetValue(tile, out var cost) ? cost : _costs[tile] = CostOf(hull, tile, reach),
        });

        return path.Path?.Skip(1).ToList() ?? new List<Vector2i>();
    }

    /// <summary>
    /// What it costs to fly over a tile, or 0 if a wall or window of any of the joined hulls is there. A shut door costs so much that
    /// every open way is taken first.
    /// </summary>
    /// <param name="reach">The spots round the middle of the tile that have to be free of the other hulls, which may lie askew.</param>
    private float CostOf(Entity<MapGridComponent> hull, Vector2i tile, Vector2[] reach)
    {
        var cost = OpenTile;
        var middle = _map.TileCenterToVector(hull, tile);
        foreach (var (grid, fromHull, rock, radius) in _aligned)
        {
            if (radius > 0f && (Vector2.Transform(middle, fromHull) - rock).Length() < radius)
                return 0f;

            Vector2i? last = null;
            foreach (var offset in grid.Owner == hull.Owner ? Middle : reach)
            {
                var there = (Vector2.Transform(middle + offset, fromHull) / grid.Comp.TileSize).Floored();
                if (there == last)
                    continue;

                last = there;
                var here = CostOn(grid, there);
                if (here == 0f)
                    return 0f;

                cost = MathF.Max(cost, here);
            }
        }

        return cost;
    }

    /// <summary>The same for a tile of one hull alone.</summary>
    private float CostOn(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var cost = OpenTile;
        foreach (var uid in _map.GetAnchoredEntities(grid, grid, tile))
        {
            if (!TryComp<PhysicsComponent>(uid, out var body) || !body.CanCollide || !body.Hard || (body.CollisionLayer & Walls) == 0)
                continue;

            if (!HasComp<DoorComponent>(uid))
                return 0f;

            cost = ShutDoor;
        }

        return cost;
    }
}
