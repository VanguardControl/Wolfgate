using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Memory;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Chapels;

/// <summary>The six chapels. Each gives the Choir a power while it stands and is staffed, and can be broken in parts or turned.</summary>
public sealed partial class WGCathedralChapelSystem : EntitySystem
{
    /// <summary>Seconds before the bell that a law is settled for the breath to come, so that every client knows in time.</summary>
    private const double Settles = WGCathedralBreath.Stroke - 1;

    /// <summary>Tiles from its middle that are a chapel's.</summary>
    private const float Reach = 16f;

    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralMemorySystem _memory = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralOrbitSystem _orbit = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private long _settled = -1;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        InitializeParts();
        InitializeTurning();
        InitializePowers();
        InitializeKept();
    }

    /// <summary>Whether the Choir have a chapel's power now: it stands, and somebody is at the work.</summary>
    public bool Has(WGCathedralChapelKind kind)
    {
        return TryGet(kind, out _, out var chapel) && IsWorked(chapel);
    }

    /// <summary>Whether the law a chapel keeps holds. It changes only on a stroke.</summary>
    public bool Kept(WGCathedralChapelKind kind)
    {
        // Where there are no chapels at all nobody can have stopped them.
        return !TryGet(kind, out _, out var chapel) || chapel.Kept;
    }

    /// <summary>Whether none of them is the Choir's any more, and it is only a place.</summary>
    public bool IsStill => TryGet(out _, out var chapels) && chapels.Still;

    /// <summary>Whether a chapel works for the visitors.</summary>
    public bool Turned(WGCathedralChapelKind kind)
    {
        return TryGet(kind, out _, out var chapel) && chapel.State == WGChapelState.Turned;
    }

    /// <summary>A chapel as it stands.</summary>
    public bool TryGet(WGCathedralChapelKind kind, out Entity<WGCathedralLandComponent> ground, [NotNullWhen(true)] out WGCathedralChapel? chapel)
    {
        ground = default;
        chapel = null;
        if (!TryGet(out ground, out var chapels))
            return false;

        chapel = chapels.Chapels.FirstOrDefault(one => one.Kind == kind);
        return chapel != null;
    }

    /// <summary>The chapels, once they are built.</summary>
    public bool TryGet(out Entity<WGCathedralLandComponent> ground, [NotNullWhen(true)] out WGCathedralChapelsComponent? chapels)
    {
        chapels = null;
        ground = default;
        if (!_world.TryGetGround(out var found) || !TryComp(found, out chapels))
            return false;

        ground = found.Value;
        return true;
    }

    /// <summary>The chapel a place on the ground belongs to.</summary>
    public WGCathedralChapel? Near(EntityUid uid)
    {
        if (!TryGet(out _, out var chapels))
            return null;

        var at = _transform.GetWorldPosition(uid);
        return chapels.Chapels.FirstOrDefault(chapel => (_transform.ToMapCoordinates(chapel.Centre).Position - at).Length() < Reach);
    }

    private static bool IsWorked(WGCathedralChapel chapel)
    {
        return chapel.State == WGChapelState.Stands && chapel.Posts.TrueForAll(post => post.Keeper != null);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        // Nobody is at the posts before it is built.
        if (!TryGet(out var ground, out var chapels) || !ground.Comp.Built)
            return;

        var now = _timing.CurTime;
        var count = WGCathedralBreath.Count(now);
        if (WGCathedralBreath.At(now) >= Settles && _settled != count)
        {
            _settled = count;
            Settle(ground, chapels);
            Raise(now);
        }

        UpdatePowers(now);
        UpdateKept(now);
        UpdateParts(ground, chapels, now, frameTime);
        Mend(ground, chapels, frameTime);
    }

    /// <summary>Which laws hold for the breath to come, and all through the stroke before it.</summary>
    private void Settle(Entity<WGCathedralLandComponent> ground, WGCathedralChapelsComponent chapels)
    {
        foreach (var chapel in chapels.Chapels)
        {
            chapel.Kept = IsWorked(chapel);
        }

        var still = chapels.Chapels.Count > 0 && chapels.Chapels.TrueForAll(chapel => chapel.State != WGChapelState.Stands);
        if (still != chapels.Still)
        {
            chapels.Still = still;
            var ev = new WGCathedralStillEvent(ground, still);
            RaiseLocalEvent(ref ev);
        }

        Tell(chapels);
    }

    /// <summary>Tells every level of the world which laws hold there and how much is left of each chapel.</summary>
    private void Tell(WGCathedralChapelsComponent chapels)
    {
        byte lapsed = 0;
        var whole = new List<float> { 1f, 1f, 1f, 1f, 1f, 1f };
        foreach (var chapel in chapels.Chapels)
        {
            if (!chapel.Kept)
                lapsed |= (byte) (1 << (int) chapel.Kind);
            whole[(int) chapel.Kind] = chapel.State == WGChapelState.Broken ? 0f : chapel.Whole;
        }

        if (chapels.Still)
            lapsed = 0b111111;

        var layers = EntityQueryEnumerator<WGCathedralLayerComponent>();
        while (layers.MoveNext(out var uid, out var layer))
        {
            if (layer.Lapsed == lapsed && layer.Whole.SequenceEqual(whole))
                continue;

            layer.Lapsed = lapsed;
            layer.Whole = whole;
            Dirty(uid, layer);
        }
    }

    private void OnBuilt(ref WGCathedralBuiltEvent args)
    {
        if (args.Ground.Comp.Plan is not { } plan || !TryComp<WGCathedralLayerComponent>(args.Ground, out var layer))
            return;

        var chapels = EnsureComp<WGCathedralChapelsComponent>(args.Ground);
        foreach (var site in plan.Chapels)
        {
            var chapel = new WGCathedralChapel
            {
                Kind = site.Kind,
                Road = site.Road,
                Centre = new EntityCoordinates(args.Ground, layer.Centre + site.Centre),
            };
            chapels.Chapels.Add(chapel);
            FindParts(args.Ground, chapel);
            FindAltar(args.Ground, chapel);
            Recall(args.Ground, chapel);
        }

        _chores.Add(args.Ground, ground =>
        {
            var ev = new WGChapelsReadyEvent(ground, chapels);
            RaiseLocalEvent(ref ev);
            Tell(chapels);
        });
    }

    /// <summary>The marked places of a chapel of one kind, on all its storeys.</summary>
    public static IEnumerable<WGCathedralPost> Places(WGCathedralLandComponent land, WGCathedralChapelKind chapel, WGCathedralPostKind kind)
    {
        return WGCathedralLandSystem.Posts(land, chapel.ToString(), kind);
    }

    /// <summary>Changes what a chapel is, and tells whoever has to know.</summary>
    private void Change(Entity<WGCathedralLandComponent> ground, WGCathedralChapel chapel, WGChapelState to, WGChapelPart? part = null)
    {
        var from = chapel.State;
        chapel.State = to;
        chapel.Hands = 0;
        if (to == WGChapelState.Broken && from != to)
            chapel.Broke = _timing.CurTime;

        _orbit.SetChapel(chapel.Road, to, to == WGChapelState.Broken ? 0f : chapel.Whole);
        Shine(ground, chapel);
        if (TryComp<WGCathedralChapelsComponent>(ground, out var chapels))
            Tell(chapels);

        var ev = new WGCathedralChapelEvent(ground, chapel, from, part);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>The world has gone under, or is about to rise.</summary>
    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase != WGCathedralPhase.Under || args.From == WGCathedralPhase.Tolling || !TryGet(out var ground, out var chapels))
            return;

        SendKept();
        foreach (var chapel in chapels.Chapels)
        {
            // What only lost some of its parts is whole again as soon as nobody is there.
            if (chapel.State != WGChapelState.Broken && chapel.Parts.Exists(part => part.State != WGPartState.Whole))
                Restore(ground, chapel);
            if (chapel.State == WGChapelState.Turned && --chapel.TurnedFor <= 0)
                Change(ground, chapel, WGChapelState.Stands);
        }
    }
}

/// <summary>Raised broadcast once the chapels' parts and altars are known, for whoever works there.</summary>
[ByRefEvent]
public readonly record struct WGChapelsReadyEvent(Entity<WGCathedralLandComponent> Ground, WGCathedralChapelsComponent Chapels);
