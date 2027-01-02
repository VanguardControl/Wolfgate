using System.Linq;
using System.Numerics;
using Content.Server._NF.Bank;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Contracts;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Lattice;
using Content.Server._WG.Numob;
using Content.Server.Chat.Managers;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server._WG.BankLedger;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Procession;
using Content.Shared._WG.Hope;
using Content.Shared._WG.Lattice;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Procession;

/// <summary>The Sultan's hymn on the Shard. In its range the world's laws are off and some of the faithful follow whoever carries it.</summary>
public sealed partial class WGCathedralProcessionSystem : EntitySystem
{
    /// <summary>The hymn that does this, by <see cref="WGHymnSourceComponent.Source"/>.</summary>
    private const string Hers = "Sultan";

    /// <summary>Tiles from it within which nobody is struck who has nothing in their hands to strike with.</summary>
    public const float Truce = 6f;

    /// <summary>Tiles from it at which a shot or a blast ends that, and what follows it.</summary>
    private const float ShotReach = 30f;

    /// <summary>Seconds of the hymn before somebody opens their eyes, decides, and wakes in the pews with and without the Precentor.</summary>
    public const float Opens = 10f, Decides = 25f, Wakes = 40f, WakesLed = 80f;

    /// <summary>Seconds from the first in the pews to wake to the last.</summary>
    private const float OneByOne = 24f;

    /// <summary>How many of those who hear it follow, and the most who ever follow one hymn.</summary>
    public const float Follows = 0.35f;
    public const int Most = 30;

    /// <summary>How likely each of them is to turn back every <see cref="DoubtEvery"/> while the alarm rings.</summary>
    private const float Doubt = 0.1f;

