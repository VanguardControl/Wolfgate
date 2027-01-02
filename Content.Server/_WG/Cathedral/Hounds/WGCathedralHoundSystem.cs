using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Hounds;

/// <summary>The Kennel's hounds: two packs of four on the timetable and more in the pens. Each has a name that stops it once.</summary>
public sealed partial class WGCathedralHoundSystem : EntitySystem
{
    /// <summary>Hounds behind each of the four gates.</summary>
    public const int EachPen = 2;

    /// <summary>Tiles from the Kennel's middle within which its beds and gates are, and at which one behind a gate looks at somebody.</summary>
    private const float Inside = 20f, Watches = 9f;

    /// <summary>Tiles within which what one of a pack knows they all know.</summary>
    private const float Together = 24f;

    private const string Issuer = "hounds";

    private static readonly EntProtoId[] Kinds = { "WGMobCathedralHound", "WGMobCathedralHound2", "WGMobCathedralHound3", "WGMobCathedralHound4" };
    private static readonly EntProtoId Cat = "WGCathedralCat", Waits = "WGCathedralHoundAwaited";
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5), Remembers = TimeSpan.FromSeconds(60);

    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGGoesAlongSystem _along = default!;
    [Dependency] private WGPlainWordsSystem _words = default!;
    [Dependency] private WGSquadSystem _squads = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private TimeSpan _next;
    private bool _held;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChapelsReadyEvent>(OnReady);
        SubscribeLocalEvent<WGCathedralChapelEvent>(OnChapel);
        SubscribeLocalEvent<WGHoundBodyEvent>(OnBody);
        SubscribeLocalEvent<MobJudgeHostileEvent>(OnJudge);
        InitializeNames();
        InitializeTurned();
    }

    /// <summary>Whether the Kennel's hounds answer to anybody: the houndmaster is at the pens.</summary>
    private bool Mastered => _chapels.Kept(WGCathedralChapelKind.Kennel);

    /// <summary>Puts hounds in the pens, names on the beds and the cat on the wall.</summary>
    private void OnReady(ref WGChapelsReadyEvent args)
    {
        var hounds = EnsureComp<WGCathedralHoundsComponent>(args.Ground);
        for (var number = 0; number < WGCathedralTimetable.Packs; number++)
        {
            hounds.Packs.Add(new WGHoundPack { Number = number });
        }

        NameThem(hounds);
        if (args.Chapels.Chapels.FirstOrDefault(chapel => chapel.Kind == WGCathedralChapelKind.Kennel) is not { } kennel)
            return;

        var middle = _transform.ToMapCoordinates(kennel.Centre).Position;
        var gates = kennel.Parts.Select(part => At(part)).ToArray();
        if (gates.Length == 0)
            return;

        var beds = new List<(Entity<WGHoundBedComponent> Bed, Vector2 At, int Pen)>();
        var all = EntityQueryEnumerator<WGHoundBedComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var bed, out var xform))
        {
            var at = _transform.GetWorldPosition(xform);
            if (xform.MapUid == args.Ground.Owner && (at - middle).Length() < Inside)
                beds.Add(((uid, bed), at, Enumerable.Range(0, gates.Length).MinBy(gate => (gates[gate] - at).LengthSquared())));
        }

        // Those on the roads have the names that are left once every hound behind a gate has its own.
        var free = new List<(WGHoundBedComponent Bed, Vector2 At)>();
        foreach (var pen in beds.GroupBy(bed => bed.Pen).OrderBy(pen => pen.Key))
        {
            var inside = 0;
            foreach (var (bed, at, number) in pen.OrderBy(bed => (gates[bed.Pen] - bed.At).LengthSquared()))
            {
                if (inside++ >= EachPen)
                {
                    free.Add((bed.Comp, at));
                    continue;
                }

                _chores.Add(args.Ground, ground => Pen(ground, hounds, bed, at, number));
            }
        }

        _chores.Add(args.Ground, ground =>
        {
            for (var i = 0; i < free.Count; i++)
            {
                free[i].Bed.Name = hounds.Names.Count > i ? hounds.Names[^(i + 1)] : string.Empty;
                // As it is sung they are all at home but one, and wait to be fetched.
                if (i > 0)
                    hounds.Waiting.Add(SpawnAttachedTo(Waits, new EntityCoordinates(ground, free[i].At)));
            }

            PutCat(ground, kennel);
        });
    }

    /// <summary>Puts a hound to its bed behind one of the gates.</summary>
    private void Pen(EntityUid ground, WGCathedralHoundsComponent hounds, WGHoundBedComponent bed, Vector2 at, int pen)
    {
        var hound = Make(hounds, new EntityCoordinates(ground, at));
        (hound.Comp.Mood, hound.Comp.Pen) = (WGHoundMood.Pen, pen);
        bed.Name = hound.Comp.Name;
        Still(hound, true);
    }

    /// <summary>The middle of a gate.</summary>
    private Vector2 At(WGChapelPart part)
    {
        return part.Pieces.Aggregate(Vector2.Zero, (sum, piece) => sum + _transform.ToMapCoordinates(piece.At).Position) / Math.Max(1, part.Pieces.Count);
    }

    private Vector2 At(EntityUid uid) => _transform.GetWorldPosition(uid);

    /// <summary>One more hound, with the next name.</summary>
    private Entity<WGHoundComponent> Make(WGCathedralHoundsComponent hounds, EntityCoordinates at)
    {
        var uid = SpawnAttachedTo(_random.Pick(Kinds), at);
        _meta.SetEntityName(uid, Loc.GetString("wg-cathedral-hound"));
        var hound = EnsureComp<WGHoundComponent>(uid);
        if (hounds.Taken.Count > 0)
        {
            (hound.Name, hound.Taken) = (hounds.Taken[0], true);
            hounds.Taken.RemoveAt(0);
        }
        else if (hounds.Names.Count > 0)
        {
            hound.Name = hounds.Names[^1];
            hounds.Names.RemoveAt(hounds.Names.Count - 1);
        }

        return (uid, hound);
    }

    private void OnBody(ref WGHoundBodyEvent args)
    {
        if (!TryComp<WGCathedralHoundsComponent>(args.Ground, out var hounds))
            return;

        var hound = Make(hounds, args.At);
        hound.Comp.Pack = args.Pack;
        args.Body = hound;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, LookEvery);
        if (_stroke.Held != _held && (_held = _stroke.Held))
            MoveCats();

        if (!_table.TryGetTable(out var found) || !TryComp<WGCathedralHoundsComponent>(found, out var hounds) || !TryComp<WGCathedralLayerComponent>(found, out var layer))
            return;

        var ground = found.Value;
        if (!hounds.LetOut)
        {
            hounds.LetOut = true;
            foreach (var pack in hounds.Packs)
            {
                _table.LetOut(ground, pack.Number);
            }
        }

        Bleed(ground, hounds, now);
        MakeUp(ground, now);
        var all = EntityQueryEnumerator<WGHoundComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var hound, out var xform))
        {
            if (xform.MapUid == ground.Owner && _mobs.IsAlive(uid))
                Step((uid, hound), now);
        }

        foreach (var pack in hounds.Packs)
        {
            Follow(ground, layer, hounds, pack, now);
            Call(ground, pack, now);
        }
    }

    /// <summary>What one hound does now.</summary>
    private void Step(Entity<WGHoundComponent> ent, TimeSpan now)
    {
        var hound = ent.Comp;
        if (hound.Hears is { } caller)
        {
            if (now < hound.Sits && !TerminatingOrDeleted(caller))
            {
                Face(ent, caller);
                Busy(ent);
                return;
            }

            hound.Hears = null;
            _news.Put(ent, caller, 0f);
        }

        switch (hound.Mood)
        {
            case WGHoundMood.Pen:
                if (Beside(ent, Watches) is { } passes)
                    Face(ent, passes);
                return;

            case WGHoundMood.With:
                Accompany(ent, now);
                return;
        }

        var (worst, value) = Worst(ent);
        if (worst is { } who && value < WGSuspicion.Hunted && value >= (hound.Stares ? WGSuspicion.Settled : WGSuspicion.Stranger))
        {
            // They stand and look, all of them, and that is all they do. Whoever stands still for them is soon nothing to them.
            Busy(ent);
            Still(ent, true);
            Face(ent, who);
            return;
        }

        Still(ent, false);
        if (worst != null && value >= WGSuspicion.Hunted || Fights(ent))
            Busy(ent);
    }

    /// <summary>Whether one has somebody to fight. One that hasn't woken yet has no senses, and those count as in contact.</summary>
    private bool Fights(EntityUid hound)
    {
        return HasComp<MobSensesComponent>(hound) && _senses.InContact(hound);
    }

    /// <summary>Whoever a hound makes most of.</summary>
    private (EntityUid? Who, float Value) Worst(EntityUid hound)
    {
        (EntityUid?, float) worst = (null, 0f);
        if (!TryComp<WGWatcherComponent>(hound, out var watcher))
            return worst;

        foreach (var (who, value) in watcher.Known)
        {
            if (value > worst.Item2 && !TerminatingOrDeleted(who) && !Spares(hound, who))
                worst = (who, value);
        }

        return worst;
    }

    /// <summary>One of them makes this much of a visitor. As long as they have a master, what one knows the pack knows.</summary>
    public void Notices(Entity<WGHoundComponent> hound, EntityUid visitor, float value)
    {
        if (value < WGSuspicion.Stranger || hound.Comp.Mood is WGHoundMood.Pen or WGHoundMood.With || Spares(hound, visitor))
            return;

        // Somebody it has sat down for has struck it, or runs at it with a blade.
        if (value >= WGSuspicion.Hunted)
            hound.Comp.Hears = null;

        var now = _timing.CurTime;
        Know(hound, visitor, value, now);
        if (hound.Comp.Pack < 0 || !Mastered)
            return;

        var map = Transform(hound).MapUid;
        var at = At(hound);
        var pack = EntityQueryEnumerator<WGHoundComponent, TransformComponent>();
        while (pack.MoveNext(out var uid, out var other, out var xform))
        {
            if (uid == hound.Owner || other.Pack != hound.Comp.Pack || other.Mood != WGHoundMood.Line || xform.MapUid != map || !_mobs.IsAlive(uid)
                || (At(uid) - at).Length() > Together || _news.Suspicion(uid, visitor) >= value)
                continue;

            _news.Put(uid, visitor, value);
            Know((uid, other), visitor, value, now);
        }
    }

    private void Know(Entity<WGHoundComponent> hound, EntityUid visitor, float value, TimeSpan now)
    {
        Busy(hound);
        if (value < WGSuspicion.Hunted || hound.Comp.Hears != null)
            return;

        _aggro.Grudge(hound, visitor, now + Remembers);
        _senses.Report(hound, visitor, Transform(visitor).Coordinates, now, now + Remembers, alert: true);
    }

    /// <summary>Has one leave its line, and stay out of it for a while.</summary>
    private void Busy(EntityUid hound)
    {
        if (TryComp<WGTimetableWalkerComponent>(hound, out var walker))
            _table.Lose((hound, walker));
    }

    /// <summary>Has one stand where it is, or do as it likes again.</summary>
    private void Still(Entity<WGHoundComponent> hound, bool still)
    {
        if (hound.Comp.Stares == still)
            return;

        hound.Comp.Stares = still;
        if (!TryComp<HTNComponent>(hound, out var htn))
            return;

        _htn.SetHTNEnabled((hound, htn), !still);
        if (!still && CompOrNull<WGTimetableWalkerComponent>(hound)?.Lost != false)
            _npc.WakeNPC(hound, htn);
    }

    private void Face(EntityUid hound, EntityUid at)
    {
        if (!_stroke.HeldAt(hound))
            _face.TryFaceCoordinates(hound, At(at));
    }

    /// <summary>The nearest visitor whom a hound can see.</summary>
    private EntityUid? Beside(EntityUid hound, float range)
    {
        (EntityUid? Who, float Distance) best = (null, range);
        var map = Transform(hound).MapUid;
        var visitors = EntityQueryEnumerator<WGCathedralVisitorComponent, TransformComponent>();
        while (visitors.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != map || (At(uid) - At(hound)).Length() is var distance && distance >= best.Distance || !_senses.CanSeeEntity(hound, uid, range))
                continue;

            best = (uid, (At(uid) - At(hound)).Length());
        }

        return best.Who;
    }

    /// <summary>Whether a hound leaves somebody be, whatever they do short of hurting it.</summary>
    private bool Spares(EntityUid uid, EntityUid who)
    {
        return TryComp<WGHoundComponent>(uid, out var hound)
               && (hound.Mood is WGHoundMood.Pen or WGHoundMood.With || hound.Hears == who || _chapels.Turned(WGCathedralChapelKind.Kennel)
                   || TryComp<WGWhistledComponent>(who, out var whistled) && whistled.Beasts.Contains(uid));
    }

    private void OnJudge(ref MobJudgeHostileEvent args)
    {
        // One that goes with somebody, or is behind a gate, starts nothing with anybody: pilgrims and the crew aboard a ship included.
        if (CompOrNull<WGHoundComponent>(args.Mob)?.Mood is WGHoundMood.Pen or WGHoundMood.With
            || HasComp<WGCathedralVisitorComponent>(args.Target) && Spares(args.Mob, args.Target))
            args.Rule(MobVerdict.Ignore);
    }

    /// <summary>A gate that goes lets out whatever was behind it.</summary>
    private void OnChapel(ref WGCathedralChapelEvent args)
    {
        if (args.Chapel.Kind != WGCathedralChapelKind.Kennel)
            return;

        if (args.Part is { } gate)
        {
            var all = EntityQueryEnumerator<WGHoundComponent>();
            while (all.MoveNext(out var uid, out var hound))
            {
                if (hound.Mood == WGHoundMood.Pen && hound.Pen == gate.Index)
                    Loosen((uid, hound));
            }
        }

        if (args.From == args.Chapel.State)
            return;

        Turn(ref args);
        if (args.Chapel.State != WGChapelState.Broken || !TryComp<WGCathedralHoundsComponent>(args.Ground, out var hounds))
            return;

        // They have been fetched, all but one.
        foreach (var waits in hounds.Waiting.Skip(1))
        {
            QueueDel(waits);
        }
    }

    /// <summary>Lets one go where it likes.</summary>
    private void Loosen(Entity<WGHoundComponent> hound)
    {
        (hound.Comp.Mood, hound.Comp.Pen, hound.Comp.Of, hound.Comp.Leads) = (WGHoundMood.Loose, -1, null, false);
        _along.Leave(hound);
        _commands.Clear(hound, Issuer);
        // Out of the Kennel, whoever left it shut.
        UseDoors(hound);
        Still(hound, false);
    }

    /// <summary>Lets a hound open doors, and has it look for ways through them.</summary>
    private void UseDoors(EntityUid hound)
    {
        EnsureComp<MobDoorUseComponent>(hound);
        _npc.SetBlackboard(hound, NPCBlackboard.NavInteract, true);
    }

    /// <summary>Two spots on the wall to either side of the door, and a cat on one of them.</summary>
    private void PutCat(EntityUid ground, WGCathedralChapel kennel)
    {
        if (!TryComp<MapGridComponent>(ground, out var grid))
            return;

        var middle = _maps.LocalToTile(ground, grid, kennel.Centre);
        var spots = new List<EntityCoordinates>();
        foreach (var place in WGCathedralChapelSystem.Places(Comp<WGCathedralLandComponent>(ground), WGCathedralChapelKind.Kennel, WGCathedralPostKind.Portrait))
        {
            // The wall beside the door is the next tile out from where the portraits hang.
            var off = place.Tile - middle;
            var out_ = Math.Abs(off.X) > Math.Abs(off.Y) ? new Vector2i(Math.Sign(off.X), 0) : new Vector2i(0, Math.Sign(off.Y));
            spots.Add(_maps.GridTileToLocal(ground, grid, place.Tile + out_));
        }

        if (spots.Count == 0)
            return;

        var cat = SpawnAttachedTo(Cat, _random.Pick(spots));
        EnsureComp<WGKennelCatComponent>(cat).Spots.AddRange(spots);
    }

    /// <summary>The cat is somewhere else each time the world breathes, unless somebody has their eyes on it.</summary>
    private void MoveCats()
    {
        var cats = EntityQueryEnumerator<WGKennelCatComponent>();
        while (cats.MoveNext(out var uid, out var cat))
        {
            if (cat.Spots.Count > 1 && !_eyes.On(uid))
                _transform.SetCoordinates(uid, _random.Pick(cat.Spots));
        }
    }
}
