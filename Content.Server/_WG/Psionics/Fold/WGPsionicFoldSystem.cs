using System.Numerics;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Psionics.Focus;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Perception;
using Content.Server._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Fold;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Jittering;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Teleportation.Components;
using Content.Shared.Teleportation.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using Content.Shared._WG.Psionics.Lab;

namespace Content.Server._WG.Psionics.Fold;

/// <summary>
/// Fold: Blink, Entangle and Swap, Exile, and the Gate (or Recall) to a Seam pressed by hand.
/// </summary>
public sealed partial class WGPsionicFoldSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private LinkedEntitySystem _links = default!;
    [Dependency] private WGFieldPerceptionSystem _perception = default!;
    [Dependency] private WGGridStasisSystem _stasis = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGPsionicFocusSystem _focus = default!;
    [Dependency] private WGPsionicDeepSystem _deep = default!;
    [Dependency] private WGPsionicIntangibleSystem _intangible = default!;
    [Dependency] private WGPsionicUndertowSystem _undertow = default!;
    [Dependency] private WGPsionicShipHooks _ships = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;

    /// <summary>The interference at which no Gate opens, out of 100.</summary>
    public const int GateInterference = 50;

    public const string Entangle = "WGPsionicEntangle";
    public const string Exile = "WGPsionicExile";
    public const string SeamProto = "WGPsionicSeamMark";
    public const string RiftProto = "WGPsionicRift";

    /// <summary>Walls, windows, doors and anything else a body can't pass.</summary>
    private const int WallMask = (int) (CollisionGroup.Impassable | CollisionGroup.InteractImpassable);

    /// <summary>How far short of a wall a Blink lands, so the body clears it.</summary>
    private const float WallGap = 0.45f;

    private const float ShimmerSeconds = 0.3f;
    private static readonly TimeSpan SeamCloseTime = TimeSpan.FromSeconds(5);

    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicExilingComponent, WGPsionicFocusEndedEvent>(OnExileEnded);
        SubscribeLocalEvent<WGPsionicSeamPressComponent, WGPsionicFocusEndedEvent>(OnPressEnded);
        SubscribeLocalEvent<WGPsionicSeamComponent, GetVerbsEvent<AlternativeVerb>>(OnSeamVerbs);
        SubscribeLocalEvent<WGPsionicSeamComponent, WGPsionicCloseSeamDoAfterEvent>(OnSeamClosed);
        SubscribeLocalEvent<WGPsionicFoldExiledComponent, WGPsionicDeepReturnedEvent>(OnExileReturned);
        SubscribeLocalEvent<WGPsionRemovedEvent>(OnPsionRemoved);
    }

    // Blink

    /// <summary>
    /// Moves the psion along the line to a spot, as far as <paramref name="range"/>, stopping short of anything solid.
    /// False, and nobody moves, if there is no room to land.
    /// </summary>
    public bool Blink(EntityUid user, EntityCoordinates spot, float range, out string? refusal)
    {
        refusal = null;
        var from = _transform.GetMapCoordinates(user);
        var to = _transform.ToMapCoordinates(spot);
        if (from.MapId == MapId.Nullspace || from.MapId != to.MapId || _containers.IsEntityInContainer(user))
        {
            refusal = Loc.GetString("wg-psionics-blink-nowhere");
            return false;
        }

        var landing = BlinkLanding(user, from, to.Position, range);
        if (landing is not { } at)
        {
            refusal = Loc.GetString("wg-psionics-blink-nowhere");
            return false;
        }

        var start = Transform(user).Coordinates;
        var point = new MapCoordinates(at, from.MapId);
        _transform.SetCoordinates(user, _map.TryFindGridAt(point, out var grid, out _)
            ? _transform.ToCoordinates(grid, point)
            : _transform.ToCoordinates(point));
        _psionics.Shimmer(start, ColourOf(user), 0.6f, 0.4f);
        return true;
    }

    /// <summary>Where a Blink along this line comes out: the aimed spot, or the last free point before a wall.</summary>
    public Vector2? BlinkLanding(EntityUid user, MapCoordinates from, Vector2 aim, float range)
    {
        var delta = aim - from.Position;
        var length = Math.Min(delta.Length(), range);
        if (length < 0.3f)
            return null;

        var dir = delta / delta.Length();
        var ray = new CollisionRay(from.Position, dir, WallMask);
        var reach = length;
        foreach (var hit in _physics.IntersectRay(from.MapId, ray, length, user, true))
        {
            reach = Math.Min(reach, hit.Distance - WallGap);
        }

        // Back off along the line until the spot is clear for a body.
        while (reach >= 0.3f)
        {
            var at = from.Position + dir * reach;
            if (!Blocked(new MapCoordinates(at, from.MapId)))
                return at;

            reach -= 0.25f;
        }

        return null;
    }

    private bool Blocked(MapCoordinates at)
    {
        if (!_map.TryFindGridAt(at, out var gridUid, out var grid))
            return false;

        var tile = _map.CoordinatesToTile(gridUid, grid, at);
        return _turf.IsTileBlocked(gridUid, tile, CollisionGroup.Impassable, grid);
    }

    // Entangle and Swap

    /// <summary>Marks one thing for Swap, replacing any earlier mark. False if it can't carry one.</summary>
    public bool Mark(EntityUid user, EntityUid target, TimeSpan time, out string? refusal)
    {
        refusal = null;
        if (target == user || TerminatingOrDeleted(target) || HasComp<MapGridComponent>(target) || HasComp<MapComponent>(target)
            || HasComp<GhostComponent>(target) || Transform(target).Anchored || _containers.IsEntityInContainer(target))
        {
            refusal = Loc.GetString("wg-psionics-entangle-cannot");
            return false;
        }

        var mark = EnsureComp<WGPsionicEntangleComponent>(user);
        mark.Marked = target;
        mark.Until = _timing.CurTime + time;
        SetMarkShown(user, true);
        _popup.PopupEntity(Loc.GetString("wg-psionics-entangle-marked", ("target", Identity.Entity(target, EntityManager))), user, user);
        return true;
    }

    /// <summary>What the psion has marked, if the mark still holds.</summary>
    public EntityUid? Marked(EntityUid user)
    {
        if (!TryComp<WGPsionicEntangleComponent>(user, out var mark))
            return null;

        if (mark.Until > _timing.CurTime && mark.Marked is { } marked && !TerminatingOrDeleted(marked))
            return marked;

        ClearMark(user);
        return null;
    }

    public void ClearMark(EntityUid user)
    {
        if (!RemComp<WGPsionicEntangleComponent>(user))
            return;

        SetMarkShown(user, false);
    }

    /// <summary>Trades the psion's place with what they marked, and spends the mark.</summary>
    public bool Swap(EntityUid user, float range, out string? refusal)
    {
        refusal = null;
        if (Marked(user) is not { } marked)
        {
            refusal = Loc.GetString("wg-psionics-swap-no-mark");
            return false;
        }

        var a = _transform.GetMapCoordinates(user);
        var b = _transform.GetMapCoordinates(marked);
        if (a.MapId != b.MapId || (a.Position - b.Position).Length() > range
            || _containers.IsEntityInContainer(marked) || _containers.IsEntityInContainer(user) || _deep.IsInDeep(marked)
            || HasComp<WGChamberOccupantComponent>(marked))
        {
            refusal = Loc.GetString("wg-psionics-swap-too-far");
            return false;
        }

        var colour = ColourOf(user);
        _psionics.Shimmer(Transform(user).Coordinates, colour, 0.6f, 0.4f);
        _psionics.Shimmer(Transform(marked).Coordinates, colour, 0.6f, 0.4f);
        if (!_transform.SwapPositions(user, marked))
        {
            refusal = Loc.GetString("wg-psionics-swap-too-far");
            return false;
        }

        ClearMark(user);
        return true;
    }

    private void SetMarkShown(EntityUid user, bool shown)
    {
        if (TryComp<WGPsionComponent>(user, out var psion) && psion.Actions.TryGetValue(Entangle, out var action))
            _actions.SetToggled(action, shown);
    }

    // Exile

    /// <summary>Begins Exile's wind-up on someone in reach: still, in sight, then the Deep for <paramref name="time"/>.</summary>
    public bool BeginExile(EntityUid user, EntityUid target, float range, TimeSpan windUp, TimeSpan time, float shake, out string? refusal)
    {
        refusal = null;
        if (_deep.IsInDeep(target) || _bodies.IsDead(target)
            || !_transform.InRange(Transform(user).Coordinates, Transform(target).Coordinates, range + 0.5f))
        {
            refusal = Loc.GetString("wg-psionics-exile-out-of-reach");
            return false;
        }

        _focus.Begin(user, Exile, target, windUp, needsSight: true, range: range + 0.5f, needsStill: true);
        var exiling = EnsureComp<WGPsionicExilingComponent>(user);
        exiling.Target = target;
        exiling.Time = time;
        exiling.Shake = shake;
        exiling.Colour = ColourOf(user);
        exiling.NextShimmer = TimeSpan.Zero;
        return true;
    }

    private void OnExileEnded(Entity<WGPsionicExilingComponent> ent, ref WGPsionicFocusEndedEvent args)
    {
        if (args.Power != Exile)
            return;

        var target = ent.Comp.Target;
        var time = ent.Comp.Time;
        RemComp<WGPsionicExilingComponent>(ent);
        if (args.Reason != WGPsionicFocusEnd.Timeout || TerminatingOrDeleted(target))
            return;

        var at = Transform(target).Coordinates;
        if (!_deep.Exile(target, time))
            return;

        _psionics.Shimmer(at, ent.Comp.Colour, 0.9f, 0.5f);
        var back = EnsureComp<WGPsionicFoldExiledComponent>(target);
        back.Shake = ent.Comp.Shake;
    }

    // Seam and Gate

    /// <summary>Begins pressing a Seam where the psion stands: they must keep still for <paramref name="time"/>.</summary>
    public void BeginSeam(EntityUid user, ProtoId<WGPsionicPowerPrototype> power, TimeSpan time)
    {
        _focus.Begin(user, power, null, time, needsSight: false, needsStill: true);
        EnsureComp<WGPsionicSeamPressComponent>(user).Power = power;
        _popup.PopupEntity(Loc.GetString("wg-psionics-seam-pressing"), user, user);
    }

    private void OnPressEnded(Entity<WGPsionicSeamPressComponent> ent, ref WGPsionicFocusEndedEvent args)
    {
        if (args.Power != ent.Comp.Power)
            return;

        RemComp<WGPsionicSeamPressComponent>(ent);
        if (args.Reason != WGPsionicFocusEnd.Timeout)
        {
            _popup.PopupEntity(Loc.GetString("wg-psionics-seam-broken"), ent, ent);
            return;
        }

        PressSeam(ent);
    }

    /// <summary>Presses this psion's Seam where they stand now, closing any they had before.</summary>
    public EntityUid PressSeam(EntityUid user)
    {
        if (SeamOf(user) is { } old)
            QueueDel(old);

        var seam = SpawnAttachedTo(SeamProto, Transform(user).Coordinates);
        var comp = EnsureComp<WGPsionicSeamComponent>(seam);
        comp.Psion = user;
        comp.Colour = ColourOf(user);
        Dirty(seam, comp);
        _undertow.SetInUndertow(seam, true);
        _popup.PopupEntity(Loc.GetString("wg-psionics-seam-pressed"), user, user);
        return seam;
    }

    /// <summary>Nobody else can open a Gate to it, so it closes with whoever pressed it.</summary>
    private void OnPsionRemoved(ref WGPsionRemovedEvent args)
    {
        if (SeamOf(args.Psion) is { } seam)
            QueueDel(seam);
    }

    /// <summary>The Seam this psion pressed, if it is still open. What it was pressed on may be asleep by now.</summary>
    public EntityUid? SeamOf(EntityUid user)
    {
        var query = AllEntityQuery<WGPsionicSeamComponent>();
        while (query.MoveNext(out var uid, out var seam))
        {
            if (seam.Psion == user && !TerminatingOrDeleted(uid))
                return uid;
        }

        return null;
    }

    /// <summary>
    /// Opens a pair of linked rifts for <paramref name="time"/>, at the psion's feet and at their Seam.
    /// <paramref name="sameGrid"/> is Recall: only to a Seam on the grid they stand on. Interference of <paramref name="limit"/>
    /// or more at either end keeps it shut.
    /// </summary>
    public bool OpenGate(EntityUid user, TimeSpan time, bool sameGrid, out string? refusal, int limit = GateInterference)
    {
        refusal = null;
        if (SeamOf(user) is not { } seam)
        {
            refusal = Loc.GetString("wg-psionics-gate-no-seam");
            return false;
        }

        var seamGrid = Transform(seam).GridUid;
        if (sameGrid && (seamGrid == null || seamGrid != Transform(user).GridUid))
        {
            refusal = Loc.GetString("wg-psionics-recall-elsewhere");
            return false;
        }

        if (seamGrid is { } grid && _ships.IsShip(grid) && _ships.EnginesBurning(grid))
        {
            refusal = Loc.GetString("wg-psionics-gate-burning");
            return false;
        }

        var near = _perception.Interference(user);
        if (near >= limit)
        {
            refusal = Loc.GetString("wg-psionics-gate-interference-here", ("rating", near), ("limit", limit));
            return false;
        }

        var far = _perception.Interference(seam);
        if (far >= limit)
        {
            refusal = Loc.GetString("wg-psionics-gate-interference-there", ("rating", far), ("limit", limit));
            return false;
        }

        if (_containers.IsEntityInContainer(user))
        {
            refusal = Loc.GetString("wg-psionics-gate-no-room");
            return false;
        }

        // A ship nobody is near may be asleep, and somebody is about to step out onto it.
        if (_stasis.Enabled)
            _stasis.NoteArrival(Transform(seam).Coordinates, time);

        var colour = ColourOf(user);
        var here = SpawnRift(Transform(user).Coordinates, colour, time);
        var there = SpawnRift(Transform(seam).Coordinates, colour, time);
        _links.TryLink(here, there, true);

        // The psion stands on the near rift as it opens; they go through only once they step back onto it.
        var timeout = EnsureComp<PortalTimeoutComponent>(user);
        timeout.EnteredPortal = there;
        Dirty(user, timeout);
        return true;
    }

    private EntityUid SpawnRift(EntityCoordinates at, Color colour, TimeSpan time)
    {
        var rift = SpawnAttachedTo(RiftProto, at);
        var comp = EnsureComp<WGPsionicRiftComponent>(rift);
        comp.Start = _timing.CurTime;
        comp.Until = _timing.CurTime + time;
        comp.Colour = colour;
        Dirty(rift, comp);
        return rift;
    }

    private void OnSeamVerbs(Entity<WGPsionicSeamComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !_intangible.CanTouch(args.User, ent) || !HasComp<WGPsionComponent>(args.User))
            return;

        var user = args.User;
        var seam = ent.Owner;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-psionics-seam-close-verb"),
            Icon = new SpriteSpecifier.Rsi(new ResPath("_WG/Psionics/Interface/powers.rsi"), "seam"),
            Act = () => StartClosing(user, seam),
        });
    }

    private void StartClosing(EntityUid user, EntityUid seam)
    {
        // With the Seam for a target it would be refused: nothing in the world can be done to one.
        var args = new DoAfterArgs(EntityManager, user, SeamCloseTime, new WGPsionicCloseSeamDoAfterEvent(), seam)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
        };
        if (_doAfter.TryStartDoAfter(args))
            _popup.PopupEntity(Loc.GetString("wg-psionics-seam-closing"), user, user);
    }

    private void OnSeamClosed(Entity<WGPsionicSeamComponent> ent, ref WGPsionicCloseSeamDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        _psionics.Shimmer(Transform(ent).Coordinates, ent.Comp.Colour, 0.6f, 0.5f);
        _popup.PopupEntity(Loc.GetString("wg-psionics-seam-closed"), args.User, args.User);
        QueueDel(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var exiling = EntityQueryEnumerator<WGPsionicExilingComponent>();
        while (exiling.MoveNext(out _, out var comp))
        {
            if (comp.NextShimmer > now || TerminatingOrDeleted(comp.Target))
                continue;

            comp.NextShimmer = now + TimeSpan.FromSeconds(ShimmerSeconds);
            _psionics.Shimmer(Transform(comp.Target).Coordinates, comp.Colour, 0.7f, ShimmerSeconds + 0.1f);
        }

        if (now < _nextCheck)
            return;

        _nextCheck = now + TimeSpan.FromSeconds(0.5);

        var marks = EntityQueryEnumerator<WGPsionicEntangleComponent>();
        var stale = new List<EntityUid>();
        while (marks.MoveNext(out var uid, out var mark))
        {
            if (mark.Until <= now || mark.Marked is not { } marked || TerminatingOrDeleted(marked))
                stale.Add(uid);
        }

        foreach (var uid in stale)
        {
            ClearMark(uid);
        }
    }

    /// <summary>Whoever Exile sent comes back shaking.</summary>
    private void OnExileReturned(Entity<WGPsionicFoldExiledComponent> ent, ref WGPsionicDeepReturnedEvent args)
    {
        _jitter.DoJitter(ent, TimeSpan.FromSeconds(ent.Comp.Shake), true);
        RemCompDeferred<WGPsionicFoldExiledComponent>(ent);
    }

    private Color ColourOf(EntityUid uid)
    {
        return CompOrNull<WGPsionComponent>(uid)?.Colour ?? WGPsionics.FieldBlue;
    }
}

/// <summary>What a psion has marked with Entangle, and until when.</summary>
[RegisterComponent]
public sealed partial class WGPsionicEntangleComponent : Component
{
    [DataField]
    public EntityUid? Marked;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan Until;
}

/// <summary>A psion winding up Exile on someone.</summary>
[RegisterComponent]
public sealed partial class WGPsionicExilingComponent : Component
{
    [DataField]
    public EntityUid Target;

    /// <summary>How long they spend in the Deep, already scaled for chrome.</summary>
    [DataField]
    public TimeSpan Time;

    [DataField]
    public float Shake = 4f;

    [DataField]
    public Color Colour = Color.White;

    [DataField]
    public TimeSpan NextShimmer;
}

/// <summary>Someone Exile sent to the Deep, who shakes once they are back.</summary>
[RegisterComponent]
public sealed partial class WGPsionicFoldExiledComponent : Component
{
    [DataField]
    public float Shake = 4f;
}

/// <summary>A psion pressing a Seam into the floor.</summary>
[RegisterComponent]
public sealed partial class WGPsionicSeamPressComponent : Component
{
    [DataField]
    public ProtoId<WGPsionicPowerPrototype> Power;
}