    /// <summary>What they say as they open their eyes, as numbered in <c>procession.ftl</c>, and how often one of them does.</summary>
    private const int Lines = 12;
    private const float Speaks = 0.3f;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1), DoubtEvery = TimeSpan.FromSeconds(10);

    /// <summary>How long those who stay won't be moved again, how long violence is remembered, and how soon somebody forgets what they heard.</summary>
    private static readonly TimeSpan Settles = TimeSpan.FromMinutes(5), ShotFor = TimeSpan.FromSeconds(60), Forgets = TimeSpan.FromSeconds(20);

    [Dependency] private BankSystem _bank = default!;
    [Dependency] private WGBankLedgerSystem _bankLedger = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IChatManager _chats = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NPCSteeringSystem _steering = default!;
    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralAlarmSystem _alarm = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralFacesSystem _faces = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGChoirSystem _choir = default!;
    [Dependency] private WGContractSystem _contracts = default!;
    [Dependency] private WGPlayerShipSystem _ships = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <summary>Each hymn of hers that is being sung now, wherever it is.</summary>
    private readonly List<Hymn> _hymns = new();
    private readonly Dictionary<EntityUid, float> _seats = new();
    private TimeSpan _next;

    /// <summary>A hymn being sung: its source, whoever carries it, where, and how many tiles it reaches.</summary>
    private readonly record struct Hymn(Entity<WGProcessionComponent> Source, EntityUid Leads, MapCoordinates At, float Range);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(NPCSteeringSystem));
        UpdatesBefore.Add(typeof(Content.Server.Physics.Controllers.MoverController));
        SubscribeLocalEvent<MobGunHeardEvent>(OnShot);
        SubscribeLocalEvent<MobJudgeHostileEvent>(OnJudge);
        SubscribeLocalEvent<WGFollowsHerComponent, MobStateChangedEvent>(OnFollowerState);
        SubscribeLocalEvent<WGFollowsHerComponent, ComponentShutdown>(OnFollowerGone);
        InitializeLeading();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        Gather();
        var now = _timing.CurTime;
        GatherFiles(now);
        foreach (var hymn in _hymns)
        {
            Track(hymn, now);
            Walk(hymn, now);
        }

        foreach (var file in _files)
        {
            Track(file, now);
            Walk(file, now);
        }

        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        Hear(now);
        KeepOff(now);
        Mind(now);
    }

    private void Gather()
    {
        _hymns.Clear();
        var sources = EntityQueryEnumerator<WGHymnSourceComponent>();
        while (sources.MoveNext(out var uid, out var hymn))
        {
            if (hymn.Silent || hymn.Source != Hers || hymn.Range <= 0f)
                continue;

            var parent = Transform(uid).ParentUid;
            var carried = HasComp<HandsComponent>(parent);
            var leads = carried ? parent : uid;
            var at = _transform.GetMapCoordinates(leads);
            if (at.MapId == MapId.Nullspace)
                continue;

            var procession = EnsureComp<WGProcessionComponent>(uid);
            if (carried && HasComp<ActorComponent>(parent))
                procession.By = parent;
            _hymns.Add(new Hymn((uid, procession), leads, at, hymn.Range));
        }
    }

    /// <summary>The nearest hymn of hers that carries to a place.</summary>
    private Hymn? At(MapCoordinates at)
    {
        Hymn? best = null;
        var nearest = float.MaxValue;
        foreach (var hymn in _hymns)
        {
            if (hymn.At.MapId != at.MapId)
                continue;

            var distance = (hymn.At.Position - at.Position).Length();
            if (distance > hymn.Range || distance >= nearest)
                continue;

            nearest = distance;
            best = hymn;
        }

        return best;
    }

    /// <summary>Whether her hymn is sung near enough to something that the Shard's laws don't hold there.</summary>
    public bool Covers(EntityUid uid)
    {
        return _hymns.Count > 0 && Covers(_transform.GetMapCoordinates(uid));
    }

    /// <summary>Whether her hymn is sung near enough to a place for that.</summary>
    public bool Covers(MapCoordinates at) => At(at) != null;

    /// <summary>Whether somebody is close enough to the hymn to be safe from beadles, with empty hands and no violence near it.</summary>
    public bool Spares(EntityUid uid) => SparedBy(uid) != null;

    /// <summary>Whoever carries the hymn that keeps somebody safe, or the lamp itself where it stands. Null if none does.</summary>
    public EntityUid? SparedBy(EntityUid uid)
    {
        if (_hymns.Count == 0)
            return null;

        var at = _transform.GetMapCoordinates(uid);
        return At(at) is { } hymn && (hymn.At.Position - at.Position).Length() <= Truce && _timing.CurTime >= hymn.Source.Comp.Broken ? hymn.Leads : null;
    }

    /// <summary>Whether one of the Shard's people has heard it for long enough to have opened their eyes.</summary>
    public bool Woken(EntityUid uid)
    {
        return CompOrNull<WGHearsHerComponent>(uid) is { For: >= Opens } hears && _timing.CurTime - hears.Last < Forgets;
    }

    /// <summary>Once a second: everybody within earshot has heard a second more of it.</summary>
    private void Hear(TimeSpan now)
    {
        var slowed = EntityQueryEnumerator<WGHymnSlowedComponent>();
        while (slowed.MoveNext(out var uid, out _))
        {
            if (!_world.OnWorld(Transform(uid).MapUid) || !Covers(uid))
                RemCompDeferred<WGHymnSlowedComponent>(uid);
        }

        if (_hymns.Count == 0)
        {
            _seats.Clear();
            return;
        }

        var members = EntityQueryEnumerator<WGChoirMemberComponent>();
        while (members.MoveNext(out var uid, out var member))
        {
            if (!Covers(uid))
                continue;

            // The song can't get to a body that hears this.
            if (_choir.HasFallen(uid))
                _choir.HoldDown((uid, member));
            else if (_world.OnWorld(Transform(uid).MapUid) && HasComp<ActorComponent>(uid))
                EnsureComp<WGHymnSlowedComponent>(uid);
        }

        if (!_table.TryGetTable(out var ground))
            return;

        var sung = false;
        foreach (var hymn in _hymns)
        {
            sung |= hymn.At.MapId == Transform(ground.Value).MapID;
        }

        if (!sung)
        {
            _seats.Clear();
            return;
        }

        var walkers = EntityQueryEnumerator<WGTimetableWalkerComponent, WGPilgrimComponent, TransformComponent>();
        while (walkers.MoveNext(out var uid, out var walker, out var pilgrim, out var xform))
        {
            if (walker.Squad >= 0 || xform.MapUid != ground.Value.Owner || !_mobs.IsAlive(uid) || HasComp<WGFollowsHerComponent>(uid))
                continue;

            if (At(_transform.GetMapCoordinates(uid, xform)) is not { } hymn)
            {
                Fade((uid, walker), ground.Value, now);
                continue;
            }

            var hears = EnsureComp<WGHearsHerComponent>(uid);
            hears.Last = now;
            hears.For += (float) Every.TotalSeconds;
            if (hears.For < Opens)
                continue;

            if (!pilgrim.EyesOpen)
            {
                // They stop where they are, and listen until they have made up their minds.
                _table.Lose((uid, walker));
                _table.Trouble((uid, walker), TimeSpan.FromSeconds(Decides - Opens + 3f));
                if (_random.Prob(Speaks))
                    _table.Say(uid, Loc.GetString($"wg-cathedral-follow-{_random.Next(Lines) + 1}"));
            }

            if (hears.For < Decides || now < hears.Again || HasComp<WGRunnerComponent>(uid) || _alarm.Rung || now < hymn.Source.Comp.Broken
                || hymn.Source.Comp.Followers.Count >= Most)
                continue;

            hears.Again = now + Settles;
            if (_random.Prob(Follows))
                Follow(hymn.Source, (uid, walker));
        }

        WakePews(now);
    }

    /// <summary>Somebody can't hear it any more: they shut their eyes, and after a while have forgotten it.</summary>
    private void Fade(Entity<WGTimetableWalkerComponent> ent, Entity<WGTimetableComponent> ground, TimeSpan now)
    {
        if (!TryComp<WGHearsHerComponent>(ent, out var hears) || now - hears.Last < Forgets)
            return;

        if (hears.For > 0f && !ent.Comp.Lost)
            _table.SetEyes(ent, ground.Comp.Awake);
        hears.For = 0f;
        if (now >= hears.Again)
            RemCompDeferred<WGHearsHerComponent>(ent);
    }

    /// <summary>Those in the pews wake one after another, and get up.</summary>
    private void WakePews(TimeSpan now)
    {
        if (_alarm.Rung || !_pews.TryGet(out var nave))
            return;

        var after = nave.Value.Comp.Precentor is { } leads && !TerminatingOrDeleted(leads) ? WakesLed : Wakes;
        var map = Transform(nave.Value).MapID;
        if (!_hymns.Any(hymn => hymn.At.MapId == map))
            return;

        foreach (var seat in nave.Value.Comp.Seats)
        {
            if (!TryComp<WGCathedralPewComponent>(seat, out var pew) || pew.Sitter is not { Down: false, Standing: null, Kind: WGPewKind.Old or WGPewKind.Taken })
                continue;

            if (At(_transform.GetMapCoordinates(seat)) is not { } hymn || now < hymn.Source.Comp.Broken)
            {
                _seats.Remove(seat);
                continue;
            }

            var heard = _seats[seat] = _seats.GetValueOrDefault(seat) + (float) Every.TotalSeconds;
            if (heard < after + (uint) seat.GetHashCode() * 2654435761u % 1000 / 1000f * OneByOne || hymn.Source.Comp.Followers.Count >= Most)
                continue;

            _seats.Remove(seat);
            Rise(nave.Value, (seat, pew), hymn.Source);
        }
    }

    private void OnShot(ref MobGunHeardEvent args)
    {
        if (_hymns.Count > 0 && !TerminatingOrDeleted(args.User))
            Disturb(_transform.GetMapCoordinates(_world.Outside(args.User)));
    }

    /// <summary>Violence near the hymn: whoever followed it goes back where they came from, and for a while nobody holds back any more.</summary>
    public void Disturb(MapCoordinates at, float reach = ShotReach)
    {
        foreach (var hymn in _hymns)
        {
            if (TerminatingOrDeleted(hymn.Leads) || TerminatingOrDeleted(hymn.Source) || hymn.At.MapId != at.MapId || (hymn.At.Position - at.Position).Length() > reach || !_world.OnWorld(Transform(hymn.Leads).MapUid))
                continue;

            hymn.Source.Comp.Broken = _timing.CurTime + ShotFor;
            foreach (var follower in hymn.Source.Comp.Followers.ToArray())
            {
                if (TryComp<WGFollowsHerComponent>(follower, out var follows))
                    TurnBack((follower, follows));
            }
        }
    }
}
