using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.World;
using Content.Server.DoAfter;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Ghost;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Rotation;
using Content.Shared.Throwing;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>A statue that walks on the stroke, while everyone alive stands still, and only as long as nobody looks at it.</summary>
[RegisterComponent, Access(typeof(WGStrokeWatcherSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGStrokeWatcherComponent : Component
{
    /// <summary>Tiles from which it goes after somebody, what it walks in a second, and how near it has to be to strike.</summary>
    [DataField]
    public float Sees = 10f, Speed = 1f, Reach = 1.7f;

    /// <summary>What it does to whoever it stands next to as the bell is struck, and how many tiles that throws them.</summary>
    [DataField(required: true)]
    public DamageSpecifier Blow = new();

    [DataField]
    public float Shove = 3f;

    /// <summary>The share of any damage it takes while it is only stone.</summary>
    [DataField]
    public float Stone = 0.25f;

    [DataField]
    public SoundSpecifier? Strikes, Walks;

    /// <summary>It stands in the nave's aisles, and only walks while the Precentor fights: at every stroke in there.</summary>
    [DataField]
    public bool Aisle;

    /// <summary>Where it stood when the world was made. It goes back there when there is nobody to go after.</summary>
    [ViewVariables]
    public Vector2? Home;

    /// <summary>Whoever it goes after on this stroke.</summary>
    [ViewVariables]
    public EntityUid? After;

    /// <summary>It has struck on this stroke, and does no more.</summary>
    [ViewVariables]
    public bool Struck;

    /// <summary>It has made up its mind who to go after on this stroke.</summary>
    [ViewVariables]
    public bool Began;

    /// <summary>It has been pulled over, and lies there until the world has been under.</summary>
    [ViewVariables]
    public bool Down;

    /// <summary>Whoever is pulling at it.</summary>
    [ViewVariables]
    public readonly HashSet<EntityUid> Pulls = new();

    public TimeSpan NextStep;
}

/// <summary>Walks the statues of the Shard, and stands them where they belong as it is made.</summary>
public sealed partial class WGStrokeWatcherSystem : EntitySystem
{
    /// <summary>Tiles from somebody at which one stops, and from another in the crypts that each is put.</summary>
    private const float Beside = 1.05f, Apart = 24f;

    /// <summary>How many stand in the crypts.</summary>
    private const int Below = 8;

    /// <summary>What the garrison makes of the noise of one falling over.</summary>
    private const float Falls = 5f;

    /// <summary>How long it takes two people to have one over.</summary>
    public static readonly TimeSpan Pull = TimeSpan.FromSeconds(3);

    private static readonly EntProtoId Left = "WGCathedralStrokeWatcherLeft", Right = "WGCathedralStrokeWatcherRight";
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.25), StepEvery = TimeSpan.FromSeconds(1);

    /// <summary>Where they stand round the church, from its middle.</summary>
    private static readonly Vector2i[] Round = { new(-36, -34), new(36, -34), new(-36, 2), new(36, 2), new(-36, 38), new(36, 38) };

    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private DoAfterSystem _doAfters = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private WGCathedralCellSystem _cells = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralPrecentorSystem _precentor = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGPenitentSystem _penitents = default!;

    private TimeSpan _next;
    private bool _held, _naveHeld;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent((ref WGCathedralBuiltEvent args) => _chores.Add(args.Ground, OnBuilt));
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGStrokeWatcherComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGStrokeWatcherComponent, WGPullOverDoAfterEvent>(OnPulled);
        SubscribeLocalEvent<WGStrokeWatcherComponent, DamageModifyEvent>(OnDamage);
        SubscribeLocalEvent<WGStrokeWatcherComponent, PreventCollideEvent>(OnCollide);
    }

    private void OnDamage(Entity<WGStrokeWatcherComponent> ent, ref DamageModifyEvent args)
    {
        if (!Awake(ent, Transform(ent)))
            args.Damage *= ent.Comp.Stone;
    }

    /// <summary>Whether it is the stroke for one of them. Those in the aisles have none but while the Precentor fights, and then the nave's as well.</summary>
    private bool Awake(WGStrokeWatcherComponent watcher, TransformComponent xform)
    {
        return watcher.Aisle
            ? _precentor.Fights && TryComp<WGCathedralLayerComponent>(xform.MapUid, out var layer) && layer.Held(_transform.GetWorldPosition(xform) - layer.Centre, _timing.CurTime)
            : _stroke.Held;
    }

    /// <summary>The Shard's own people walk through where one has come to stand, or a file would be held up by it.</summary>
    private void OnCollide(Entity<WGStrokeWatcherComponent> ent, ref PreventCollideEvent args)
    {
        if (HasComp<WGPilgrimComponent>(args.OtherEntity))
            args.Cancelled = true;
    }

    /// <summary>Alone it only rocks. With somebody else at it too it goes over.</summary>
    private void OnHand(Entity<WGStrokeWatcherComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.Down || _world.Belongs(args.User)
            || !_doAfters.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, Pull, new WGPullOverDoAfterEvent(), ent, ent) { BreakOnMove = true, BreakOnDamage = true }))
            return;

        args.Handled = true;
        ent.Comp.Pulls.Add(args.User);
    }

    private void OnPulled(Entity<WGStrokeWatcherComponent> ent, ref WGPullOverDoAfterEvent args)
    {
        ent.Comp.Pulls.Remove(args.User);
        if (args.Cancelled || args.Handled || ent.Comp.Down)
            return;

        args.Handled = true;
        if (ent.Comp.Pulls.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-watcher-rocks"), ent, args.User);
            return;
        }

        Lay(ent, true);
        _audio.PlayPvs(ent.Comp.Strikes, ent);
        _garrison.Noise(args.User, Falls);
    }

    /// <summary>Lays one down where it stands, or stands it up again.</summary>
    private void Lay(Entity<WGStrokeWatcherComponent> ent, bool down)
    {
        ent.Comp.Down = down;
        ent.Comp.Pulls.Clear();
        _appearance.SetData(ent, RotationVisuals.RotationState, down ? RotationState.Horizontal : RotationState.Vertical);
        _physics.SetCanCollide(ent, !down);
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Under && args.From != WGCathedralPhase.Tolling)
            Restore();
    }

    /// <summary>Stands up all that were pulled over, each where it belongs.</summary>
    public void Restore()
    {
        var watchers = EntityQueryEnumerator<WGStrokeWatcherComponent>();
        while (watchers.MoveNext(out var uid, out var watcher))
        {
            if (!watcher.Down)
                continue;

            Lay((uid, watcher), false);
            if (watcher.Home is { } home)
                _transform.SetWorldPosition(uid, home);
        }
    }

    private void OnBuilt(Entity<WGCathedralLandComponent> ground)
    {
        if (ground.Comp.Plan is not { } plan)
            return;

        // The others are on the buildings' maps.
        foreach (var tile in Round)
        {
            TryStand(ground, ground.Comp, plan.Cells, tile, tile.X < 0 ? Left : Right);
        }

        if (ground.Comp.Below is not { } crypts)
            return;

        // Along the passages, against a wall.
        var stood = new List<Vector2i>();
        foreach (var (tile, cell) in plan.Crypts.OrderBy(pair => (pair.Key.X * 73 + pair.Key.Y * 151) & 1023).ThenBy(pair => pair.Key.X).ThenBy(pair => pair.Key.Y))
        {
            if (stood.Count >= Below)
                break;

            if (cell != WGCathedralCell.Passage || !Edge(tile) || (tile - plan.RoundRoom).Length < Apart * 0.5f || stood.Any(other => (other - tile).Length < Apart)
                || plan.WaysDown.Any(stair => (stair.Tile - tile).Length < Apart * 0.5f))
                continue;

            if (Free(crypts, ground.Comp.Origin + tile))
            {
                Stand(crypts, ground.Comp, tile, stood.Count % 2 == 0 ? Left : Right);
                stood.Add(tile);
            }
        }

        bool Edge(Vector2i tile) => plan.Crypts.GetValueOrDefault(tile + Vector2i.Up) != WGCathedralCell.Passage && plan.Crypts.GetValueOrDefault(tile + Vector2i.Down) == WGCathedralCell.Passage
                                    && plan.Crypts.GetValueOrDefault(tile + Vector2i.Down * 2) == WGCathedralCell.Passage;
    }

    private bool TryStand(EntityUid level, WGCathedralLandComponent land, Dictionary<Vector2i, WGCathedralCell> cells, Vector2i tile, EntProtoId proto)
    {
        if (cells.TryGetValue(tile, out var cell) && cell is not (WGCathedralCell.Close or WGCathedralCell.Verge or WGCathedralCell.Yard) || !Free(level, land.Origin + tile))
            return false;

        Stand(level, land, tile, proto);
        return true;
    }

    private void Stand(EntityUid level, WGCathedralLandComponent land, Vector2i tile, EntProtoId proto)
    {
        var watcher = SpawnAtPosition(proto, new EntityCoordinates(level, land.Origin + tile + new Vector2(0.5f, 0.5f)));
        Comp<WGStrokeWatcherComponent>(watcher).Home = _transform.GetWorldPosition(watcher);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        // The nave has strokes of its own while one hand does the work of two.
        var now = _timing.CurTime;
        var (held, nave) = (_stroke.Held, WGCathedralNave.Held(now));
        var changed = held != _held || nave != _naveHeld;
        (_held, _naveHeld) = (held, nave);
        if (!changed && (!held && !nave || now < _next))
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var watchers = EntityQueryEnumerator<WGStrokeWatcherComponent, TransformComponent>();
        while (watchers.MoveNext(out var uid, out var watcher, out var xform))
        {
            if (watcher.Down || !TryComp<WGCathedralLayerComponent>(xform.MapUid, out var layer) || !Awake(watcher, xform))
            {
                watcher.Began = false;
                continue;
            }

            if (!watcher.Began)
                Begin((uid, watcher), xform);
            if (!watcher.Struck)
                Walk((uid, watcher), xform, layer, now);
        }
    }

    /// <summary>The bell: it picks whoever is nearest, and strikes them if they are beside it and don't look.</summary>
    private void Begin(Entity<WGStrokeWatcherComponent> ent, TransformComponent xform)
    {
        ent.Comp.Home ??= _transform.GetWorldPosition(xform);
        ent.Comp.Began = true;
        ent.Comp.Struck = false;
        ent.Comp.After = null;
        var here = _transform.GetWorldPosition(xform);
        var best = ent.Comp.Sees;
        foreach (var (_, mob) in _world.Visitors())
        {
            // Nobody who is locked in could get away from it, and it doesn't see who hides.
            if (Transform(mob).MapUid != xform.MapUid || HasComp<GhostComponent>(mob) || !_mobs.IsAlive(mob) || _world.Belongs(mob)
                || _penitents.OnTheWay(mob) && !_news.IsArmed(mob) || _quiet.IsQuiet(mob) || _cells.IsBehind(mob) || _news.IsInHiding(mob))
                continue;

            var distance = (_transform.GetWorldPosition(mob) - here).Length();
            if (distance >= best || !_news.Sees(ent, mob, ent.Comp.Sees))
                continue;

            best = distance;
            ent.Comp.After = mob;
        }

        if (ent.Comp.After is not { } near || best > ent.Comp.Reach || _eyes.On(ent))
            return;

        ent.Comp.Struck = true;
        var away = _transform.GetWorldPosition(near) - here;
        _audio.PlayPvs(ent.Comp.Strikes, ent);
        _damage.TryChangeDamage(near, ent.Comp.Blow, origin: ent);
        _throwing.TryThrow(near, (away.LengthSquared() < 0.01f ? Vector2.UnitY : Vector2.Normalize(away)) * ent.Comp.Shove, 6f, ent, 0f);
    }

    /// <summary>One quarter of a second of walking, straight at whoever it is after or back to where it belongs.</summary>
    private void Walk(Entity<WGStrokeWatcherComponent> ent, TransformComponent xform, WGCathedralLayerComponent layer, TimeSpan now)
    {
        var after = ent.Comp.After is { } mob && !TerminatingOrDeleted(mob) && Transform(mob).MapUid == xform.MapUid ? ent.Comp.After : null;
        var here = _transform.GetWorldPosition(xform);
        var way = (after is { } prey ? _transform.GetWorldPosition(prey) : ent.Comp.Home!.Value) - here;
        var left = way.Length() - (after != null ? Beside : 0f);
        if (left < 0.02f || _eyes.On(ent))
            return;

        var step = Vector2.Normalize(way) * Math.Min(left, ent.Comp.Speed * (float) Every.TotalSeconds);
        // Round a corner along whichever side of it is clear.
        foreach (var by in new[] { step, new Vector2(step.X, 0f), new Vector2(0f, step.Y) })
        {
            if (by.LengthSquared() < 0.0004f || !Free(xform.GridUid ?? xform.MapUid!.Value, (here + by).Floored()))
                continue;

            _transform.SetWorldPosition(ent, here + by);
            if (layer.Under && now >= ent.Comp.NextStep)
            {
                ent.Comp.NextStep = now + StepEvery;
                _audio.PlayPvs(ent.Comp.Walks, ent);
            }

            return;
        }
    }

    /// <summary>Whether there is ground there and nothing built on it.</summary>
    private bool Free(EntityUid level, Vector2i tile)
    {
        if (!TryComp<MapGridComponent>(level, out var grid) || !_maps.TryGetTileRef(level, grid, tile, out var under) || under.Tile.IsEmpty)
            return false;

        foreach (var stands in _maps.GetAnchoredEntities(level, grid, tile))
        {
            if (TryComp<PhysicsComponent>(stands, out var body) && body is { CanCollide: true, Hard: true } && (body.CollisionLayer & (int) CollisionGroup.MobMask) != 0)
                return false;
        }

        return true;
    }
}
