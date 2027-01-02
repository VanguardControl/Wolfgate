using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Lattice;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.Hands.Systems;
using Content.Server.Humanoid;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Server._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Lattice;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.SSDIndicator;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>On somebody who has claimed the place kept for them by naming it.</summary>
[RegisterComponent, Access(typeof(WGExchangeSystem))]
public sealed partial class WGTookPlaceComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>Somebody whose place has been taken. They have got up, and would like to go home.</summary>
[RegisterComponent, Access(typeof(WGExchangeSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGExchangedComponent : Component
{
    /// <summary>Their name as it is on the Wall, if it is.</summary>
    [ViewVariables]
    public string Whole = string.Empty;

    /// <summary>The ship of whoever took their place.</summary>
    [ViewVariables]
    public EntityUid? Ship;

    [ViewVariables]
    public TimeSpan Rose;

    /// <summary>When they last asked if there is room, and when they do again.</summary>
    [ViewVariables]
    public TimeSpan? Asked;

    [ViewVariables]
    public TimeSpan NextAsk;

    /// <summary>The pace they had, while they go slowly by themselves.</summary>
    [ViewVariables]
    public (float Walk, float Run)? Pace;
}

/// <summary>Taking your kept place and accepting the song frees whoever had it. They walk to your ship and ask for a berth.</summary>
public sealed partial class WGExchangeSystem : EntitySystem
{
    /// <summary>Tiles from a ship at which they get up, at the least.</summary>
    private const float FromShip = 14f;

    /// <summary>Tiles from which they ask, from which they hear an answer, and from a hull at which somebody has come off it.</summary>
    private const float Asks = 5f, Hears = 5f, OffShip = 14f;

    /// <summary>Tiles in front of an airlock at which they stand.</summary>
    private const float Before = 1.9f;

    /// <summary>How near to where they are going is there, and how far from a hull they walk round it. The second has to be the larger.</summary>
    private const float Reaches = 1.2f, Clearance = 1.8f;

    /// <summary>Whose command it is that keeps them by a ship.</summary>
    private const string Issuer = "exchange";

    /// <summary>The looks somebody can have, by their clothes in <c>dissenters.yml</c>.</summary>
    private static readonly ProtoId<StartingGearPrototype>[] Clothes = { "WGFreedGear1", "WGFreedGear2", "WGFreedGear3" };
    private static readonly EntProtoId Freed = "WGMobFreed", Shoes = "ClothingShoesColorBlack";

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.5), AskAgain = TimeSpan.FromSeconds(60), Holds = TimeSpan.FromMinutes(5), Late = TimeSpan.FromSeconds(100);

    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private HumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationSpawningSystem _gear = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralSystem _rites = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGChoirSystem _choir = default!;
    [Dependency] private WGDissenterSystem _dissenters = default!;
    [Dependency] private WGLongWalkSystem _walks = default!;
    [Dependency] private WGOpenGraveSystem _graves = default!;
    [Dependency] private WGPlayerShipSystem _ships = default!;
    [Dependency] private WGSquadSystem _squads = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <summary>The ship each visitor came off.</summary>
    private readonly Dictionary<EntityUid, EntityUid> _cameBy = new();

    /// <summary>Those who get up at the next bell, the ship each goes to, and the grave with their name on it.</summary>
    private readonly List<(string Name, string Whole, EntityUid? Ship, Vector2? Grave)> _due = new();

    /// <summary>Whose places have been taken this round. Nobody gets up twice.</summary>
    private readonly HashSet<string> _taken = new();

    /// <summary>Who has come home this round.</summary>
    private readonly List<string> _home = new();
    private TimeSpan _next;
    private double _t;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChoirJoinedEvent>(OnJoined);
        SubscribeLocalEvent<WGCathedralArrivedEvent>(OnArrived);
        SubscribeLocalEvent<WGDissenterHomeEvent>(OnHome);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEnd);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _cameBy.Clear();
            _due.Clear();
            _taken.Clear();
            _home.Clear();
        });
    }

    /// <summary>Remembers the hull that somebody has just come off.</summary>
    private void OnArrived(ref WGCathedralArrivedEvent args)
    {
        if (NearestShip(args.Mob, OffShip) is { } ship)
            _cameBy[args.Mob] = ship;
    }

    private EntityUid? NearestShip(EntityUid mob, float within)
    {
        var at = _transform.GetMapCoordinates(mob);
        EntityUid? nearest = null;
        var best = within;
        var grids = EntityQueryEnumerator<ShuttleComponent, Robust.Shared.Map.Components.MapGridComponent, TransformComponent>();
        while (grids.MoveNext(out var uid, out _, out var grid, out var xform))
        {
            if (xform.MapID != at.MapId || uid == xform.MapUid || !_ships.IsPlayerShip(uid) || HasComp<WGMirrorShipComponent>(uid) || _docking.GetDocks(uid).Count == 0)
                continue;

            var off = _transform.GetWorldMatrix(xform).TransformBox(grid.LocalAABB).ClosestPoint(at.Position) - at.Position;
            if (off.Length() >= best)
                continue;

            best = off.Length();
            nearest = uid;
        }

        return nearest;
    }

    /// <summary>Somebody has taken the place that is kept for them. They are told so, and the song asks them, as if they had sat down.</summary>
    public void Take(EntityUid mob, LocId says)
    {
        if (!HasComp<WGPlaceKeptComponent>(mob) || !_mobs.IsAlive(mob) || _world.Belongs(mob) || HasComp<WGChoirOfferComponent>(mob) || !TryComp<ActorComponent>(mob, out var actor))
            return;

        EnsureComp<WGTookPlaceComponent>(mob).Until = _timing.CurTime + Holds;
        _popup.PopupEntity(Loc.GetString(says), mob, mob, PopupType.Medium);
        _choir.Offer(actor.PlayerSession, mob);
    }

    /// <summary>If the place was somebody else's, they are free of it.</summary>
    private void OnJoined(ref WGChoirJoinedEvent args)
    {
        var took = TryComp<WGTookPlaceComponent>(args.Mob, out var said) && _timing.CurTime < said.Until;
        RemComp<WGTookPlaceComponent>(args.Mob);
        if (!took && !_pews.Sits(args.Mob) || !TryComp<WGPlaceKeptComponent>(args.Mob, out var place) || place.Own || place.Name.Length == 0
            || !_taken.Add(place.Whole.Length > 0 ? place.Whole : place.Name))
            return;

        _graves.TryGetKept(args.Mob, out var grave);
        _due.Add((place.Name, place.Whole, _cameBy.TryGetValue(args.Mob, out var ship) ? ship : null, grave));
        Log.Info($"{ToPrettyString(args.Mob)} took {place.Name}'s place.");
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var t = WGCathedralBreath.At(now);
        var rang = _t < WGCathedralBreath.Stroke && t >= WGCathedralBreath.Stroke;
        _t = t;
        if (rang && _due.Count > 0)
        {
            foreach (var (name, whole, ship, grave) in _due)
            {
                Rise(name, whole, ship, grave);
            }

            _due.Clear();
        }

        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var all = EntityQueryEnumerator<WGExchangedComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var freed, out var xform))
        {
            if (!TryComp<WGDissenterComponent>(uid, out var free))
                RemCompDeferred<WGExchangedComponent>(uid);
            else if (free.By != null)
                Hurry((uid, freed));
            else if (_mobs.IsAlive(uid) && free is { Says: null, Ashore: null } && _world.OnWorld(xform.MapUid))
                GoOn((uid, freed), xform, now);
        }
    }

    /// <summary>Has somebody get up from their grave, or while that won't do, from the nearest to their ship that nobody is looking at.</summary>
    public EntityUid? Rise(string name, string whole, EntityUid? ship, Vector2? grave = null)
    {
        if (!_world.TryGetGround(out var ground) || ground.Value.Comp.Plan is not { } plan || !_table.TryGetTable(out var table))
            return null;

        ship = ship is { } theirs && Lies(theirs, ground.Value) ? theirs : FirstShip(ground.Value);
        var origin = ground.Value.Comp.Origin;
        var to = ship is { } hull ? _transform.GetWorldPosition(hull) : origin + (Vector2) plan.Chapels[0].Centre;
        EntityUid? body = null;
        IEnumerable<Vector2> graves = plan.Cells.Where(pair => pair.Value is WGCathedralCell.Grave or WGCathedralCell.OpenGrave)
            .Select(pair => new Vector2(origin.X + pair.Key.X + 0.5f, origin.Y + pair.Key.Y + 0.5f)).OrderBy(at => (at - to).LengthSquared());
        foreach (var at in grave is { } own ? graves.Prepend(own) : graves)
        {
            if ((at - to).Length() < FromShip || !_table.IsUnseen(ground.Value, at) || !_squads.IsClear(ground.Value, at))
                continue;

            body = SpawnAttachedTo(Freed, new EntityCoordinates(ground.Value, at));
            break;
        }

        if (body is not { } one)
            return null;

        RemComp<SSDIndicatorComponent>(one);
        Dress(one, name, whole);
        var freed = EnsureComp<WGExchangedComponent>(one);
        (freed.Whole, freed.Ship, freed.Rose) = (whole, ship, _timing.CurTime);
        if (TryComp<MovementSpeedModifierComponent>(one, out var speed))
        {
            freed.Pace = (speed.BaseWalkSpeed, speed.BaseSprintSpeed);
            _speed.ChangeBaseSpeed(one, WGTimetableLine.Pace, WGTimetableLine.Pace, speed.BaseAcceleration, speed);
        }

        _dissenters.Free(one, null, null);
        Log.Info($"{ToPrettyString(one)} gets up, and makes for {(ship is { } s ? ToPrettyString(s) : "nobody's ship")}.");
        return one;
    }

    /// <summary>They look as they did, if they lie dead somewhere this round, and are in what they came in, with their shoes in their hand.</summary>
    private void Dress(EntityUid uid, string name, string whole)
    {
        EntityUid? was = null;
        var bodies = EntityQueryEnumerator<HumanoidAppearanceComponent, MetaDataComponent>();
        while (whole.Length > 0 && bodies.MoveNext(out var body, out _, out var meta))
        {
            if (body != uid && meta.EntityName == whole)
                was = body;
        }

        if (was is { } source)
            _humanoid.CloneAppearance(source, uid);
        else
            _humanoid.LoadProfile(uid, HumanoidCharacterProfile.RandomWithSpecies());

        _meta.SetEntityName(uid, whole.Length > 0 ? whole : name);
        _gear.EquipStartingGear(uid, _proto.Index(_random.Pick(Clothes)));
        _hands.TryPickupAnyHand(uid, SpawnAttachedTo(Shoes, Transform(uid).Coordinates), checkActionBlocker: false);
    }

    /// <summary>With somebody to go with they go at their own pace again.</summary>
    private void Hurry(Entity<WGExchangedComponent> ent)
    {
        if (ent.Comp.Pace is not { } pace)
            return;

        ent.Comp.Pace = null;
        if (TryComp<MovementSpeedModifierComponent>(ent, out var speed))
            _speed.ChangeBaseSpeed(ent, pace.Walk, pace.Run, speed.BaseAcceleration, speed);
    }

    private bool Lies(EntityUid ship, EntityUid ground) => !TerminatingOrDeleted(ship) && Transform(ship).MapUid == ground && ship != ground;

    private EntityUid? FirstShip(EntityUid ground)
    {
        return _cameBy.Values.Where(ship => Lies(ship, ground)).Select(ship => (EntityUid?) ship).FirstOrDefault();
    }

    private void GoOn(Entity<WGExchangedComponent> ent, TransformComponent xform, TimeSpan now)
    {
        var there = ent.Comp.Ship is { } ship && xform.MapUid is { } map && Lies(ship, map) ? Airlock(ship, ent) : null;
        var at = _transform.GetWorldPosition(xform);
        var aboard = ent.Comp.Ship is { } hers && xform.GridUid == hers;
        var here = aboard || there is not { } spot || (spot.At - at).Length() < 1.6f;
        // What a player tells them comes first.
        var idle = !_commands.TryGetCommand(ent, out _, out var issuer) && !HasComp<WGLongWalkComponent>(ent);
        if (!here)
        {
            // Nobody sees them come, so it doesn't matter how. They don't walk where nobody is.
            if (now - ent.Comp.Rose > Late && _table.IsUnseen(xform.MapUid!.Value, at) && _table.IsUnseen(xform.MapUid.Value, there!.Value.At))
            {
                _walks.Stop(ent);
                _transform.SetCoordinates(ent, _squads.Footing(xform.MapUid.Value, there.Value.At));
            }
            else if (idle || issuer == Issuer)
            {
                var hull = ent.Comp.Ship!.Value;
                _walks.Send(ent, Round(hull, at, there!.Value.At), Reaches, _transform.GetWorldMatrix(hull).TransformBox(Comp<MapGridComponent>(hull).LocalAABB));
            }
        }
        else if (there is { } door)
        {
            // Told nothing, they would stroll off again.
            if (aboard && issuer == WGLongWalkSystem.Issuer)
                _walks.Stop(ent);
            else if (idle)
                _commands.Command(ent, MobCommand.Hold(aboard ? xform.Coordinates : new EntityCoordinates(xform.MapUid!.Value, door.At), Reaches, issuer: Issuer, priority: MobCommand.Encounter));
            if (!aboard)
                _face.TryFaceCoordinates(ent, door.Door);
        }

        if (now < ent.Comp.NextAsk || !here && ent.Comp.Ship != null && there != null)
            return;

        foreach (var (_, mob) in _world.Visitors().ToArray())
        {
            if (_world.Belongs(mob) || !_mobs.IsAlive(mob) || Transform(mob).MapUid != xform.MapUid || !_news.Sees(ent, mob, Asks))
                continue;

            ent.Comp.Asked = now;
            ent.Comp.NextAsk = now + AskAgain;
            _face.TryFaceCoordinates(ent, _transform.GetWorldPosition(mob));
            _table.Say(ent, Loc.GetString("wg-cathedral-exchange-room"));
            return;
        }
    }

    /// <summary>The next point on the way round a ship to a spot beside it, since a ground path runs into the hull.</summary>
    private Vector2 Round(EntityUid ship, Vector2 from, Vector2 to)
    {
        if (!TryComp<MapGridComponent>(ship, out var grid))
            return to;

        var inside = _transform.GetInvWorldMatrix(ship);
        var (at, goal) = (Vector2.Transform(from, inside), Vector2.Transform(to, inside));
        var hull = grid.LocalAABB;
        if (Clear(hull, at, goal))
            return to;

        var room = hull.Enlarged(Clearance);
        var corners = new[] { room.BottomLeft, room.BottomRight, room.TopRight, room.TopLeft };
        (float Length, Vector2 First) best = (float.MaxValue, goal);
        foreach (var first in corners)
        {
            if (!Clear(hull, at, first))
                continue;

            foreach (var second in corners)
            {
                var length = (first - at).Length() + (second - first).Length() + (goal - second).Length();
                if (length < best.Length && Clear(hull, first, second) && Clear(hull, second, goal))
                    best = (length, first);
            }
        }

        return Vector2.Transform(best.First, _transform.GetWorldMatrix(ship));
    }

    /// <summary>Whether the straight way between two places doesn't go through a box.</summary>
    private static bool Clear(Box2 box, Vector2 from, Vector2 to)
    {
        var way = to - from;
        var length = way.Length();
        return length < 0.01f || !new Ray(from, way / length).Intersects(box, out var off, out _) || off > length;
    }

    /// <summary>Where to stand before the nearest free airlock of a ship, and the airlock.</summary>
    private (Vector2 At, Vector2 Door)? Airlock(EntityUid ship, EntityUid from)
    {
        var near = _transform.GetWorldPosition(from);
        (Vector2, Vector2)? best = null;
        var least = float.MaxValue;
        foreach (var dock in _docking.GetDocks(ship))
        {
            if (dock.Comp.DockedWith != null)
                continue;

            var door = _transform.GetWorldPosition(dock);
            // An airlock's open side is the way it faces.
            var at = door + _transform.GetWorldRotation(dock).ToWorldVec() * Before;
            if ((at - near).LengthSquared() >= least)
                continue;

            least = (at - near).LengthSquared();
            best = (at, door);
        }

        return best;
    }

    /// <summary>Whatever is said to them once they have asked is yes to them.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        // While nobody makes a sound nobody has said yes either.
        if (!HasComp<ActorComponent>(args.Source) || _world.Belongs(args.Source) || _feasts.On?.Mute == true)
            return;

        var all = EntityQueryEnumerator<WGExchangedComponent, WGDissenterComponent>();
        while (all.MoveNext(out var uid, out var freed, out var free))
        {
            if (freed.Asked != null && free.By == null && _mobs.IsAlive(uid) && _senses.CanSeeEntity(uid, args.Source, Hears))
                _dissenters.Follow((uid, free), args.Source);
        }
    }

    private void OnHome(ref WGDissenterHomeEvent args)
    {
        if (!TryComp<WGExchangedComponent>(args.Mob, out var freed))
            return;

        _home.Add(Name(args.Mob));
        if (freed.Whole.Length > 0)
            _rites.CameHome(freed.Whole);
    }

    private void OnRoundEnd(RoundEndTextAppendEvent args)
    {
        foreach (var name in _home)
        {
            args.AddLine(Loc.GetString("wg-cathedral-exchange-home", ("name", FormattedMessage.EscapeText(name))));
        }
    }
}
