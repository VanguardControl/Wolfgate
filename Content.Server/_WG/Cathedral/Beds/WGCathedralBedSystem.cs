using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Lattice;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Doors;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.SSDIndicator;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Beds;

/// <summary>Puts whoever falls asleep outdoors to bed: a blanket at one unwatched stroke, a house in the nearest village at the next.</summary>
public sealed partial class WGCathedralBedSystem : EntitySystem
{
    /// <summary>How long somebody has to have slept, and how long after they were last hurt.</summary>
    public static readonly TimeSpan After = TimeSpan.FromSeconds(WGCathedralBreath.Length);

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(2), Tells = TimeSpan.FromSeconds(WGCathedralBreath.Length * 2), Dreams = TimeSpan.FromSeconds(20);

    /// <summary>What a second in one of their beds costs, and up to where.</summary>
    private const float Drift = 0.1f, DriftTo = 45f;

    /// <summary>Tiles to a bed's door and its chair, and from where somebody lay to whoever is told about it.</summary>
    private const float DoorWithin = 6f, ChairWithin = 3.5f, TellWithin = 7f;

    /// <summary>How many dreams there are in <c>beds.ftl</c>, one for each rising.</summary>
    public const int DreamsWritten = 8;

    private static readonly EntProtoId Blanket = "WGCathedralBlanketLaid";

    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRoofSystem _roofs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralWheelchairSystem _chairs = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <summary>Where somebody lay, the village they were taken to, until when it is told, and who has been.</summary>
    private readonly List<(Vector2 At, string Village, TimeSpan Until, HashSet<EntityUid> Told)> _taken = new();
    private TimeSpan _next;
    private double _t;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSleepersDoorComponent, BeforeDoorOpenedEvent>(OnOpen);
        SubscribeLocalEvent<WGTuckedInComponent, UnbuckledEvent>((uid, _, _) => RemCompDeferred<WGTuckedInComponent>(uid));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _taken.Clear());
    }

    /// <summary>Whether somebody sleeps, or has nobody in them.</summary>
    public bool Sleeps(EntityUid mob) => HasComp<SleepingComponent>(mob) || CompOrNull<SSDIndicatorComponent>(mob)?.IsSSD == true;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var t = WGCathedralBreath.At(now);
        var rang = _t < WGCathedralBreath.Stroke && t >= WGCathedralBreath.Stroke;
        _t = t;
        if (rang)
            Stroke(now);

        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        Look(now);
        Tell(now);
    }

    /// <summary>Who sleeps now, who has woken, and who was hurt meanwhile.</summary>
    private void Look(TimeSpan now)
    {
        var asleep = EntityQueryEnumerator<SleepingComponent, TransformComponent>();
        while (asleep.MoveNext(out var uid, out _, out var xform))
        {
            if (_world.OnWorld(xform.MapUid) && !HasComp<WGCathedralAsleepComponent>(uid))
                Begin(uid, now);
        }

        // Only somebody who has walked there is anybody's to mind.
        var left = EntityQueryEnumerator<WGPlaceKeptComponent, SSDIndicatorComponent, TransformComponent>();
        while (left.MoveNext(out var uid, out _, out var ssd, out var xform))
        {
            if (ssd.IsSSD && _world.OnWorld(xform.MapUid) && !HasComp<WGCathedralAsleepComponent>(uid))
                Begin(uid, now);
        }

        var all = EntityQueryEnumerator<WGCathedralAsleepComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var sleeper, out var xform))
        {
            if (!Sleeps(uid) || !_world.OnWorld(xform.MapUid))
            {
                Woke((uid, sleeper), xform, now);
                RemCompDeferred<WGCathedralAsleepComponent>(uid);
                continue;
            }

            var hurt = CompOrNull<DamageableComponent>(uid)?.TotalDamage.Float() ?? 0f;
            if (hurt > sleeper.Hurt + 0.5f)
                sleeper.Since = now;
            sleeper.Hurt = hurt;
            if (HasComp<WGTuckedInComponent>(uid))
                _drift.Add(uid, Drift * (float) Every.TotalSeconds, WGDriftFlavour.Unmooring, DriftTo);
        }
    }

    private void Begin(EntityUid mob, TimeSpan now)
    {
        var sleeper = AddComp<WGCathedralAsleepComponent>(mob);
        (sleeper.Since, sleeper.Fell) = (now, now);
        sleeper.Hurt = CompOrNull<DamageableComponent>(mob)?.TotalDamage.Float() ?? 0f;
    }

    private void Woke(Entity<WGCathedralAsleepComponent> ent, TransformComponent xform, TimeSpan now)
    {
        if (!HasComp<ActorComponent>(ent) || !_mobs.IsAlive(ent) || !_world.OnWorld(xform.MapUid))
            return;

        if (TryComp<WGTuckedInComponent>(ent, out var tucked) && !tucked.Told)
        {
            tucked.Told = true;
            _popup.PopupEntity(Loc.GetString("wg-cathedral-bed-woke"), ent, ent, PopupType.Medium);
        }

        // Everybody has the same one, all through a rising, and is told it in the same words.
        if (now - ent.Comp.Fell >= Dreams)
            _popup.PopupCursor(Loc.GetString($"wg-cathedral-dream-{Dream()}"), Comp<ActorComponent>(ent).PlayerSession);
    }

    /// <summary>The number of the dream that everybody has now.</summary>
    public int Dream() => _world.TryGetWorld(out var world) ? world.Value.Comp.Rises % DreamsWritten + 1 : 1;

    private void Stroke(TimeSpan now)
    {
        if (!_world.TryGetGround(out var ground))
            return;

        var all = EntityQueryEnumerator<WGCathedralAsleepComponent, WGPlaceKeptComponent>();
        while (all.MoveNext(out var uid, out var sleeper, out _))
        {
            if (now - sleeper.Since < After || !IsLeftOut(uid, ground.Value) || _eyes.On(uid))
                continue;

            if (sleeper.Blanket is { } blanket && !TerminatingOrDeleted(blanket))
                PutToBed((uid, sleeper), ground.Value, now);
            else
                sleeper.Blanket = SpawnAttachedTo(Blanket, Transform(uid).Coordinates);
        }
    }

    /// <summary>Whether somebody lies outdoors on the ground, alive, not held and not about to get up.</summary>
    private bool IsLeftOut(EntityUid mob, Entity<WGCathedralLandComponent> ground)
    {
        var xform = Transform(mob);
        if (xform.GridUid != ground.Owner || !_mobs.IsAlive(mob) || _world.Belongs(mob) || HasComp<WGTuckedInComponent>(mob)
            || CompOrNull<BuckleComponent>(mob)?.Buckled == true || _containers.IsEntityInContainer(mob)
            || CompOrNull<WGCathedralVisitorComponent>(mob)?.Worst >= WGSuspicion.Stranger || !TryComp<MapGridComponent>(ground, out var grid))
            return false;

        var tile = _maps.LocalToTile(ground, grid, xform.Coordinates);
        if (TryComp<RoofComponent>(ground, out var roof) && _roofs.IsRooved((ground, grid, roof), tile))
            return false;

        // Nobody goes to fetch anybody from where the song doesn't reach.
        return !_quiet.IsQuiet(mob);
    }

    /// <summary>Puts somebody into the nearest bed that is free, with all that is theirs. Nobody sees how.</summary>
    public bool PutToBed(Entity<WGCathedralAsleepComponent> ent, Entity<WGCathedralLandComponent> ground, TimeSpan now)
    {
        var at = _transform.GetWorldPosition(ent);
        if (FreeBed(ground, at) is not { } found)
            return false;

        var (bed, door) = found;
        var wheels = _chairs.Of(ent);
        if (TryComp<PullableComponent>(ent, out var pulled))
            _pulling.TryStopPull(ent, pulled);
        _buckle.TryUnbuckle(ent.Owner, ent.Owner, popup: false);

        var by = Transform(bed).Coordinates;
        var chair = Chair(bed) ?? by;
        foreach (var held in _hands.EnumerateHeld(ent.Owner).ToArray())
        {
            _hands.TryDrop(ent.Owner, held, chair, checkActionBlocker: false, doDropInteraction: false);
        }

        if (_inventory.TryUnequip(ent, "shoes", out var boots, silent: true, force: true))
            _transform.SetCoordinates(boots.Value, Transform(door).Coordinates.Offset(Inward(door) * 0.95f));

        _chairs.Put(ent, by, wheels);
        // Whoever can't be laid in it sleeps on beside it.
        if (!_buckle.TryBuckle(ent, ent, bed, popup: false))
            return true;

        if (ent.Comp.Blanket is { } blanket && !TerminatingOrDeleted(blanket) && !_containers.IsEntityInContainer(blanket))
            _transform.SetCoordinates(blanket, by);

        var tucked = EnsureComp<WGTuckedInComponent>(ent);
        (tucked.Bed, tucked.Door, tucked.Told) = (bed, door, false);
        var village = Village(ground, _transform.GetWorldPosition(bed));
        _taken.Add((at, village, now + Tells, new HashSet<EntityUid>()));
        _log.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):player} was asleep on the Shard and has been put to bed in {village}");
        return true;
    }

    /// <summary>The nearest bed behind one of the doors that are shut, with nobody in it.</summary>
    private (EntityUid Bed, EntityUid Door)? FreeBed(Entity<WGCathedralLandComponent> ground, Vector2 at)
    {
        var doors = new List<(EntityUid Door, Vector2 At)>();
        var all = EntityQueryEnumerator<WGSleepersDoorComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == ground.Owner)
                doors.Add((uid, _transform.GetWorldPosition(xform)));
        }

        foreach (var (door, _) in doors.OrderBy(door => (door.At - at).LengthSquared()))
        {
            var here = Transform(door).Coordinates;
            var bed = _lookup.GetEntitiesInRange<StrapComponent>(here, DoorWithin)
                .Where(strap => strap.Comp.Position == StrapPosition.Down && strap.Comp.BuckledEntities.Count == 0 && IsInside(door, Transform(strap).Coordinates))
                .OrderByDescending(strap => (Transform(strap).Coordinates.Position - here.Position).LengthSquared())
                .Select(strap => (EntityUid?) strap.Owner).FirstOrDefault();
            if (bed is { } free)
                return (free, door);
        }

        return null;
    }

    private EntityCoordinates? Chair(EntityUid bed)
    {
        var here = Transform(bed).Coordinates;
        return _lookup.GetEntitiesInRange<StrapComponent>(here, ChairWithin)
            .Where(strap => strap.Comp.Position != StrapPosition.Down)
            .OrderBy(strap => (Transform(strap).Coordinates.Position - here.Position).LengthSquared())
            .Select(strap => (EntityCoordinates?) Transform(strap).Coordinates).FirstOrDefault();
    }

    /// <summary>The way from a door into its house. It is drawn for one that is in a wall to the south.</summary>
    private Vector2 Inward(EntityUid door) => Transform(door).LocalRotation.RotateVec(Vector2.UnitY);

    /// <summary>Whether a place is on the inner side of a door, and no farther off than its house is deep.</summary>
    private bool IsInside(EntityUid door, EntityCoordinates place)
    {
        var from = Transform(door).Coordinates;
        if (place.EntityId != from.EntityId)
            return false;

        var off = place.Position - from.Position;
        var deep = Vector2.Dot(off, Inward(door));
        return deep > 0.4f && off.Length() <= DoorWithin;
    }

    /// <summary>What the village is called that something is in.</summary>
    private string Village(Entity<WGCathedralLandComponent> ground, Vector2 at)
    {
        var tile = at - ground.Comp.Origin;
        var village = ground.Comp.Plan?.Sites.Where(site => site.Kind == WGCathedralSiteKind.Village && site.Map != null)
            .OrderBy(site => ((Vector2) site.Heart - tile).LengthSquared()).Select(site => site.Map!.ID).FirstOrDefault();
        return village == null ? Loc.GetString("wg-cathedral-village-none") : Loc.GetString($"wg-cathedral-village-{village}");
    }

    /// <summary>For two breaths whoever comes by where somebody lay is told where they are. It is the truth.</summary>
    private void Tell(TimeSpan now)
    {
        _taken.RemoveAll(one => now >= one.Until);
        foreach (var (at, village, _, told) in _taken)
        {
            foreach (var (_, mob) in _world.Visitors())
            {
                if (told.Contains(mob) || !HasComp<WGCathedralVisitorComponent>(mob) || Sleeps(mob) || (_transform.GetWorldPosition(mob) - at).Length() > TellWithin
                    || _table.WhoPasses(mob, TellWithin) is not { } pilgrim)
                    continue;

                told.Add(mob);
                _table.Say(pilgrim, Loc.GetString("wg-cathedral-bed-told", ("village", village)));
            }
        }
    }

    /// <summary>The door is shut from the inside. It opens to whoever is in there, and to anybody while somebody has been put to bed in there.</summary>
    private void OnOpen(Entity<WGSleepersDoorComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (args.Cancelled || args.User is not { } user || IsInside(ent, Transform(user).Coordinates))
            return;

        var tucked = EntityQueryEnumerator<WGTuckedInComponent>();
        while (tucked.MoveNext(out _, out var one))
        {
            if (one.Door == ent.Owner)
                return;
        }

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-cathedral-bed-shut"), ent, user);
    }

    /// <summary>In front of the door behind which somebody was put to bed, if they were.</summary>
    public EntityCoordinates? DoorOf(EntityUid mob)
    {
        return TryComp<WGTuckedInComponent>(mob, out var tucked) && !TerminatingOrDeleted(tucked.Door)
            ? Transform(tucked.Door).Coordinates.Offset(-Inward(tucked.Door))
            : null;
    }
}
