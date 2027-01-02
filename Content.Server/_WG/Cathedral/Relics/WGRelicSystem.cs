using System.Linq;
using System.Numerics;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Relics;

/// <summary>The Shard's relics: where each lies, what it costs and what it does.</summary>
public sealed partial class WGRelicSystem : EntitySystem
{
    /// <summary>How many lie in the Reliquary each round, and how many in their own chapels.</summary>
    private const int InCases = 2, InChapels = 2;

    /// <summary>Tiles from which one of the Shard's people sees somebody take one, and what that is worth to the garrison.</summary>
    private const float SeesThief = 14f, Theft = 5f;

    /// <summary>What each of them strikes with the bell, wherever it is, and how far off that is heard.</summary>
    private static readonly SoundSpecifier Note = new SoundPathSpecifier("/Audio/_WG/Cathedral/Shard/relic.ogg", AudioParams.Default.WithVolume(-6f).WithMaxDistance(12f));

    /// <summary>All that may lie there, but the hand, which somebody still has.</summary>
    private static readonly EntProtoId[] Kept =
    {
        "WGRelicTongue", "WGRelicWhistle", "WGRelicNail", "WGRelicReed", "WGRelicShroud", "WGRelicRing", "WGRelicPage",
    };

    [Dependency] private CryoSleepSystem _cryo = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralFacesSystem _faces = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGReliquarySystem _reliquary = default!;

