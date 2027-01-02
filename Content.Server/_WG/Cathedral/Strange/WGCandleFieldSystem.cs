using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared._WG.Lattice;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>One person's candle.</summary>
public sealed class WGCandlePlace
{
    public required NetUserId User;

    /// <summary>Whom it burns for, by the name they came with, and the body they had.</summary>
    public required string Name;
    public EntityUid? Mob;

    /// <summary>Its place in the rings, and the candle itself, there or wherever it has been taken.</summary>
    public required int Place;
    public EntityUid? Candle;
    public bool Taken;

    /// <summary>It was set out for somebody who hasn't come yet.</summary>
    public bool Waits;

    /// <summary>When it takes light again after being snuffed.</summary>
    public TimeSpan Dark;
}

/// <summary>The Field of Candles: one for each visitor, whose flame leans toward them. Snuffing it is felt; taken away, it burns while they live.</summary>
public sealed partial class WGCandleFieldSystem : EntitySystem
{
    /// <summary>One in this many is for somebody who hasn't been, and there are always a few.</summary>
    private const int OneIn = 10, Few = 2;

    /// <summary>What it is to have one's candle put out.</summary>
    private const float Drift = 30f;

    /// <summary>What those near make of somebody who puts one out or takes one that isn't theirs, and from how far.</summary>
    private const float Seen = 40f, Near = 8f;

    private static readonly EntProtoId Candle = "WGCathedralLivingCandle", Held = "WGCathedralCandleTaken", Tree = "WGCathedralTree3";
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(5), Relights = TimeSpan.FromMinutes(10), Between = TimeSpan.FromMinutes(2);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;

    private readonly List<WGCandlePlace> _places = new();
    private readonly Dictionary<EntityUid, TimeSpan> _snuffed = new();

    /// <summary>The tree they stand round.</summary>
    private EntityCoordinates? _tree;
    private TimeSpan _next;

