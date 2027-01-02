using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.Rooms;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Nave;

/// <summary>The Precentor and the fight in the nave. A hand gives only on a stroke, one a stroke: for blows while somebody looks, or for a hum.</summary>
public sealed partial class WGCathedralPrecentorSystem : EntitySystem
{
    /// <summary>Seconds of a stroke that somebody has to look at it, and between two looks to see if they do.</summary>
    private const float Looked = 2f, Asks = 0.25f;

    /// <summary>What the nave's own stroke costs whoever is caught moving in it.</summary>
    private const float CaughtDrift = 25f;

    /// <summary>Seconds into the nave's stroke before anybody is thrown, tiles a second that count as moving, and how they are thrown.</summary>
    private const float Grace = 0.75f, Moving = 0.6f, ThrownFar = 5f, ThrownHard = 9f;

    /// <summary>What a hand going counts for with the garrison, and tiles within which it is heard as something near.</summary>
    private const float HandNoise = 10f, HeardNear = 24f;

    /// <summary>Squads it calls in as the fight begins and after each of the world's strokes, and players on the Shard for each one more.</summary>
    private const int CallsFirst = 2, CallsAgain = 1, CrowdForOneMore = 25;

    /// <summary>Where those it calls come in, just inside the great doors, and where they go: to the foot of the choir. From the church's middle.</summary>
    private static readonly Vector2 Doors = new(0f, -31f), Foot = new(0f, 3f);

    /// <summary>How long the nave has to be empty for it to have both hands again.</summary>
    private static readonly TimeSpan Forgets = TimeSpan.FromMinutes(10);

    private static readonly EntProtoId Mob = "WGMobPrecentor";

    /// <summary>The key of the Reliquary, on its belt.</summary>
    private static readonly EntProtoId Key = "WGReliquaryKey";

    /// <summary>How long it takes to work the key off, tiles from which that is seen, and how much worse they think of it.</summary>
    private static readonly TimeSpan TakesKey = TimeSpan.FromSeconds(3);
    private const float SeesThief = 9f;

    /// <summary>What is left on the floor.</summary>
    private static readonly EntProtoId[] Leaves = { "WGPrecentorRobe", "WGPrecentorBaton" };

    /// <summary>And in a sleeve of it, once a round.</summary>
    private static readonly EntProtoId Hand = "WGRelicHand";