    /// <summary>The kinds there have been this round, whatever became of them.</summary>
    private readonly HashSet<WGRelicKind> _been = new();
    private long _rang = -1;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<CryosleepBeforeMindRemovedEvent>(args => LeaveBehind(args.Cryopod, holder => holder == args.Cryopod || Transform(holder).ParentUid == args.Cryopod));
        // A body whose player has left it for good goes in without the other event.
        SubscribeLocalEvent<CryosleepEnterEvent>(args => LeaveBehind(args.Cryopod, _cryo.WgIsStored));
        SubscribeLocalEvent<WGRelicComponent, GotEquippedHandEvent>(OnTaken);
        SubscribeLocalEvent<WGRelicComponent, MapInitEvent>((ent, ref _) => _been.Add(ent.Comp.Kind));
        InitializePowers();
        InitializeWords();
        InitializeShroud();
        InitializeNail();
    }

    /// <summary>Two lie in the Reliquary and two in the chapels they belong to. Which, is the round's.</summary>
    private void OnBuilt(ref WGCathedralBuiltEvent args)
    {
        var land = args.Ground.Comp;
        var cases = WGCathedralLandSystem.Posts(land, WGCathedralLandSystem.ChurchName, WGCathedralPostKind.Case).ToList();
        var left = Kept.ToList();
        _random.Shuffle(left);

        var shown = 0;
        for (var i = left.Count - 1; i >= 0 && shown < InCases && cases.Count > 0; i--)
        {
            // One stands in the middle for the icon.
            var place = cases[shown == 0 ? 0 : cases.Count - 1];
            if (place.Entity is not { } stood)
                break;

            _reliquary.PutAt(Transform(stood).Coordinates, Lay(left[i], Transform(stood).Coordinates));
            left.RemoveAt(i);
            shown++;
        }

        var kept = 0;
        foreach (var id in left)
        {
            if (kept >= InChapels)
                break;

            if (!_proto.Index(id).TryComp<WGRelicComponent>(out var relic, EntityManager.ComponentFactory) || relic.Chapel is not { } chapel
                || WGCathedralChapelSystem.Places(land, chapel, WGCathedralPostKind.Altar).FirstOrDefault().Entity is not { } altar)
                continue;

            Lay(id, Transform(altar).Coordinates);
            kept++;
        }
    }

    /// <summary>Puts one down where it belongs.</summary>
    public EntityUid Lay(EntProtoId id, EntityCoordinates at)
    {
        var relic = SpawnAtPosition(id, at);
        if (TryComp<WGRelicComponent>(relic, out var comp))
            comp.Home = at;
        return relic;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        Ring(now);
        Answer(now);
        UpdateWhistled(now);
        UpdateNails(now);

        var breath = WGCathedralBreath.Count(now);
        if (_rang == breath || !WGCathedralBreath.Held(WGCathedralBreath.At(now)))
            return;

        _rang = breath;
        var relics = EntityQueryEnumerator<WGRelicComponent>();
        while (relics.MoveNext(out var uid, out var relic))
        {
            _audio.PlayPvs(Note, uid);
            if (relic.Kind == WGRelicKind.Hand)
                Open(uid);
        }
    }

    /// <summary>Whoever carries something, however deep in their bags; null if it lies about.</summary>
    private EntityUid? Holder(EntityUid uid)
    {
        for (var up = Transform(uid).ParentUid; up.IsValid(); up = Transform(up).ParentUid)
        {
            if (HasComp<MobStateComponent>(up))
                return up;
        }

        return null;
    }

    /// <summary>What somebody has in one of their hands of a kind.</summary>
    private Entity<WGRelicComponent>? Held(EntityUid mob, WGRelicKind kind)
    {
        foreach (var held in _hands.EnumerateHeld(mob))
        {
            if (TryComp<WGRelicComponent>(held, out var relic) && relic.Kind == kind)
                return (held, relic);
        }

        return null;
    }

    private void OnTaken(Entity<WGRelicComponent> ent, ref GotEquippedHandEvent args)
    {
        if (ent.Comp.Taken)
            return;

        ent.Comp.Taken = true;
        if (!HasComp<WGCathedralVisitorComponent>(args.User))
            return;

        _news.Heard(args.User, WGSuspicion.Most, SeesThief);
        _garrison.Noise(args.User, Theft);
        _faces.Count(args.User, WGFaceTally.Relic);
        var taken = new WGRelicTakenEvent(ent, args.User);
        RaiseLocalEvent(ref taken);
    }

    /// <summary>Whatever of them is still on the world as it sinks, and in nobody's hands, is back in its place.</summary>
    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase != WGCathedralPhase.Under || args.From == WGCathedralPhase.Tolling)
            return;

        foreach (var (uid, relic) in All())
        {
            if (_world.OnWorld(Transform(uid).MapUid) && Holder(uid) is not { } && !HasComp<WGDrivenNailComponent>(uid))
                GoHome((uid, relic));
        }
    }

    /// <summary>Nobody takes one with them into cryo. One that belongs nowhere is left at the pod.</summary>
    private void LeaveBehind(EntityUid pod, Func<EntityUid, bool> gone)
    {
        foreach (var (uid, relic) in All())
        {
            if (Holder(uid) is not { } holder || !gone(holder))
                continue;

            if (relic.Home != null)
            {
                GoHome((uid, relic));
                continue;
            }

            _containers.TryRemoveFromContainer(uid, true);
            _transform.SetCoordinates(uid, Transform(pod).Coordinates);
        }
    }

    /// <summary>Whether there is one of a kind already, or was this round. There is never another.</summary>
    public bool Exists(WGRelicKind kind) => _been.Contains(kind);

    /// <summary>Those that lie nowhere this round.</summary>
    public List<EntProtoId> Spare() => Kept.Where(id => _proto.Index(id).TryComp<WGRelicComponent>(out var relic, EntityManager.ComponentFactory) && !Exists(relic.Kind)).ToList();

    /// <summary>Hands one that lies where it belongs to somebody who has paid for it, so that nobody misses it.</summary>
    public void Give(Entity<WGRelicComponent> relic, EntityUid to)
    {
        relic.Comp.Taken = true;
        _hands.PickupOrDrop(to, relic);
    }

    /// <summary>Those that nobody has taken from where they belong.</summary>
    public List<Entity<WGRelicComponent>> Lying() => All().Where(relic => !relic.Comp.Taken && relic.Comp.Home != null).ToList();

    /// <summary>Every one there is, also on a ship or a station in stasis.</summary>
    private List<Entity<WGRelicComponent>> All()
    {
        var all = new List<Entity<WGRelicComponent>>();
        var relics = AllEntityQuery<WGRelicComponent>();
        while (relics.MoveNext(out var uid, out var relic))
        {
            all.Add((uid, relic));
        }

        return all;
    }

    private void GoHome(Entity<WGRelicComponent> ent)
    {
        if (ent.Comp.Home is not { } home || !home.IsValid(EntityManager))
            return;

        _containers.TryRemoveFromContainer(ent.Owner, true);
        if (!_reliquary.PutAt(home, ent))
            _transform.SetCoordinates(ent, home);
        ent.Comp.Taken = false;
    }

    /// <summary>Where the relics that are out in the sector lie, and how much each counts for as the Shard looks for a place to rise.</summary>
    public List<(Vector2 At, float Weight)> Pulls()
    {
        var pulls = new List<(Vector2, float)>();
        foreach (var (uid, relic) in All())
        {
            if (!_world.OnWorld(Transform(uid).MapUid) && _world.SectorPosition(uid) is { } at)
                pulls.Add((at, relic.Pull));
        }

        return pulls;
    }
}

/// <summary>Raised broadcast when a visitor takes a relic from where it was kept.</summary>
[ByRefEvent]
public readonly record struct WGRelicTakenEvent(EntityUid Relic, EntityUid By);
