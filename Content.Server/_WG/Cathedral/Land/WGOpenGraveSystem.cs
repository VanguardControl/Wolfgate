using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Lattice;
using Content.Shared.ActionBlocker;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>A grave with nobody in it. Whoever lies down in one is out of sight of the road.</summary>
[RegisterComponent, Access(typeof(WGOpenGraveSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGOpenGraveComponent : Component
{
    [DataField]
    public TimeSpan Climb = TimeSpan.FromSeconds(1), Haul = TimeSpan.FromSeconds(2);

    [DataField]
    public SoundSpecifier Earth = new SoundCollectionSpecifier("FootstepAsteroid", AudioParams.Default.WithVolume(-2f));

    /// <summary>What has been put over whoever lay there for a whole breath.</summary>
    [DataField]
    public EntProtoId Blanket = "WGCathedralBlanketBrown";

    [ViewVariables]
    public ContainerSlot Body = default!;
}

/// <summary>On whoever lies in an open grave.</summary>
[RegisterComponent, Access(typeof(WGOpenGraveSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGLiesInGraveComponent : Component
{
    [ViewVariables]
    public EntityUid Grave;

    /// <summary>When they lay down, and how many whole breaths they have been there.</summary>
    [ViewVariables]
    public TimeSpan Since;

    [ViewVariables]
    public int Breaths;

    /// <summary>They have been told that it is light in there.</summary>
    public bool Lit;
}

/// <summary>On a visitor: the open grave that has the name of the place kept for them.</summary>
[RegisterComponent, Access(typeof(WGOpenGraveSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGKeptGraveComponent : Component
{
    /// <summary>Its tile on the plan.</summary>
    [ViewVariables]
    public Vector2i Tile;
}

/// <summary>The open graves: who lies in them, and which of them is kept for whom.</summary>
public sealed partial class WGOpenGraveSystem : EntitySystem
{
    public const string Slot = "wg-grave";

    /// <summary>How far open the world is before the light in a grave shows who is in it.</summary>
    private const float Light = 0.3f;

    /// <summary>What a whole breath in one is worth in Drift.</summary>
    private const float Drift = 10f;

    /// <summary>Tiles from where a visitor first stands to the grave that is kept for them, at the least and the most.</summary>
    private const float Least = 12f, Most = 60f;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;

    /// <summary>Every open grave of the plan they were read from.</summary>
    private readonly List<Vector2i> _graves = new();
    private WGCathedralPlan? _plan;
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOpenGraveComponent, ComponentInit>((uid, grave, _) => grave.Body = _containers.EnsureContainer<ContainerSlot>(uid, Slot));
        SubscribeLocalEvent<WGOpenGraveComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGOpenGraveComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGOpenGraveComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<WGOpenGraveComponent, ContainerIsInsertingAttemptEvent>(OnInserting);
        SubscribeLocalEvent<WGOpenGraveComponent, WGGraveClimbDoAfterEvent>(OnClimbed);
        SubscribeLocalEvent<WGOpenGraveComponent, WGGraveHaulDoAfterEvent>(OnHauled);
        SubscribeLocalEvent<WGOpenGraveComponent, ContainerRelayMovementEntityEvent>(OnInsideMoves);
        SubscribeLocalEvent<WGOpenGraveComponent, EntInsertedIntoContainerMessage>(OnIn);
        SubscribeLocalEvent<WGOpenGraveComponent, EntRemovedFromContainerMessage>(OnOut);
    }

    /// <summary>Whether there is light in the open graves now, by which whoever is in one can be seen from its edge.</summary>
    public bool Lit => _chapels.Kept(WGCathedralChapelKind.CharnelHouse) && _feasts.On?.Dark != true
                       && WGCathedralBreath.Open(WGCathedralBreath.At(_timing.CurTime)) >= Light;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var lying = EntityQueryEnumerator<WGLiesInGraveComponent>();
        while (lying.MoveNext(out var uid, out var lies))
        {
            Lie((uid, lies), now);
        }

        if (!_world.TryGetGround(out var ground) || ground.Value.Comp.Plan is not { } plan)
            return;

        var visitors = EntityQueryEnumerator<WGCathedralVisitorComponent, WGShutEyesComponent>();
        while (visitors.MoveNext(out var uid, out _, out var eyes))
        {
            if (HasComp<WGPlaceKeptComponent>(uid) && !HasComp<WGKeptGraveComponent>(uid))
                Keep(uid, ground.Value, plan);

            // What shows them the way as it is sung: to their seat while they are in the nave, to their grave anywhere else.
            Vector2? place = _pews.TryGetKeptSeat(uid, out var seat) ? seat : TryGetKept(uid, out var grave) ? grave : null;
            if (eyes.Place == place)
                continue;

            eyes.Place = place;
            Dirty(uid, eyes);
        }
    }

    /// <summary>What comes of lying there for as long as somebody has.</summary>
    private void Lie(Entity<WGLiesInGraveComponent> ent, TimeSpan now)
    {
        // The dead lie there as well as anywhere.
        if (_mobs.IsDead(ent))
            return;

        if (!ent.Comp.Lit && Lit && !IsTheirs(ent, ent.Comp.Grave))
        {
            ent.Comp.Lit = true;
            _popup.PopupEntity(Loc.GetString("wg-cathedral-grave-lit"), ent, ent, PopupType.Medium);
        }

        if (now < ent.Comp.Since + (ent.Comp.Breaths + 1) * TimeSpan.FromSeconds(WGCathedralBreath.Length))
            return;

        ent.Comp.Breaths++;
        _drift.Add(ent, Drift, WGDriftFlavour.Unmooring);
        if (ent.Comp.Breaths == 1)
            _popup.PopupEntity(Loc.GetString("wg-cathedral-grave-blanket"), ent, ent, PopupType.Medium);
    }

    /// <summary>Has a grave be kept for a visitor, not far from where they are.</summary>
    private void Keep(EntityUid mob, Entity<WGCathedralLandComponent> ground, WGCathedralPlan plan)
    {
        if (_plan != plan)
        {
            _plan = plan;
            _graves.Clear();
            _graves.AddRange(plan.Cells.Where(pair => pair.Value == WGCathedralCell.OpenGrave).Select(pair => pair.Key).OrderBy(tile => tile.X).ThenBy(tile => tile.Y));
        }

        var here = _transform.GetWorldPosition(mob) - ground.Comp.Origin;
        var taken = new HashSet<Vector2i>();
        var others = EntityQueryEnumerator<WGKeptGraveComponent>();
        while (others.MoveNext(out _, out var other))
        {
            taken.Add(other.Tile);
        }

        var free = _graves.Where(tile => !taken.Contains(tile)).ToList();
        if (free.Count == 0)
            return;

        var near = free.Where(tile => (tile - here).Length() is >= Least and <= Most).ToList();
        AddComp<WGKeptGraveComponent>(mob).Tile = near.Count > 0 ? _random.Pick(near) : free.MinBy(tile => (tile - here).LengthSquared());
    }

    /// <summary>Where the grave is that is kept for somebody, on the ground's map. None while no place is.</summary>
    public bool TryGetKept(EntityUid mob, [NotNullWhen(true)] out Vector2? at)
    {
        at = null;
        if (!HasComp<WGPlaceKeptComponent>(mob) || !TryComp<WGKeptGraveComponent>(mob, out var kept) || !_world.TryGetGround(out var ground))
            return false;

        at = ground.Value.Comp.Origin + kept.Tile + new Vector2(0.5f, 0.5f);
        return true;
    }

    /// <summary>Whether a grave is the one that is kept for somebody.</summary>
    public bool IsTheirs(EntityUid mob, EntityUid grave)
    {
        return TryGetKept(mob, out var kept) && (_transform.GetWorldPosition(grave) - kept.Value).LengthSquared() < 0.25f;
    }

    /// <summary>Whoever a grave is kept for, as they are called here. Null if it is nobody's.</summary>
    private string? KeptFor(EntityUid grave)
    {
        var all = EntityQueryEnumerator<WGKeptGraveComponent, WGPlaceKeptComponent>();
        while (all.MoveNext(out var uid, out _, out var place))
        {
            if (IsTheirs(uid, grave))
                return place.Whole.Length > 0 ? place.Whole : place.Name;
        }

        return null;
    }

    /// <summary>Puts somebody into a grave, if there is nobody in it.</summary>
    public bool LieDown(Entity<WGOpenGraveComponent> grave, EntityUid mob) => _containers.Insert(mob, grave.Comp.Body);

    /// <summary>Takes somebody out of the grave they lie in.</summary>
    public bool GetOut(EntityUid mob)
    {
        return TryComp<WGLiesInGraveComponent>(mob, out var lies) && TryComp<WGOpenGraveComponent>(lies.Grave, out var grave) && _containers.Remove(mob, grave.Body);
    }

    private void OnInserting(Entity<WGOpenGraveComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == Slot && !HasComp<MobStateComponent>(args.EntityUid))
            args.Cancel();
    }

    private void OnIn(Entity<WGOpenGraveComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != Slot)
            return;

        var lies = EnsureComp<WGLiesInGraveComponent>(args.Entity);
        (lies.Grave, lies.Since, lies.Breaths, lies.Lit) = (ent, _timing.CurTime, 0, false);
        _audio.PlayPvs(ent.Comp.Earth, ent);
        _popup.PopupEntity(Loc.GetString(IsTheirs(args.Entity, ent) ? "wg-cathedral-grave-in-yours" : "wg-cathedral-grave-in"), args.Entity, args.Entity, PopupType.Medium);
    }

    private void OnOut(Entity<WGOpenGraveComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != Slot || !TryComp<WGLiesInGraveComponent>(args.Entity, out var lies))
            return;

        // What was put over them stays behind.
        if (lies.Breaths > 0 && !TerminatingOrDeleted(ent))
            SpawnAttachedTo(ent.Comp.Blanket, Transform(ent).Coordinates);
        RemComp(args.Entity, lies);
        if (!TerminatingOrDeleted(ent))
            _audio.PlayPvs(ent.Comp.Earth, ent);
    }

    /// <summary>Whoever is in there gets out by walking.</summary>
    private void OnInsideMoves(Entity<WGOpenGraveComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (_blocker.CanMove(args.Entity))
            _containers.Remove(args.Entity, ent.Comp.Body);
    }

    private void OnExamined(Entity<WGOpenGraveComponent> ent, ref ExaminedEvent args)
    {
        if (IsTheirs(args.Examiner, ent))
            args.PushText(Loc.GetString(Comp<WGPlaceKeptComponent>(args.Examiner).Own ? "wg-cathedral-grave-own" : "wg-cathedral-grave-yours", ("name", KeptFor(ent) ?? string.Empty)));
        else
            args.PushText(KeptFor(ent) is { } name ? Loc.GetString("wg-cathedral-stone-old", ("name", name)) : Loc.GetString("wg-cathedral-stone-blank"));

        if (ent.Comp.Body.ContainedEntity is { } body && body != args.Examiner)
            args.PushText(Loc.GetString("wg-cathedral-grave-holds"));
    }

    /// <summary>An empty hand gets in, or pulls out whoever is there.</summary>
    private void OnHand(Entity<WGOpenGraveComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.Body.ContainedEntity == args.User)
            return;

        args.Handled = true;
        Use(ent, args.User);
    }

    private void OnVerbs(Entity<WGOpenGraveComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Body.ContainedEntity == args.User || !HasComp<MobStateComponent>(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(ent.Comp.Body.ContainedEntity == null ? "wg-cathedral-grave-climb" : "wg-cathedral-grave-haul"),
            Priority = 1,
            Act = () => Use(ent, user),
        });
    }

    private void Use(Entity<WGOpenGraveComponent> ent, EntityUid user)
    {
        var (takes, done) = ent.Comp.Body.ContainedEntity == null ? (ent.Comp.Climb, (DoAfterEvent) new WGGraveClimbDoAfterEvent()) : (ent.Comp.Haul, new WGGraveHaulDoAfterEvent());
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, takes, done, ent, ent) { BreakOnMove = true, BreakOnDamage = true });
    }

    private void OnClimbed(Entity<WGOpenGraveComponent> ent, ref WGGraveClimbDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (!LieDown(ent, args.User))
            _popup.PopupEntity(Loc.GetString("wg-cathedral-grave-holds"), ent, args.User);
    }

    private void OnHauled(Entity<WGOpenGraveComponent> ent, ref WGGraveHaulDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Body.ContainedEntity is { } body)
            _containers.Remove(body, ent.Comp.Body);
    }
}
