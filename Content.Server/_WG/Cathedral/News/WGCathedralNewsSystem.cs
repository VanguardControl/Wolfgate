using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Music;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.FarCall;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server._WG.ShipPa;
using Content.Server._WG.Speech;
using Content.Server._WG.Warcry;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Rooms;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Damage;
using Content.Shared.Bed.Sleep;
using Content.Shared.Flash.Components;
using Content.Shared.Ghost;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Popups;
using Content.Shared.Vehicle;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What the Shard's people notice of visitors and how word spreads: pilgrims hear, beadles see, and runners carry it between them.</summary>
public sealed partial class WGCathedralNewsSystem : EntitySystem
{
    /// <summary>Seconds between two looks at every visitor, and how much of somebody a cloak may let through and still hide them.</summary>
    private const float Every = 0.5f, Cloaked = 0.5f;

    /// <summary>How long somebody has to have been away from the world for it to be another visit.</summary>
    private static readonly TimeSpan Away = TimeSpan.FromSeconds(10);

    /// <summary>Shots of one gun this close together are heard as one.</summary>
    private static readonly TimeSpan Burst = TimeSpan.FromSeconds(0.25);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralAlarmSystem _alarm = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralFacesSystem _faces = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralHintSystem _hints = default!;
    [Dependency] private WGCathedralHoundSystem _hounds = default!;
    [Dependency] private WGCathedralLightSystem _light = default!;
    [Dependency] private WGCallSystem _calls = default!;
    [Dependency] private WGCathedralCallerSystem _caller = default!;
    [Dependency] private WGCathedralCanonSystem _canon = default!;
    [Dependency] private WGCathedralCellSystem _cells = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralProcessionSystem _procession = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralSystem _cathedral = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGPastTheEdgeSystem _edge = default!;
    [Dependency] private WGPenitentSystem _penitents = default!;
    [Dependency] private WGPlainWordsSystem _words = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private readonly List<(EntityUid Mob, WGCathedralVisitorComponent Comp, Vector2 At)> _visitors = new();
    private readonly List<EntityUid> _drop = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobJudgeHostileEvent>(OnJudge);
        SubscribeLocalEvent<MobGunHeardEvent>(OnShot);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGCathedralFeastEvent>(OnFeast);
        SubscribeLocalEvent<WGWatcherComponent, DamageChangedEvent>(OnHurt);
        SubscribeLocalEvent<WGCathedralVisitorComponent, EmoteEvent>(OnEmote);
        SubscribeLocalEvent<WGCathedralVisitorComponent, DamageChangedEvent>(OnVisitorHurt);
        SubscribeLocalEvent<WGRunnerComponent, MobStateChangedEvent>(OnRunnerDown);
        SubscribeLocalEvent<WGRunnerComponent, PullStartedMessage>(OnRunnerHeld);
        InitializeHiding();
        InitializeGiven();
        InitializeViolence();
        SubscribeLocalEvent<MobStateChangedEvent>(OnFell);
        SubscribeLocalEvent<UseInHandEvent>(OnUsed);
        SubscribeLocalEvent<WGFarCalledEvent>(OnFarCalled);
        SubscribeLocalEvent<WGSaidAloudEvent>(OnSaidAloud);
        SubscribeLocalEvent<WGWarcryRaisedEvent>(OnCried);
        SubscribeLocalEvent<WGShipHornEvent>(OnShipHorn);
        SubscribeLocalEvent<WGVehicleHornEvent>(OnVehicleHorn);
        SubscribeLocalEvent<HonkActionEvent>(OnHonked);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        Run(now, frameTime);
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, TimeSpan.FromSeconds(Every));
        Gather(now);
        if (_visitors.Count == 0 || !_world.TryGetGround(out var ground))
        {
            // There is nobody left to mind.
            var watchers = EntityQueryEnumerator<WGWatcherComponent>();
            while (watchers.MoveNext(out var uid, out var watcher))
            {
                Forget(watcher);
                Hush(uid, false);
            }

            return;
        }

        Notice(ground.Value, now);
        Find(ground.Value);
        Haul();
        Challenge(now);
        Greet(now);
        Soothe(ground.Value, now);
    }

    /// <summary>Everyone on the ground who isn't of the Choir, dead or a ghost, and what each of them is doing.</summary>
    private void Gather(TimeSpan now)
    {
        _visitors.Clear();
        _crewed.Clear();
        (_inside, _before) = (_before, _inside);
        _inside.Clear();
        foreach (var (_, mob, outside) in _world.Present())
        {
            var xform = Transform(mob);
            if (TryComp<WGPlaceKeptComponent>(mob, out var place))
            {
                if (now - place.Last > Away)
                    place.Came = now;
                place.Last = now;
            }

            if (outside != mob)
            {
                _inside[mob] = outside;
                // One with somebody of the Choir in it is theirs, whoever else is.
                if (_mobs.IsAlive(mob))
                    _crewed[outside] = _crewed.GetValueOrDefault(outside, true) && !_world.Belongs(mob);
                continue;
            }

            if (!TryComp<WGCathedralLayerComponent>(xform.MapUid, out var layer) || !layer.Ground || HasComp<GhostComponent>(mob) || !_mobs.IsAlive(mob)
                || _world.Belongs(mob))
            {
                RemComp<WGCathedralVisitorComponent>(mob);
                continue;
            }

            // Somebody may be behind a gun by now that has shot here by itself.
            if (!TryComp<WGCathedralVisitorComponent>(mob, out var visitor) || visitor.Mute)
            {
                visitor = EnsureComp<WGCathedralVisitorComponent>(mob);
                visitor.Mute = false;
                (visitor.Kept, visitor.Own) = PlaceKept(mob);
                (visitor.Came, visitor.Called) = (place?.Came ?? now, now);
                // Whoever has got out of a vehicle since the last look is known as well as it is.
                if (_before.TryGetValue(mob, out var left))
                    PassOn(left, mob);
            }

            var at = _transform.GetWorldPosition(xform);
            visitor.Conduct = Look(mob, at - layer.Centre, layer, now);
            Hide((mob, visitor), at);
            visitor.Worst = 0f;
            visitor.Least = _faces.Least(mob, at);
            visitor.Hymn = _procession.Covers(mob);
            visitor.Quiet = visitor.Hymn || _quiet.IsPlain(mob);
            visitor.Behind = _cells.IsBehind(mob);
            visitor.Spared = visitor.Hymn && _procession.Spares(mob);
            Unname((mob, visitor), HasComp<WGNamelessComponent>(mob));
            visitor.Cap = AtMost((mob, visitor));
            _visitors.Add((mob, visitor, at));
        }

        foreach (var (vehicle, strange) in _crewed)
        {
            if (strange)
                Mind(vehicle, now);
        }

        MindGuns(now);

        // Whoever flew away, or has nobody in them any more, isn't there to be minded.
        var known = EntityQueryEnumerator<WGCathedralVisitorComponent>();
        while (known.MoveNext(out var uid, out _))
        {
            if (!_visitors.Exists(one => one.Mob == uid))
                RemCompDeferred<WGCathedralVisitorComponent>(uid);
        }
    }

    /// <summary>One look: everybody near enough to notice a visitor makes a little more or less of them.</summary>
    private void Notice(Entity<WGCathedralLandComponent> ground, TimeSpan now)
    {
        var open = WGCathedralBreath.Open(WGCathedralBreath.At(now));
        var into = _stroke.Into;
        var held = into != null;
        var breath = WGCathedralBreath.Count(now);
        var late = into >= WGCathedralBreath.Free;
        // In the last look of a stroke they make up their minds about whoever has stood through it.
        var over = into >= WGCathedralBreath.Lasts - Every;
        var fades = WGSuspicion.Fades * (_feasts.On?.Fades ?? 1f);
        var (sight, lightSeen) = (_feasts.On?.Sight ?? 1f, _feasts.On?.LightSeen ?? 0f);
        var watchers = EntityQueryEnumerator<WGWatcherComponent, TransformComponent>();
        while (watchers.MoveNext(out var uid, out var watcher, out var xform))
        {
            if (xform.MapUid != ground.Owner || !_mobs.IsAlive(uid) || HasComp<WGFollowsHerComponent>(uid) || HasComp<WGListeningComponent>(uid) || IsShaken(uid))
                continue;

            Forget(watcher);
            // Behind a gate, or with somebody of its own, a hound makes nothing of anybody.
            var hound = CompOrNull<WGHoundComponent>(uid);
            if (hound?.Mood is WGHoundMood.Pen or WGHoundMood.With)
                continue;

            var woken = !watcher.Beadle && _procession.Woken(uid);
            var here = _transform.GetWorldPosition(xform);
            var pilgrim = CompOrNull<WGPilgrimComponent>(uid);
            var eyes = (watcher.Beadle || _alarm.Rung || pilgrim?.EyesOpen == true) && !HasComp<FlashedComponent>(uid);
            foreach (var (mob, visitor, at) in _visitors)
            {
                var distance = (at - here).Length();
                var value = 0f;
                var known = watcher.Known.Count > 0 && watcher.Known.TryGetValue(mob, out value);
                var knew = value;
                if (distance > Math.Max(WGSuspicion.StrokeReach, lightSeen) && !known)
                    continue;

                var rate = 0f;
                var noticed = false;
                var (reach, loud) = WGSuspicion.Heard(visitor.Conduct);
                if (loud > 0f && distance <= reach && Hears(uid, mob, distance, reach))
                {
                    rate += loud;
                    noticed = true;
                }

                var sees = WGSuspicion.Reach(watcher.Beadle, open) * sight;
                if ((visitor.Conduct & WGConduct.Lit) != 0)
                    sees = Math.Max(sees, lightSeen);
                if (_light.ShowsOwn(mob))
                    sees = Math.Max(sees, WGSuspicion.OwnLight);
                if (hound == null && visitor is { Hides: { } hides, Found: false })
                    sees = Math.Min(sees, hides);

                if (eyes && distance <= sees && Sees(uid, mob, distance + 0.5f))
                {
                    // What is both seen and heard counts as the worse of the two.
                    var seen = WGSuspicion.Seen(visitor.Conduct, distance, watcher.Beadle && hound == null);
                    rate = noticed ? Math.Max(rate, seen) : seen;
                    noticed = true;
                    if ((visitor.Conduct & (WGConduct.Robed | WGConduct.Animal)) == 0 && (_alarm.Rung || watcher.Beadle && _garrison.WasTold(uid, at)))
                        value = Math.Max(value, WGSuspicion.Told);
                }

                // One who has asked waits for the answer, whatever is in the other's hands.
                if (rate > 0f && (visitor.Conduct & WGConduct.Runs) == 0 && watcher.Beadle && _garrison.Waits(uid, mob))
                    rate = 0f;

                // One who is awake looks at whoever walks with the hymn, and thinks nothing of it.
                if (woken && visitor.Spared)
                    rate = Math.Min(rate, 0f);

                value = WGSuspicion.After(value, noticed ? rate : -fades, Every);
                if (known && over && StoodStill(visitor, breath, now) && distance <= WGSuspicion.StrokeReach)
                    value = Math.Max(0f, value + WGSuspicion.StoodStill);
                if (noticed && eyes)
                    value = Math.Max(value, visitor.Least);
                if (now < visitor.Vouched && value < WGSuspicion.Hunted)
                    value = 0f;
                // Whoever sits in the seat that is kept for them belongs there, and so does whoever is in a cell.
                if ((visitor.Conduct & WGConduct.Armed) == 0 && (visitor.Behind || _pews.Sits(mob)))
                    value = 0f;

                // Nobody touches anybody who is asleep. Those who know them wait until they are up, and forget nothing meanwhile.
                if (HasComp<SleepingComponent>(mob))
                    value = knew >= WGSuspicion.Hunted ? knew : 0f;

                if (late && !visitor.Quiet && visitor.Stroke != breath && (visitor.Conduct & (WGConduct.Walks | WGConduct.Runs)) != 0 && distance <= WGSuspicion.StrokeReach)
                {
                    value = Math.Min(WGSuspicion.Most, value + WGSuspicion.OnTheStroke);
                    // They know then that the others have stopped, too.
                    if (_hints.Tell(mob, WGCathedralHint.Moved))
                        _hints.Learn(mob, WGCathedralHint.Stroke);
                }

                value = Math.Min(value, visitor.Cap);
                if (noticed && knew < WGSuspicion.Stranger && value >= WGSuspicion.Stranger && (visitor.Conduct & WGConduct.Robed) != 0)
                    Undone(mob, visitor.Conduct);
                if (noticed && watcher.Beadle && hound == null && !held && value is >= SaysSlow and < WGSuspicion.Stranger
                    && (visitor.Conduct & (WGConduct.Runs | WGConduct.Armed)) == WGConduct.Runs)
                    Hurry(uid, visitor, now);
                Set((uid, watcher), (mob, visitor), value, now, noticed);
                if (noticed && visitor.Hides != null && value >= WGSuspicion.Hunted)
                    visitor.Found = true;
            }

            if (pilgrim is { Quiet: true } && watcher.Known.Values.All(value => value < WGSuspicion.Settled))
                Hush((uid, pilgrim), false);
        }

        foreach (var (mob, visitor, _) in _visitors)
        {
            if (late && (visitor.Conduct & (WGConduct.Walks | WGConduct.Runs)) != 0)
            {
                if (visitor.Stroke != breath && !visitor.Quiet)
                    Tell(mob, WGSuspicion.OnTheStroke, WGSuspicion.StrokeReach);
                visitor.Stroke = breath;
            }

            if (visitor.Worst < WGSuspicion.Hunted || visitor.Told)
                continue;

            visitor.Told = true;
            _world.Show(mob, Loc.GetString("wg-cathedral-news-hunted"), PopupType.MediumCaution);
        }
    }

    /// <summary>Whether a visitor has been there since the stroke began, and has neither moved nor spoken.</summary>
    private bool StoodStill(WGCathedralVisitorComponent visitor, long stroke, TimeSpan now)
    {
        return visitor.Stroke != stroke && (visitor.Conduct & (WGConduct.Walks | WGConduct.Runs)) == 0
               && (now - visitor.Came).TotalSeconds > _stroke.Into;
    }

    /// <summary>Tells somebody in a robe what gave them away.</summary>
    private void Undone(EntityUid mob, WGConduct conduct)
    {
        if ((conduct & WGConduct.Armed) != 0)
            _hints.Tell(mob, WGCathedralHint.Armed);
        else if ((conduct & WGConduct.Runs) != 0)
            _hints.Tell(mob, WGCathedralHint.Ran);
    }

    /// <summary>Drops visitors who have gone, or died, or joined the Choir.</summary>
    private void Forget(WGWatcherComponent watcher)
    {
        if (watcher.Known.Count == 0)
            return;

        _drop.Clear();
        foreach (var known in watcher.Known.Keys)
        {
            if (!HasComp<WGCathedralVisitorComponent>(known))
                _drop.Add(known);
        }

        foreach (var gone in _drop)
        {
            watcher.Known.Remove(gone);
            watcher.Pointed.Remove(gone);
        }
    }

    /// <summary>Whether somebody of the Shard has a visitor in sight. A cloak hides them, but not from a hound: its <c>stealthThreshold</c> is 0.</summary>
    public bool Sees(EntityUid watcher, EntityUid visitor, float range) => _senses.SeesVisitor(watcher, visitor, range, Cloaked);

    /// <summary>Whether a sound gets to somebody: through a wall only half as far.</summary>
    public bool Hears(EntityUid watcher, EntityUid source, float distance, float reach)
    {
        return distance <= reach * 0.5f || distance <= reach && _senses.CanSeeEntity(watcher, source, reach + 1f);
    }

    /// <summary>Has one of the Shard's people stop humming, or take it up again. Whether they did.</summary>
    private bool Hush(Entity<WGPilgrimComponent?> pilgrim, bool quiet)
    {
        if (!Resolve(pilgrim, ref pilgrim.Comp, false) || pilgrim.Comp.Quiet == quiet)
            return false;

        pilgrim.Comp.Quiet = quiet;
        Dirty(pilgrim);
        return true;
    }

    /// <summary>Puts a watcher's number for a visitor, and has it do whatever comes of that.</summary>
    private void Set(Entity<WGWatcherComponent> watcher, Entity<WGCathedralVisitorComponent> visitor, float value, TimeSpan now, bool noticed = true)
    {
        if (value <= 0f)
        {
            watcher.Comp.Known.Remove(visitor);
            watcher.Comp.Pointed.Remove(visitor);
            return;
        }

        // They stop humming before they open their eyes, in the middle of it.
        var hushed = value >= WGSuspicion.Hushes && Hush(watcher.Owner, true);
        watcher.Comp.Known[visitor] = value;
        visitor.Comp.Worst = Math.Max(visitor.Comp.Worst, value);
        if (watcher.Comp.Beadle)
        {
            // What makes their blows count: a crew hurts nobody it has nothing against.
            if (value >= WGSuspicion.Hunted)
                _crew.Grudge(watcher, visitor);

            if (TryComp<WGHoundComponent>(watcher, out var hound))
                _hounds.Notices((watcher, hound), visitor, value);
            else
                _garrison.Notices(watcher, visitor, value, noticed);
            return;
        }

        if (!TryComp<WGTimetableWalkerComponent>(watcher, out var walker))
            return;

        // On the stroke it was their feet, and once they are hunted they are told that.
        if (value is >= WGSuspicion.Stranger and < WGSuspicion.Hunted && !walker.Lost && noticed && !_stroke.Held)
            _hints.Tell(visitor, WGCathedralHint.Heard);

        // On the stroke, and when they are told to be quiet, nobody hums in the first place.
        if (hushed && !walker.Lost && !_stroke.Held && _feasts.On?.Mute != true)
            _edge.BreaksOff(watcher);

        if (value >= WGSuspicion.Stranger)
            _table.Lose((watcher, walker));
        else if (value >= WGSuspicion.Settled && walker.Lost)
            _table.Trouble((watcher, walker));

        if (walker.Lost && value >= WGSuspicion.Settled && !HasComp<WGRunnerComponent>(watcher))
            Face(watcher, visitor);

        if (value >= WGSuspicion.Hunted && watcher.Comp.Pointed.Add(visitor))
            Point(watcher, visitor, now);
    }

    /// <summary>Raises the suspicion of everybody who hears something loud. Walls can halve its reach. Whether there was anybody.</summary>
    public bool Heard(EntityUid mob, float amount, float reach, bool walls = true)
    {
        // A laser names the gun and not whoever holds it, and somebody in a vehicle is on another map.
        mob = _world.Outside(_numob.Attacker(mob));
        // An animal can make what noise it likes, as long as nothing comes to harm.
        if (!TryComp<WGCathedralVisitorComponent>(mob, out var visitor) || amount is > 0f and < WGSuspicion.Broke && (visitor.Conduct & WGConduct.Animal) != 0)
            return false;

        if (amount > 0f)
            Tell(mob, amount, reach);

        var anybody = false;
        var now = _timing.CurTime;
        var most = amount < WGSuspicion.Broke ? AtMost((mob, visitor)) : WGSuspicion.Most;
        var map = Transform(mob).MapUid;
        var at = _transform.GetWorldPosition(mob);
        var watchers = EntityQueryEnumerator<WGWatcherComponent, TransformComponent>();
        while (watchers.MoveNext(out var uid, out var watcher, out var xform))
        {
            // Over a tune they hear a gun, and nothing less.
            if (xform.MapUid != map || !_mobs.IsAlive(uid) || amount < WGSuspicion.Shot && HasComp<WGListeningComponent>(uid) || IsShaken(uid))
                continue;

            var distance = (_transform.GetWorldPosition(xform) - at).Length();
            if (distance > reach || walls && !Hears(uid, mob, distance, reach))
                continue;

            if (amount >= WGSuspicion.Shot)
                RemComp<WGListeningComponent>(uid);

            var value = watcher.Known.GetValueOrDefault(mob);
            Set((uid, watcher), (mob, visitor), Math.Clamp(value + amount, 0f, most), now);
            anybody = true;
        }

        return anybody;
    }

    private void Tell(EntityUid mob, float amount, float reach)
    {
        var heard = new WGCathedralHeardEvent(mob, amount, reach);
        RaiseLocalEvent(ref heard);
    }

    /// <summary>The most that is made of a visitor short of violence. A penitent and a nameless one are never hunted while they hold no weapon and don't run.</summary>
    private float AtMost(Entity<WGCathedralVisitorComponent> visitor)
    {
        if ((visitor.Comp.Conduct & (WGConduct.Armed | WGConduct.Runs)) != 0)
            return WGSuspicion.Most;

        return visitor.Comp.Nameless && HasComp<WGNamelessComponent>(visitor) ? WGSuspicion.NamelessMost : _penitents.OnTheWay(visitor) ? WGSuspicion.PenitentMost : WGSuspicion.Most;
    }

    /// <summary>Adds to what one watcher makes of a visitor, and has it do whatever comes of that.</summary>
    public void Raise(EntityUid watcher, Entity<WGCathedralVisitorComponent> visitor, float amount)
    {
        if (TryComp<WGWatcherComponent>(watcher, out var comp))
            Set((watcher, comp), visitor, Math.Clamp(comp.Known.GetValueOrDefault(visitor) + amount, 0f, AtMost(visitor)), _timing.CurTime);
    }

    /// <summary>Puts what one watcher makes of a visitor, and nothing more.</summary>
    public void Put(EntityUid watcher, EntityUid visitor, float value)
    {
        if (!TryComp<WGWatcherComponent>(watcher, out var comp))
            return;

        if (value <= 0f)
            comp.Known.Remove(visitor);
        else
            comp.Known[visitor] = value;
    }

    /// <summary>One of the Shard's people speaks for a visitor: for a while nobody wonders about them, and if it was running to tell, it stops.</summary>
    public void Vouch(EntityUid pilgrim, EntityUid mob, TimeSpan until)
    {
        if (!TryComp<WGCathedralVisitorComponent>(mob, out var visitor))
            return;

        visitor.Vouched = until;
        Put(pilgrim, mob, 0f);
        if (TryComp<WGRunnerComponent>(pilgrim, out var runner))
            RemCompDeferred(pilgrim, runner);
    }

    /// <summary>Has everybody forget whatever they were only wondering about. Whoever is hunted already stays so.</summary>
    public void Forgive()
    {
        var watchers = EntityQueryEnumerator<WGWatcherComponent>();
        while (watchers.MoveNext(out _, out var watcher))
        {
            foreach (var (visitor, value) in watcher.Known.ToArray())
            {
                if (value < WGSuspicion.Hunted)
                    watcher.Known.Remove(visitor);
            }
        }
    }

    /// <summary>Whether a watcher still has its mind on anybody.</summary>
    public bool Minds(EntityUid watcher)
    {
        return TryComp<WGWatcherComponent>(watcher, out var comp) && comp.Known.Values.Any(value => value >= WGSuspicion.Settled);
    }

    /// <summary>What a watcher makes of a visitor now.</summary>
    public float Suspicion(EntityUid watcher, EntityUid visitor)
    {
        return CompOrNull<WGWatcherComponent>(watcher)?.Known.GetValueOrDefault(visitor) ?? 0f;
    }

    private void OnShot(ref MobGunHeardEvent args)
    {
        var user = _world.Outside(args.User);
        if (IsGun(user))
        {
            _guns.Add(user);
            Mute(user, _timing.CurTime);
        }

        if (!TryComp<WGCathedralVisitorComponent>(user, out var visitor))
            return;

        // A burst is heard once, and counts for as many shots as there were.
        visitor.Shots++;
        var now = _timing.CurTime;
        if (now < visitor.HeardShots)
            return;

        visitor.HeardShots = now + Burst;
        Heard(user, WGSuspicion.Shot, args.Quiet ? WGSuspicion.QuietShotReach : WGSuspicion.ShotReach, walls: false);
        _garrison.Noise(user, visitor.Shots, args.Quiet);
        visitor.Shots = 0;
    }

    private void OnHurt(Entity<WGWatcherComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || !_blows.TryWho(ent, args.Origin, out var by))
            return;

        var who = _world.Outside(by);
        if (HasComp<WGCathedralVisitorComponent>(who))
        {
            if (RemComp<WGShakenComponent>(ent))
                _table.Pose(ent, false);
            _stroke.Break(ent);
            Heard(by, WGSuspicion.Shot, WGSuspicion.BlowReach);
            // Nobody strikes out of the truce and is safe in it.
            _procession.Disturb(_transform.GetMapCoordinates(who), WGCathedralProcessionSystem.Truce);
        }
        else if (_world.IsChoir(by) && HasComp<ActorComponent>(by))
            Stare(ent, by);
    }

    /// <summary>Nobody hurts another visitor without their name.</summary>
    private void OnVisitorHurt(Entity<WGCathedralVisitorComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && _numob.TryAttacker(ent, args.Origin, out var by))
            RemComp<WGNamelessComponent>(by);
    }

    /// <summary>On the Shard nobody of its own fights whom they have no reason to, and on the stroke nobody fights.</summary>
    private void OnJudge(ref MobJudgeHostileEvent args)
    {
        if (!TryComp<WGWatcherComponent>(args.Mob, out var watcher))
            return;

        if (!TryComp<WGCathedralVisitorComponent>(args.Target, out var visitor))
        {
            // One of the Choir or a returned player; or a visitor with nobody in their body now, or an empty vehicle, who do no harm.
            if (_world.Belongs(args.Target) || HasComp<WGWatcherComponent>(args.Target) || HasComp<VehicleInteriorComponent>(args.Target)
                || HasComp<WGPlaceKeptComponent>(args.Target) && _world.OnWorld(Transform(args.Target).MapUid))
                args.Rule(MobVerdict.Ignore);
            return;
        }

        // They don't finish off somebody who is down.
        var value = watcher.Known.GetValueOrDefault(args.Target);
        if (value < WGSuspicion.Stranger || _cells.IsDown(args.Target) || HasComp<SleepingComponent>(args.Target))
            args.Rule(MobVerdict.Ignore);
        else if (visitor.Spared && (visitor.Conduct & WGConduct.Armed) == 0)
            args.Rule(MobVerdict.Hold);
        else if (value < WGSuspicion.Hunted || _stroke.HeldAt(args.Mob))
            args.Rule(MobVerdict.Hold);
    }
}