    /// <summary>What a hand of it going sounds like: the Monolith, seeing.</summary>
    private static readonly SoundSpecifier Gives = new SoundPathSpecifier("/Audio/_WG/Fragments/seeing.ogg");

    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NPCSteeringSystem _steering = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private WGRelicSystem _relics = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralAshSystem _ash = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <summary>Whoever has been thrown in this stroke already.</summary>
    private readonly HashSet<EntityUid> _caught = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNaveReadyEvent>(OnReady);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGHummedEvent>(OnHummed);
        SubscribeLocalEvent<WGPrecentorComponent, BeforeDamageChangedEvent>(OnDamage);
        SubscribeLocalEvent<WGPrecentorComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPrecentorComponent, GetVerbsEvent<InteractionVerb>>(OnVerbs);
        SubscribeLocalEvent<WGPrecentorComponent, WGTakeKeyDoAfterEvent>(OnKeyTaken);
        SubscribeLocalEvent<WGRisenComponent, MobStateChangedEvent>(OnRisenState);
        InitializeWoken();
    }

    private void OnReady(ref WGNaveReadyEvent args)
    {
        Raise(args.Nave);
    }

    /// <summary>Puts one in its place, if there is none.</summary>
    private void Raise(Entity<WGCathedralNaveComponent> nave)
    {
        if (nave.Comp.Precentor is { } standing && !TerminatingOrDeleted(standing) || nave.Comp.Post is not { } post)
            return;

        var uid = SpawnAttachedTo(Mob, post, rotation: Angle.FromDegrees(180));
        var comp = Comp<WGPrecentorComponent>(uid);
        // Whoever gave the last one its last beat; else whoever has sat here longest.
        comp.Name = nave.Comp.Successor ?? nave.Comp.Seats.Select(seat => CompOrNull<WGCathedralPewComponent>(seat)?.Sitter)
            .Where(sitter => sitter is { Kind: WGPewKind.Old }).MinBy(sitter => sitter!.Since)?.Name ?? string.Empty;
        comp.Company = _timing.CurTime;
        nave.Comp.Successor = null;
        nave.Comp.Precentor = uid;
        Sing(nave, WGChoirSides.None, false);
    }

    /// <summary>The Precentor in its nave, if there is one.</summary>
    private bool TryGet(out Entity<WGCathedralNaveComponent> nave, out Entity<WGPrecentorComponent> precentor)
    {
        nave = default;
        precentor = default;
        if (!_pews.TryGet(out var found))
            return false;

        nave = found.Value;
        if (nave.Comp.Precentor is not { } uid || !TryComp<WGPrecentorComponent>(uid, out var comp) || TerminatingOrDeleted(uid))
            return false;

        precentor = (uid, comp);
        return true;
    }

    /// <summary>Whether it fights, and isn't at its end.</summary>
    public bool Fights => TryGet(out _, out var precentor) && precentor.Comp is { Verse: not WGVerse.Conducting, Ending: false };

    /// <summary>The hymn has stopped on some ground. True if there is somebody here who will see to it.</summary>
    public bool HymnStops(EntityUid grid)
    {
        if (!TryGet(out var nave, out var precentor) || nave.Owner != grid)
            return false;

        if (precentor.Comp.Verse == WGVerse.Conducting)
            Begin(nave, precentor);
        return true;
    }

    private void OnDamage(Entity<WGPrecentorComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Cancelled || !args.Damage.AnyPositive())
            return;

        // There is nothing in it to hurt. It counts what it is owed.
        args.Cancelled = true;
        if (!TryGet(out var nave, out var precentor) || precentor.Owner != ent.Owner || ent.Comp.Ending)
            return;

        var amount = args.Damage.GetTotal().Float();
        var by = args.Origin is { } origin && !TerminatingOrDeleted(origin) ? origin : (EntityUid?) null;
        var most = ent.Comp.Strength;
        if (ent.Comp.Verse == WGVerse.Last)
        {
            ent.Comp.Robe = Math.Min(most, ent.Comp.Robe + amount);
        }
        else
        {
            // The hand on the side it came from; half each if nobody knows where that was.
            var off = by is { } from && Transform(from).MapUid == Transform(ent).MapUid
                ? _transform.GetWorldPosition(from).X - _transform.GetWorldPosition(ent).X
                : 0f;
            var left = off < 0f ? amount : off > 0f ? 0f : amount / 2f;
            if (!ent.Comp.LeftGone)
                ent.Comp.Left = Math.Min(most, ent.Comp.Left + left);
            if (!ent.Comp.RightGone)
                ent.Comp.Right = Math.Min(most, ent.Comp.Right + amount - left);
        }

        if (by is { } mob)
            _news.Heard(mob, WGSuspicion.Shot, WGSuspicion.BlowReach);
        if (ent.Comp.Verse == WGVerse.Conducting)
            Begin(nave, ent);
    }

    private void OnExamined(Entity<WGPrecentorComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Name.Length > 0)
            args.PushMarkup(Loc.GetString("wg-cathedral-precentor-name", ("name", FormattedMessage.EscapeText(ent.Comp.Name))));
        if (!ent.Comp.KeyTaken)
            args.PushMarkup(Loc.GetString("wg-cathedral-precentor-key"));
        if (ent.Comp.Verse != WGVerse.Conducting)
            args.PushMarkup(Loc.GetString("wg-cathedral-precentor-hands", ("hands", (ent.Comp.LeftGone ? 0 : 1) + (ent.Comp.RightGone ? 0 : 1))));
        if (HasComp<WGNaveVisitorComponent>(args.Examiner) && !ent.Comp.Ending)
            args.PushMarkup(Loc.GetString(ent.Comp.Verse == WGVerse.Last ? "wg-cathedral-precentor-hum-last" : "wg-cathedral-precentor-hum"));
    }

    private void OnVerbs(Entity<WGPrecentorComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.KeyTaken || args.Hands == null)
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-cathedral-precentor-take-key"),
            Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TakesKey, new WGTakeKeyDoAfterEvent(), ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                // Its hands go on beating time meanwhile.
                Hidden = true,
            }),
        });
    }

    /// <summary>On the stroke nobody sees it, since nobody has moved. At any other time those near do.</summary>
    private void OnKeyTaken(Entity<WGPrecentorComponent> ent, ref WGTakeKeyDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.KeyTaken)
            return;

        args.Handled = true;
        ent.Comp.KeyTaken = true;
        _hands.PickupOrDrop(args.User, SpawnAtPosition(Key, Transform(args.User).Coordinates));
        var seen = !_stroke.HeldAt(ent) && _news.Heard(args.User, WGSuspicion.Broke, SeesThief);
        _popup.PopupEntity(Loc.GetString(seen ? "wg-cathedral-precentor-key-seen" : "wg-cathedral-precentor-key-taken"), args.User, args.User, PopupType.Medium);
    }

    /// <summary>Somebody has struck it, or its song has stopped: it has them begin again, and some of them stand up for it.</summary>
    private void Begin(Entity<WGCathedralNaveComponent> nave, Entity<WGPrecentorComponent> precentor)
    {
        SetVerse(precentor, WGVerse.First);
        _table.Say(precentor, Loc.GetString("wg-cathedral-precentor-again"));
        Rouse(nave, AtOnce(nave));
        CallIn(nave, precentor, CallsFirst);
    }

    /// <summary>Has squads of beadles come up the nave, more of them against a crowd.</summary>
    private void CallIn(Entity<WGCathedralNaveComponent> nave, Entity<WGPrecentorComponent> precentor, int squads)
    {
        if (!TryComp<WGCathedralLayerComponent>(nave, out var layer))
            return;

        var called = _garrison.Call(layer.Centre + Foot, layer.Centre + Doors, squads + _world.Crowd() / CrowdForOneMore);
        if (called > 0)
            _table.Say(precentor, Loc.GetString("wg-cathedral-precentor-calls"));
        Log.Debug($"The Precentor calls in {called} squads.");
    }

    private void SetVerse(Entity<WGPrecentorComponent> precentor, WGVerse verse)
    {
        precentor.Comp.Verse = verse;
        Dirty(precentor);
        Log.Info($"The Precentor is at {verse}.");
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        WalkBack(now);
        if (!TryGet(out var nave, out var precentor) || !TryComp<WGCathedralLayerComponent>(nave, out var layer))
            return;

        // By the clock, as with the chapels' parts: it is the one who gives the stroke, whoever rings for it.
        var world = WGCathedralBreath.Held(WGCathedralBreath.At(now));
        var held = world || layer.Quick && WGCathedralNave.Held(now);
        if (held && !nave.Comp.Held)
        {
            precentor.Comp.Seen = 0f;
            precentor.Comp.Gave = false;
            nave.Comp.NextLook = now;
            _caught.Clear();
            Answer(nave, precentor);
        }

        if (held)
            Hold(nave, precentor, layer, world, now);

        if (nave.Comp.Held && !held)
            LetGo(nave, precentor, now);

        nave.Comp.Held = held;
        Lead(now);
        Listen(nave, precentor, now);
        Forget(nave, precentor, layer, now);
    }

    /// <summary>On the stroke: what has had enough gives, if somebody looks.</summary>
    private void Hold(Entity<WGCathedralNaveComponent> nave, Entity<WGPrecentorComponent> precentor, WGCathedralLayerComponent layer, bool world, TimeSpan now)
    {
        if (now < nave.Comp.NextLook)
            return;

        nave.Comp.NextLook = now + TimeSpan.FromSeconds(Asks);
        var comp = precentor.Comp;
        if (comp.Ending)
        {
            if (world)
                Fall(nave, precentor);
            return;
        }

        if (layer.Quick)
            Catch(precentor, layer, now);

        var robe = comp.Verse == WGVerse.Last;
        var left = !robe && !comp.LeftGone && comp.Left >= comp.Strength;
        var right = !robe && !comp.RightGone && comp.Right >= comp.Strength;
        if (comp.Gave || !(robe && comp.Robe >= comp.Strength) && !left && !right || !_eyes.On(precentor))
            return;

        comp.Seen += Asks;
        if (comp.Seen < Looked)
            return;

        comp.Gave = true;
        if (robe)
            Fall(nave, precentor);
        else
            Give(nave, precentor, left);
    }

    /// <summary>The stroke is over. What nobody looked at was never touched, and more of them stand up.</summary>
    private void LetGo(Entity<WGCathedralNaveComponent> nave, Entity<WGPrecentorComponent> precentor, TimeSpan now)
    {
        var comp = precentor.Comp;
        if (!comp.Gave && comp.Seen <= 0f)
        {
            comp.Left = comp.Left >= comp.Strength ? 0f : comp.Left;
            comp.Right = comp.Right >= comp.Strength ? 0f : comp.Right;
            comp.Robe = comp.Robe >= comp.Strength ? 0f : comp.Robe;
        }

        // Only the world's own stroke has them up: the nave's others come too close together for anyone to stand on.
        if (comp.Verse == WGVerse.Conducting || comp.Ending || WGCathedralBreath.At(now) >= 1)
            return;

        if (!comp.Gave)
            Rouse(nave, (int) MathF.Ceiling(AtOnce(nave) * 2f / 3f));
        if (!comp.Calm)
            CallIn(nave, precentor, CallsAgain);
    }

    /// <summary>A hand comes down empty, before somebody's eyes.</summary>
    private void Give(Entity<WGCathedralNaveComponent> nave, Entity<WGPrecentorComponent> precentor, bool left)
    {
        var comp = precentor.Comp;
        if (left)
            comp.LeftGone = true;
        else
            comp.RightGone = true;

        var both = comp is { LeftGone: true, RightGone: true };
        Hear(precentor);
        _popup.PopupEntity(Loc.GetString(both ? "wg-cathedral-precentor-turns" : "wg-cathedral-precentor-hand"), precentor, PopupType.LargeCaution);
        if (!both)
        {
            Sing(nave, left ? WGChoirSides.Left : WGChoirSides.Right, true);
            SendBack(left);
            SetVerse(precentor, WGVerse.Second);
            _table.Say(precentor, Loc.GetString("wg-cathedral-precentor-again"));
            return;
        }

        // The nave is as it was, those who fell in it among them.
        Sing(nave, WGChoirSides.Both, false);
        SeatAll(nave);
        SetVerse(precentor, WGVerse.Last);
        _table.Say(precentor, Loc.GetString("wg-cathedral-precentor-beginning"));
        Rouse(nave, AtOnce(nave));
    }

    /// <summary>The robe falls, and there was nobody in it.</summary>
    private void Fall(Entity<WGCathedralNaveComponent> nave, Entity<WGPrecentorComponent> precentor)
    {
        Hear(precentor);
        _popup.PopupCoordinates(Loc.GetString("wg-cathedral-precentor-falls"), Transform(precentor).Coordinates, PopupType.Large);
        foreach (var leaves in Leaves)
        {
            SpawnAtPosition(leaves, Transform(precentor).Coordinates);
        }

        if (!precentor.Comp.KeyTaken)
            SpawnAtPosition(Key, Transform(precentor).Coordinates);
        if (!_relics.Exists(WGRelicKind.Hand))
            SpawnAtPosition(Hand, Transform(precentor).Coordinates);

        nave.Comp.Precentor = null;
        Sing(nave, WGChoirSides.Both, false);
        QueueDel(precentor);
        Log.Info("The Precentor has fallen.");
        var ev = new WGPrecentorFellEvent(nave, precentor.Comp.Ending);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>Everyone near hears it see, and the garrison hears that something is wrong, unless it was hummed to.</summary>
    private void Hear(Entity<WGPrecentorComponent> precentor)
    {
        var at = Transform(precentor).Coordinates;
        // It is stereo, and can't come from a place.
        _audio.PlayGlobal(Gives, Filter.Empty().AddInRange(_transform.ToMapCoordinates(at), HeardNear * 1.5f, entMan: EntityManager), true, AudioParams.Default.WithVolume(1f));
        _ash.Jump(at, WGAshJump.Falls, HeardNear);
        if (!precentor.Comp.Calm && !precentor.Comp.Ending)
            _garrison.Noise(_transform.GetWorldPosition(precentor), HandNoise);
    }

    /// <summary>Which sides of the choir don't sing, and whether the nave has three strokes to a breath.</summary>
    private void Sing(EntityUid ground, WGChoirSides silent, bool quick)
    {
        var layers = EntityQueryEnumerator<WGCathedralLayerComponent>();
        while (layers.MoveNext(out var uid, out var layer))
        {
            layer.Silent = silent;
            layer.Quick = quick && uid == ground;
            Dirty(uid, layer);
        }
    }

    /// <summary>In the second verse whoever moves on a stroke is thrown, unless there is a pier between.</summary>
    private void Catch(EntityUid precentor, WGCathedralLayerComponent layer, TimeSpan now)
    {
        if (WGCathedralBreath.At(now) % WGCathedralNave.Third < WGCathedralNave.Third - WGCathedralNave.Lasts + Grace)
            return;

        var from = _transform.GetWorldPosition(precentor);
        foreach (var (_, mob) in _world.Visitors())
        {
            var xform = Transform(mob);
            if (xform.MapUid != Transform(precentor).MapUid || _caught.Contains(mob) || !_mobs.IsAlive(mob) || _world.Belongs(mob)
                || !WGCathedralNave.Contains(_transform.GetWorldPosition(xform) - layer.Centre) || _pews.Sits(mob)
                || !TryComp<PhysicsComponent>(mob, out var body) || body.LinearVelocity.Length() < Moving
                || !_interaction.InRangeUnobstructed(mob, precentor, 60f, Content.Shared.Physics.CollisionGroup.Impassable))
                continue;

            _caught.Add(mob);
            var away = _transform.GetWorldPosition(xform) - from;
            _throwing.TryThrow(mob, (away == default ? -Vector2.UnitY : Vector2.Normalize(away)) * ThrownFar, ThrownHard);
            _drift.Add(mob, CaughtDrift, WGDriftFlavour.Unmooring);
            _popup.PopupEntity(Loc.GetString("wg-cathedral-precentor-thrown"), mob, mob, PopupType.LargeCaution);
        }
    }

    /// <summary>With nobody there for long enough it conducts again, with both its hands.</summary>
    private void Forget(Entity<WGCathedralNaveComponent> nave, Entity<WGPrecentorComponent> precentor, WGCathedralLayerComponent layer, TimeSpan now)
    {
        if (now < nave.Comp.NextAsk)
            return;

        nave.Comp.NextAsk = now + TimeSpan.FromSeconds(1);
        var company = precentor.Comp.Verse == WGVerse.Conducting || _world.Visitors().Any(visitor =>
            Transform(visitor.Mob).MapUid == nave.Owner && !_world.Belongs(visitor.Mob) && _mobs.IsAlive(visitor.Mob)
            && WGCathedralNave.Contains(_transform.GetWorldPosition(visitor.Mob) - layer.Centre));
        if (company)
        {
            precentor.Comp.Company = now;
            return;
        }

        if (now - precentor.Comp.Company >= Forgets)
            Whole(nave, precentor);
    }

    /// <summary>It has everything it had, and so has the nave.</summary>
    private void Whole(Entity<WGCathedralNaveComponent> nave, Entity<WGPrecentorComponent> precentor)
    {
        var comp = precentor.Comp;
        comp.LeftGone = comp.RightGone = comp.LeftSoothed = comp.RightSoothed = comp.Ending = comp.Gave = comp.Calm = false;
        comp.Left = comp.Right = comp.Robe = comp.Seen = 0f;
        nave.Comp.Successor = null;
        SeatAll(nave);
        Sing(nave, WGChoirSides.None, false);
        SetVerse(precentor, WGVerse.Conducting);
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase != WGCathedralPhase.Under || args.From == WGCathedralPhase.Tolling || !_pews.TryGet(out var nave))
            return;

        if (TryGet(out var found, out var precentor))
        {
            Whole(found, precentor);
            return;
        }

        SeatAll(nave.Value);
        Raise(nave.Value);
    }
}

/// <summary>Raised broadcast once the Precentor is gone. The hymn has stopped until there is another.</summary>
[ByRefEvent]
public readonly record struct WGPrecentorFellEvent(EntityUid Ground, bool Hummed);
