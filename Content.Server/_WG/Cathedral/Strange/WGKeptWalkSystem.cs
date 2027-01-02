using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.World;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Physics.Controllers;
using Content.Server._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Standing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>The routes visitors have walked since the last rising, those of the time before, and the one being repeated.</summary>
[RegisterComponent, Access(typeof(WGKeptWalkSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGKeptWalksComponent : Component
{
    public readonly List<WGKeptWalk> Now = new(), Before = new();

    /// <summary>The walk that each visitor is on.</summary>
    public readonly Dictionary<EntityUid, WGKeptWalk> Open = new();

    /// <summary>Bells since it rose.</summary>
    [ViewVariables]
    public int Bells;

    /// <summary>The one that is walked, how many seconds of it have gone by, and the last of its places that has been spoken for.</summary>
    public WGKeptWalk? Walk;

    [ViewVariables]
    public double Walked;

    [ViewVariables]
    public int Said;

    /// <summary>Those who walk it, and which of them have left it for good.</summary>
    [ViewVariables]
    public readonly EntityUid?[] Bodies = new EntityUid?[WGKeptWalkSystem.Walkers];

    [ViewVariables]
    public readonly bool[] Gone = new bool[WGKeptWalkSystem.Walkers];

    /// <summary>Tiles that one of them has walked into something on, which all of them go round from then on.</summary>
    public readonly HashSet<Vector2i> Shut = new();

    public TimeSpan NextNote, NextLook;
}

/// <summary>On one of those who walk somebody's way again.</summary>
[RegisterComponent, Access(typeof(WGKeptWalkSystem))]
public sealed partial class WGKeptWalkerComponent : Component
{
    /// <summary>Something has happened to them: they walk no further.</summary>
    [ViewVariables]
    public bool Shaken;

    [ViewVariables]
    public TimeSpan? Astray;

    public float? SleepRange;
    public bool Moving;

    /// <summary>The tiles by which they are going round something, the last of them first, and the one they are going to.</summary>
    public readonly List<Vector2i> Path = new();
    public Vector2i To;

    /// <summary>When it is worth looking for a way again, if there was none.</summary>
    public TimeSpan NextWay;

    /// <summary>Where they were when they last got any further, and when.</summary>
    public Vector2 At;
    public TimeSpan? Since;
}

/// <summary>From the second rising, one procession repeats the walk, stops, words and death of a visitor from the time before.</summary>
public sealed partial class WGKeptWalkSystem : EntitySystem
{
    /// <summary>How many of them there are, and the bell after it rose at which they set out.</summary>
    public const int Walkers = 8, SetsOut = 3;

    /// <summary>Tiles from its place at which one of them is lost, and from a chapel at which somebody has had a hand in it.</summary>
    private const float AstrayBy = 4f, HadAHand = 22f;

    /// <summary>Seconds they stand before one lies down, lie there, and wait after. Tiles from the spot that they stand.</summary>
    private const float Gathers = 4f, Lies = 16f, Parts = 5f, Ring = 1.7f;

    /// <summary>Tiles ahead that they look where they are going, half of how wide they are, and how far aside they go for something.</summary>
    private const float Looks = 2f, Shoulder = 0.32f;
    private const int Wide = 8;

    /// <summary>The tiles about one, those straight on first.</summary>
    private static readonly Vector2i[] Beside = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(-1, 1), new(1, -1), new(-1, -1) };

    private readonly Dictionary<Vector2i, Vector2i> _came = new();
    private readonly Queue<Vector2i> _open = new();

    private static readonly TimeSpan NoteEvery = TimeSpan.FromSeconds(0.25), LookEvery = TimeSpan.FromSeconds(0.5), AstrayFor = TimeSpan.FromSeconds(12), StuckFor = TimeSpan.FromSeconds(0.6);

    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDissenterSystem _dissenters = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <summary>Whose way has been walked again this round, and how far it was.</summary>
    private readonly List<(string Name, float Tiles)> _again = new();
    private double _t;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(NPCSteeringSystem));
        UpdatesBefore.Add(typeof(MoverController));
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGCathedralChapelEvent>(OnChapel);
        SubscribeLocalEvent<WGRelicTakenEvent>(OnRelic);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGKeptWalkerComponent, DamageChangedEvent>(OnHurt);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEnd);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _again.Clear());
    }

    private Entity<WGKeptWalksComponent>? Walks()
    {
        return _world.TryGetGround(out var ground) ? (ground.Value.Owner, EnsureComp<WGKeptWalksComponent>(ground.Value)) : null;
    }

    /// <summary>The walk that somebody is on, if one is being kept.</summary>
    public WGKeptWalk? Of(EntityUid mob)
    {
        return Walks() is { } walks && walks.Comp.Open.TryGetValue(mob, out var walk) ? walk : null;
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (Walks() is not { } ground)
            return;

        if (args.World.Comp.Phase == WGCathedralPhase.Under)
            End(ground, false);
        if (args.World.Comp.Phase != WGCathedralPhase.Up || args.From == WGCathedralPhase.Sinking)
            return;

        ground.Comp.Before.Clear();
        ground.Comp.Before.AddRange(ground.Comp.Now);
        ground.Comp.Now.Clear();
        ground.Comp.Open.Clear();
        ground.Comp.Bells = 0;
    }

    /// <summary>A chapel that has changed hands is put down to whoever is nearest to it.</summary>
    private void OnChapel(ref WGCathedralChapelEvent args)
    {
        if (args.Part != null || args.Chapel.State is not (WGChapelState.Broken or WGChapelState.Turned) || Walks() is not { } ground
            || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        var at = _transform.ToWorldPosition(args.Chapel.Centre) - layer.Centre;
        if (ground.Comp.Open.Values.Where(walk => (walk.Steps[^1].At - at).Length() < HadAHand).MinBy(walk => (walk.Steps[^1].At - at).Length()) is { } nearest)
            Mark(nearest, WGWalkEnd.ChangedChapel);
    }

    private void OnRelic(ref WGRelicTakenEvent args)
    {
        if (Of(args.By) is { } walk)
            Mark(walk, WGWalkEnd.TookRelic);
    }

    private static void Mark(WGKeptWalk walk, WGWalkEnd end)
    {
        if (end > walk.End)
            walk.End = end;
    }

    private void OnMobState(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || Of(args.Target) is not { } walk)
            return;

        // It ends here, whatever becomes of them.
        Mark(walk, WGWalkEnd.Died);
        var ground = Walks()!.Value;
        var xform = Transform(args.Target);
        if (xform.GridUid == ground.Owner && TryComp<WGCathedralLayerComponent>(ground, out var layer))
            walk.Close(_transform.GetWorldPosition(xform) - layer.Centre, xform.LocalRotation.ToWorldVec());
        ground.Comp.Open.Remove(args.Target);
    }

    /// <summary>Notes what they say where they are, if it is anything that would be said after them.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.IsWhisper || args.Channel != null || !args.InCommon() || string.IsNullOrWhiteSpace(args.Message)
            || !TryComp<WGCathedralVisitorComponent>(args.Source, out var visitor) || visitor.Quiet || Of(args.Source) is not { } walk)
            return;

        walk.Steps[^1].Said ??= WGCathedralCanonSystem.Cut(args.Message);
    }

    /// <summary>Has nobody say again what a character said on any walk of theirs.</summary>
    public void ForgetWords(string name)
    {
        if (Walks() is not { } ground)
            return;

        foreach (var walk in ground.Comp.Now.Concat(ground.Comp.Before).Concat(ground.Comp.Open.Values).Append(ground.Comp.Walk))
        {
            if (walk == null || !string.Equals(walk.Name, name, StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var step in walk.Steps)
            {
                step.Said = null;
            }
        }
    }

    private void OnHurt(Entity<WGKeptWalkerComponent> ent, ref DamageChangedEvent args)
    {
        ent.Comp.Shaken |= args.DamageIncreased;
    }

    private void OnRoundEnd(RoundEndTextAppendEvent args)
    {
        if (_again.Count == 0)
            return;

        var (name, tiles) = _again.MaxBy(walk => walk.Tiles);
        args.AddLine(Loc.GetString("wg-cathedral-kept-walk-end", ("name", FormattedMessage.EscapeText(name)), ("tiles", (int) tiles)));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var t = WGCathedralBreath.At(now);
        var rang = _t < WGCathedralBreath.Stroke && t >= WGCathedralBreath.Stroke;
        _t = t;
        if (Walks() is not { } ground || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        if (now >= ground.Comp.NextNote)
        {
            ground.Comp.NextNote = now + NoteEvery;
            NoteAll(ground, layer);
        }

        if (rang && ++ground.Comp.Bells == SetsOut && WGKeptWalk.Best(ground.Comp.Before) is { } walk)
            Begin(walk);

        if (ground.Comp.Walk != null)
            GoOn(ground, layer, now, _stroke.Held ? 0f : frameTime);
    }

    private void NoteAll(Entity<WGKeptWalksComponent> ground, WGCathedralLayerComponent layer)
    {
        foreach (var (_, mob) in _world.Visitors())
        {
            var xform = Transform(mob);
            // Only what is walked on the ground itself can be walked again by somebody else.
            if (xform.MapUid != ground.Owner || xform.GridUid != ground.Owner || HasComp<GhostComponent>(mob) || !_mobs.IsAlive(mob) || _world.Belongs(mob))
                continue;

            var at = _transform.GetWorldPosition(xform) - layer.Centre;
            var facing = xform.LocalRotation.ToWorldVec();
            var seconds = (float) NoteEvery.TotalSeconds;
            if (ground.Comp.Open.TryGetValue(mob, out var walk) && walk.Note(at, facing, seconds))
                continue;

            ground.Comp.Open[mob] = walk = new WGKeptWalk(Name(mob));
            walk.Note(at, facing, seconds);
            ground.Comp.Now.Add(walk);
        }

        ground.Comp.Now.RemoveAll(walk => walk.Length < WGKeptWalk.Least && !ground.Comp.Open.ContainsValue(walk));
    }

    /// <summary>Has eight of the Shard's people walk somebody's way, from its beginning.</summary>
    public bool Begin(WGKeptWalk? walk = null)
    {
        if (Walks() is not { } ground)
            return false;

        walk ??= WGKeptWalk.Best(ground.Comp.Before.Concat(ground.Comp.Now));
        if (walk == null)
            return false;

        End(ground, false);
        ground.Comp.Walk = walk;
        ground.Comp.Walked = 0;
        ground.Comp.Said = -1;
        ground.Comp.Shut.Clear();
        Array.Clear(ground.Comp.Gone);
        _again.Add((walk.Name, walk.Length));
        Log.Info($"They walk the way of {walk.Name} again: {walk.Length:0} tiles, and it came to {walk.End}.");
        return true;
    }

    private void GoOn(Entity<WGKeptWalksComponent> ground, WGCathedralLayerComponent layer, TimeSpan now, float seconds)
    {
        var comp = ground.Comp;
        var walk = comp.Walk!;
        comp.Walked += seconds;
        var (along, step, standing) = walk.After(comp.Walked);
        var over = comp.Walked - walk.Seconds();
        var died = walk.End == WGWalkEnd.Died;
        if (over > (died ? Gathers + Lies + Parts : Parts))
        {
            End(ground, true);
            return;
        }

        var look = now >= comp.NextLook;
        if (look)
            comp.NextLook = now + LookEvery;

        for (var i = 0; i < Walkers; i++)
        {
            if (comp.Gone[i])
                continue;

            var (at, way) = walk.Place(along - i * WGKeptWalk.Behind);
            var stands = standing != null;
            if (over > 0 && died)
            {
                // Round the place, all but the one whose turn it is.
                var side = new Angle(i * Math.Tau / (Walkers - 1)).ToVec();
                (at, way) = i == 0 ? (walk.Steps[^1].At, way) : (walk.Steps[^1].At + side * Ring, -side);
            }
            else if (stands)
                way = walk.Steps[step].Facing;

            if (comp.Bodies[i] is not { } body)
            {
                if (look && _table.Nearest(at) <= WGTimetableSystem.Near && _table.IsUnseen(at))
                    comp.Bodies[i] = Make(ground, layer, at, way);
                continue;
            }

            if (TerminatingOrDeleted(body) || !_mobs.IsAlive(body) || !TryComp<WGKeptWalkerComponent>(body, out var walker) || walker.Shaken)
            {
                if (!TerminatingOrDeleted(body))
                    Log.Info($"{ToPrettyString(body)} walks no further: they are at {_transform.GetWorldPosition(body) - layer.Centre} and should be at {at}.");
                LetGo(body);
                (comp.Bodies[i], comp.Gone[i]) = (null, true);
                continue;
            }

            var spot = _transform.GetWorldPosition(body) - layer.Centre;
            if (look && _table.Nearest(spot) > WGTimetableSystem.Far)
            {
                Del(body);
                comp.Bodies[i] = null;
                continue;
            }

            if ((at - spot).Length() <= AstrayBy)
                walker.Astray = null;
            else if (now - (walker.Astray ??= now) > AstrayFor)
                walker.Shaken = true;

            var down = i == 0 && died && over is > Gathers and < Gathers + Lies;
            Lie(body, down);
            _table.Pose(body, !down && stands && over <= 0 && walk.Steps[step].Stood >= WGKeptWalk.Kneels && standing > 1f);
            if (seconds <= 0f || down || (at - spot).Length() < 0.12f)
            {
                walker.Since = null;
                walker.Moving = _table.Step(body, Vector2.Zero, walker.Moving);
                if (!down)
                    _face.TryFaceAngle(body, way.ToWorldAngle());
            }
            else
            {
                var ahead = Around(ground, walker, layer.Centre + spot, at - spot);
                walker.Moving = _table.Step(body, ahead, walker.Moving);
                Bump(ground, walker, layer.Centre + spot, ahead, now);
                if (look)
                    _table.OpenDoors(body);
            }
        }

        if (step <= comp.Said)
            return;

        // Whoever is in front says what was said there, for as long as anybody blows the bellows.
        var again = _feasts.On?.Mute != true && _chapels.Kept(WGCathedralChapelKind.OrganLoft);
        for (var i = comp.Said + 1; i <= step; i++)
        {
            if (!again || walk.Steps[i].Said is not { } said || comp.Bodies.FirstOrDefault(one => one != null) is not { } first || _quiet.IsQuiet(first))
                continue;

            _log.Add(LogType.Chat, LogImpact.Low, $"{ToPrettyString(first):entity} said again what {walk.Name} said on that spot before: {said}");
            _table.Say(first, said);
        }

        comp.Said = step;
    }

    /// <summary>The way round whatever stands between one of them and their place. It wasn't there when it was walked first.</summary>
    private Vector2 Around(Entity<WGKeptWalksComponent> ground, WGKeptWalkerComponent walker, Vector2 at, Vector2 way)
    {
        if (!TryComp<MapGridComponent>(ground, out var grid))
            return way;

        var far = way.Length();
        if (IsClear(ground, grid, at, way / far, Math.Min(far, Looks)))
        {
            walker.Path.Clear();
            return way;
        }

        var (from, to) = (_maps.WorldToTile(ground, grid, at), _maps.WorldToTile(ground, grid, at + way));
        // There may be no way at all, and then it isn't worth looking for one all the time.
        if (walker.To != to || walker.Path.Count == 0 && _timing.CurTime >= walker.NextWay)
        {
            (walker.To, walker.NextWay) = (to, _timing.CurTime + LookEvery);
            FindWay(ground, grid, from, to, at, walker.Path);
        }

        // From the middle of one tile to that of the next.
        while (walker.Path.Count > 0 && (Middle(walker.Path[^1]) - at).Length() < 0.15f)
        {
            walker.Path.RemoveAt(walker.Path.Count - 1);
        }

        return walker.Path.Count == 0 ? way : Vector2.Normalize(Middle(walker.Path[^1]) - at) * far;

        Vector2 Middle(Vector2i tile) => _maps.GridTileToWorldPos(ground, grid, tile);
    }

    /// <summary>Whether they can go straight on for so many tiles, as wide as they are.</summary>
    private bool IsClear(Entity<WGKeptWalksComponent> ground, MapGridComponent grid, Vector2 at, Vector2 way, float far)
    {
        var across = new Vector2(-way.Y, way.X) * Shoulder;
        for (var on = 0.4f; on < far + 0.4f; on += 0.4f)
        {
            var there = at + way * Math.Min(on, far);
            if (!CanStep(ground, grid, _maps.WorldToTile(ground, grid, there + across)) || !CanStep(ground, grid, _maps.WorldToTile(ground, grid, there - across)))
                return false;
        }

        return true;
    }

    /// <summary>The shortest way from one tile to another or to the nearest that can be come to, the last of it first.</summary>
    private void FindWay(Entity<WGKeptWalksComponent> ground, MapGridComponent grid, Vector2i from, Vector2i to, Vector2 at, List<Vector2i> path)
    {
        // Whoever is on a tile with something else on it leaves it by the side they are on.
        var off = CanStep(ground, grid, from) ? Vector2.Zero : at - _maps.GridTileToWorldPos(ground, grid, from);
        path.Clear();
        _came.Clear();
        _open.Clear();
        _came[from] = from;
        _open.Enqueue(from);
        var box = new Box2i(Vector2i.ComponentMin(from, to) - Wide, Vector2i.ComponentMax(from, to) + Wide);
        var best = from;
        while (_open.TryDequeue(out var tile))
        {
            if ((tile - to).LengthSquared < (best - to).LengthSquared)
                best = tile;
            if (tile == to)
                break;

            foreach (var side in Beside)
            {
                var next = tile + side;
                if (tile == from && Vector2.Dot(off, side) < 0f || _came.ContainsKey(next) || !box.Contains(next) || !CanStep(ground, grid, next)
                    || side.X != 0 && side.Y != 0 && (!CanStep(ground, grid, tile + new Vector2i(side.X, 0)) || !CanStep(ground, grid, tile + new Vector2i(0, side.Y))))
                    continue;

                _came[next] = tile;
                _open.Enqueue(next);
            }
        }

        for (var tile = best; tile != from; tile = _came[tile])
        {
            path.Add(tile);
        }
    }

    /// <summary>Whether they can walk over a tile. Doors they open.</summary>
    private bool CanStep(Entity<WGKeptWalksComponent> ground, MapGridComponent grid, Vector2i tile)
    {
        if (ground.Comp.Shut.Contains(tile))
            return false;

        return !_turf.IsTileBlocked(ground, tile, CollisionGroup.MobMask, grid) || HasDoor(ground, grid, tile);
    }

    /// <summary>Notes what one of them has walked into, if they get no further. Not everything that is in the way fills a tile.</summary>
    private void Bump(Entity<WGKeptWalksComponent> ground, WGKeptWalkerComponent walker, Vector2 at, Vector2 way, TimeSpan now)
    {
        if (walker.Since is not { } since || (at - walker.At).Length() > 0.25f)
        {
            (walker.At, walker.Since) = (at, now);
            return;
        }

        if (now - since < StuckFor || !TryComp<MapGridComponent>(ground, out var grid))
            return;

        (walker.Since, walker.NextWay) = (null, TimeSpan.Zero);
        var tile = _maps.WorldToTile(ground, grid, at + Vector2.Normalize(way) * 0.7f);
        if (HasDoor(ground, grid, tile))
            return;

        ground.Comp.Shut.Add(tile);
        walker.Path.Clear();
    }

    private bool HasDoor(EntityUid ground, MapGridComponent grid, Vector2i tile)
    {
        var there = _maps.GetAnchoredEntities(ground, grid, tile);
        while (there.MoveNext(out var thing))
        {
            if (HasComp<DoorComponent>(thing))
                return true;
        }

        return false;
    }

    private EntityUid Make(Entity<WGKeptWalksComponent> ground, WGCathedralLayerComponent layer, Vector2 at, Vector2 way)
    {
        var body = _table.MakePilgrim((ground, Comp<WGTimetableComponent>(ground)), _random.Next(100000), new EntityCoordinates(ground, layer.Centre + at));
        // They have eyes for nothing but the way.
        RemComp<WGWatcherComponent>(body);
        _table.SetEyes(body, false);
        if (TryComp<WGPilgrimComponent>(body, out var pilgrim) && _feasts.On?.Dark != true)
        {
            pilgrim.Candle = true;
            Dirty(body, pilgrim);
        }

        _transform.SetLocalRotation(body, way.ToWorldAngle());
        var walker = EnsureComp<WGKeptWalkerComponent>(body);
        if (TryComp<HTNComponent>(body, out var htn))
        {
            walker.SleepRange = htn.SleepPlayerCheckRangeOverride;
            htn.SleepPlayerCheckRangeOverride = NPCSystem.ManualSleepRange;
            _npc.SleepNPC(body, htn);
        }

        return body;
    }

    private void Lie(EntityUid body, bool down)
    {
        if (down == _standing.IsDown(body))
            return;

        if (down)
            _standing.Down(body, dropHeldItems: false);
        else
            _standing.Stand(body, force: true);
    }

    /// <summary>One of them has their own mind again. If nothing has happened to them they go home.</summary>
    private void LetGo(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !TryComp<WGKeptWalkerComponent>(body, out var walker))
            return;

        _table.Step(body, Vector2.Zero, walker.Moving);
        _table.Pose(body, false);
        if (_mobs.IsAlive(body))
            Lie(body, false);
        if (TryComp<HTNComponent>(body, out var htn))
        {
            htn.SleepPlayerCheckRangeOverride = walker.SleepRange;
            if (_mobs.IsAlive(body))
                _npc.WakeNPC(body, htn);
        }

        RemComp<WGKeptWalkerComponent>(body);
        _dissenters.WalkOff(body);
    }

    private void End(Entity<WGKeptWalksComponent> ground, bool walked)
    {
        for (var i = 0; i < Walkers; i++)
        {
            if (ground.Comp.Bodies[i] is { } body)
                LetGo(body);
            ground.Comp.Bodies[i] = null;
        }

        if (walked)
            Log.Info($"The way of {ground.Comp.Walk?.Name} has been walked.");
        ground.Comp.Walk = null;
    }
}