    /// <summary>Everybody who has a candle, or will.</summary>
    public IReadOnlyList<WGCandlePlace> Places => _places;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent((ref WGCathedralBuiltEvent args) => _chores.Add(args.Ground, OnBuilt));
        SubscribeLocalEvent<WGCathedralArrivedEvent>(OnArrived);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Forget());
        SubscribeLocalEvent<WGLivingCandleComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGLivingCandleComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGLivingCandleComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<WGLivingCandleComponent, WGCandleSnuffDoAfterEvent>(OnSnuffed);
        SubscribeLocalEvent<WGLivingCandleComponent, WGCandleTakeDoAfterEvent>(OnTaken);
    }

    private void Forget()
    {
        _places.Clear();
        _snuffed.Clear();
        _tree = null;
    }

    private void OnBuilt(Entity<WGCathedralLandComponent> ground)
    {
        if (ground.Comp.Plan?.Sites.Where(site => site.Kind == WGCathedralSiteKind.Candles).Select(site => (Vector2i?) site.Heart).FirstOrDefault() is { } heart)
            Lay(new EntityCoordinates(ground, Comp<WGCathedralLayerComponent>(ground).Centre + heart + new Vector2(0.5f, 0.5f)));
    }

    /// <summary>Plants the tree, and sets out a candle for everybody who has one.</summary>
    public void Lay(EntityCoordinates tree)
    {
        _tree = tree;
        SpawnAtPosition(Tree, tree);
        SetOut();
        Tend();
    }

    private void OnArrived(ref WGCathedralArrivedEvent args)
    {
        if (args.FirstTime)
            Come(args.Session.UserId, args.Mob);
    }

    /// <summary>Gives somebody who has set foot on the Shard their candle, or lights the one that was waiting for them.</summary>
    public WGCandlePlace? Come(NetUserId user, EntityUid mob)
    {
        var place = _places.FirstOrDefault(one => one.User == user) ?? Add(user, mob, false);
        if (place == null)
            return null;

        (place.Waits, place.Mob, place.Name) = (false, mob, Name(mob));
        SetOut();
        Tend();
        return place;
    }

    private WGCandlePlace? Add(NetUserId user, EntityUid mob, bool waits)
    {
        var free = Enumerable.Range(0, WGCandleField.Places).Except(_places.Where(one => !one.Taken).Select(one => one.Place)).Cast<int?>().FirstOrDefault();
        if (free == null)
        {
            // Full: the oldest of somebody who has left makes room.
            if (_places.FirstOrDefault(one => !one.Taken && !_players.TryGetSessionById(one.User, out _)) is not { } gone)
                return null;

            free = gone.Place;
            QueueDel(gone.Candle);
            _places.Remove(gone);
        }

        var place = new WGCandlePlace { User = user, Name = Name(mob), Mob = mob, Place = free.Value, Waits = waits };
        _places.Add(place);
        return place;
    }

    /// <summary>Sets down whatever candles aren't there, and a few for people who haven't come.</summary>
    private void SetOut()
    {
        if (_tree is not { } tree || TerminatingOrDeleted(tree.EntityId))
            return;

        var wanted = Math.Max(Few, (_places.Count + OneIn - 1) / OneIn) - _places.Count(one => one.Waits);
        if (wanted > 0)
        {
            var others = _players.Sessions.Where(session => !_world.HasSetFoot(session.UserId) && _places.All(one => one.User != session.UserId)
                && session.AttachedEntity is { } mob && Lives(mob)).ToList();
            _random.Shuffle(others);
            foreach (var session in others.Take(wanted))
                Add(session.UserId, session.AttachedEntity!.Value, true);
        }

        foreach (var place in _places)
        {
            if (place.Candle is { } there && !TerminatingOrDeleted(there))
                continue;

            // One that was taken and lost is back where it stood.
            if (place.Taken && _places.Any(other => other != place && !other.Taken && other.Place == place.Place))
                continue;

            place.Taken = false;
            place.Candle = Make(Candle, tree.Offset(WGCandleField.At(place.Place)), place);
        }
    }

    private EntityUid Make(EntProtoId what, EntityCoordinates at, WGCandlePlace place)
    {
        var candle = SpawnAtPosition(what, at);
        var comp = EnsureComp<WGLivingCandleComponent>(candle);
        comp.Tall = (byte) (place.Place * 7 % 5 % 3);
        Dirty(candle, comp);
        return candle;
    }

    /// <summary>Whether somebody is there to burn for: in a body of their own, and alive.</summary>
    private bool Lives(EntityUid mob)
    {
        return !HasComp<GhostComponent>(mob) && !HasComp<WGPilgrimComponent>(mob) && TryComp<MobStateComponent>(mob, out var state) && state.CurrentState is MobState.Alive or MobState.Critical;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        if (_places.Count == 0)
            return;

        SetOut();
        Tend();
    }

    /// <summary>Has every flame lean toward its owner, and lights or puts out those that should be.</summary>
    public void Tend()
    {
        var now = _timing.CurTime;
        foreach (var place in _places)
        {
            if (place.Candle is not { } candle || !TryComp<WGLivingCandleComponent>(candle, out var comp))
                continue;

            // Whoever comes back in another body has their candle still.
            if (_players.TryGetSessionById(place.User, out var session) && session.AttachedEntity is { } mob && Lives(mob))
                place.Mob = mob;

            var way = WGCandleField.Unlit;
            if (!place.Waits && now >= place.Dark && place.Mob is { } owner && !TerminatingOrDeleted(owner) && Lives(owner))
                way = Toward(candle, owner);

            var violet = place.Mob is { } one && HasComp<WGChoirMemberComponent>(one);
            if (way == comp.Way && violet == comp.Violet)
                continue;

            (comp.Way, comp.Violet) = (way, violet);
            Dirty(candle, comp);
            _light.SetEnabled(candle, way != WGCandleField.Unlit);
            _light.SetColor(candle, Color.FromHex(violet ? "#aa78ff" : "#ffb060"));
        }
    }

    /// <summary>The way a candle leans whose owner is somewhere: straight across the world, or out to them past the edge of it.</summary>
    private byte Toward(EntityUid candle, EntityUid owner)
    {
        var (from, to) = (Transform(candle), Transform(owner));
        if (from.MapUid == to.MapUid || _world.OnWorld(from.MapUid) && _world.OnWorld(to.MapUid))
            return WGCandleField.Way(_transform.GetWorldPosition(to) - _transform.GetWorldPosition(from));

        return Sector(candle) is { } here && Sector(owner) is { } there ? WGCandleField.Way(there - here) : WGCandleField.Upright;
    }

    /// <summary>Where something is in the sector. While the Shard is under, that is where its rift is.</summary>
    private Vector2? Sector(EntityUid uid)
    {
        if (_world.SectorPosition(uid) is { } at)
            return at;

        return _world.TryGetWorld(out var world) && _world.OnWorld(Transform(uid).MapUid) ? _transform.GetWorldPosition(world.Value.Owner) : null;
    }

    private WGCandlePlace? Whose(EntityUid candle)
    {
        return _places.FirstOrDefault(place => place.Candle == candle);
    }

    private void OnExamined(Entity<WGLivingCandleComponent> ent, ref ExaminedEvent args)
    {
        if (Whose(ent) is { } place)
            args.PushMarkup(Loc.GetString(place.Waits ? "wg-cathedral-candle-waits" : "wg-cathedral-candle-name", ("name", FormattedMessage.EscapeText(place.Name))));
    }

    private void OnHand(Entity<WGLivingCandleComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || Whose(ent) is not { Taken: false } || ent.Comp.Way == WGCandleField.Unlit)
            return;

        args.Handled = true;
        Start(ent, args.User, new WGCandleSnuffDoAfterEvent());
    }

    private void OnVerbs(Entity<WGLivingCandleComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || Whose(ent) is not { Taken: false, Waits: false })
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb { Text = Loc.GetString("wg-cathedral-candle-take"), Act = () => Start(ent, user, new WGCandleTakeDoAfterEvent()) });
    }

    private void Start(EntityUid candle, EntityUid user, DoAfterEvent done)
    {
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(1), done, candle, candle) { BreakOnMove = true, NeedHand = true });
    }

    private void OnSnuffed(Entity<WGLivingCandleComponent> ent, ref WGCandleSnuffDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        Snuff(ent, args.User);
    }

    /// <summary>Puts a candle out. Whoever it burns for feels it, wherever they are.</summary>
    public bool Snuff(EntityUid candle, EntityUid user)
    {
        var now = _timing.CurTime;
        if (Whose(candle) is not { Taken: false, Waits: false } place || now < place.Dark)
            return false;

        if (_snuffed.GetValueOrDefault(user) > now)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-candle-hand"), candle, user);
            return false;
        }

        _snuffed[user] = now + Between;
        place.Dark = now + Relights;
        _popup.PopupEntity(Loc.GetString("wg-cathedral-candle-snuffed"), candle, user);
        if (place.Mob is { } victim && !TerminatingOrDeleted(victim))
        {
            _drift.Add(victim, Drift, WGDriftFlavour.Unmooring);
            _popup.PopupEntity(Loc.GetString("wg-cathedral-candle-victim"), victim, victim, PopupType.LargeCaution);
        }

        _news.Heard(user, Seen, Near);
        Tend();
        return true;
    }

    private void OnTaken(Entity<WGLivingCandleComponent> ent, ref WGCandleTakeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        Take(ent, args.User);
    }

    /// <summary>Takes a candle out of the field, into somebody's hand. It is theirs to carry from then on, whosever it is.</summary>
    public EntityUid? Take(EntityUid candle, EntityUid user)
    {
        if (Whose(candle) is not { Taken: false, Waits: false } place)
            return null;

        var held = Make(Held, Transform(user).Coordinates, place);
        (place.Candle, place.Taken, place.Dark) = (held, true, TimeSpan.Zero);
        QueueDel(candle);
        _hands.TryPickupAnyHand(user, held);
        if (place.Mob != user)
            _news.Heard(user, Seen, Near);

        Tend();
        return held;
    }
}
