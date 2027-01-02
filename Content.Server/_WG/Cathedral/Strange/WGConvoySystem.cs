using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.World;
using Content.Server.Popups;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>On each hull of the Convoy.</summary>
[RegisterComponent, Access(typeof(WGConvoySystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGConvoyShipComponent : Component
{
    /// <summary>Its place in the line, from 0 at the head.</summary>
    [ViewVariables]
    public int Number;

    /// <summary>Which way it faces as it was built, in quarter turns from the south.</summary>
    [ViewVariables]
    public int Faces;
}

/// <summary>The Convoy: five dead hulls on a loop round the world. They move together when nobody near can see, with whoever is aboard.</summary>
public sealed partial class WGConvoySystem : EntitySystem
{
    /// <summary>Tiles from a hull within which somebody on the ground would see it go.</summary>
    private const float Seen = 16f;

    /// <summary>How often they go on, and how long there is between the making of one and the next.</summary>
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(20), MakesEvery = TimeSpan.FromSeconds(3);

    /// <summary>The hulls, from the head of the line. None is longer or wider than the ground that the plan has for it.</summary>
    public static readonly ProtoId<VesselPrototype>[] Hulls = { "Pebble", "Bucket", "Gadfly", "Hunter", "Bucket" };

    private static readonly EntProtoId Page = "Paper";
    private static readonly SoundSpecifier Goes = new SoundPathSpecifier("/Audio/_WG/Cathedral/Shard/creak_2.ogg", AudioParams.Default.WithVolume(-3f));

    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGMirrorDockSystem _wrecks = default!;

    private readonly List<Entity<MapGridComponent>> _line = new();
    private List<Entity<MapGridComponent>> _met = new();

    /// <summary>Those that have yet to follow the head of the line to its new stop. One goes each tick, as moving a hull is dear.</summary>
    private readonly Queue<Entity<MapGridComponent>> _going = new();

    /// <summary>The ground they are on, where they stop on it, and the stop that the head of the line is at.</summary>
    private EntityUid? _ground;
    private List<WGConvoyStop> _way = new();
    private Vector2 _origin;
    private int _at, _made;
    private WGWreckInMaking? _making;
    private TimeSpan _next;

    /// <summary>The hulls there are, from the head of the line.</summary>
    public IReadOnlyList<Entity<MapGridComponent>> Line => _line;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Forget());
    }

    private void Forget()
    {
        if (_making is { } wreck)
            _wrecks.Drop(wreck);

        (_ground, _way, _at, _made, _making) = (null, new List<WGConvoyStop>(), 0, 0, null);
        _line.Clear();
        _going.Clear();
    }

    private void OnBuilt(ref WGCathedralBuiltEvent args)
    {
        if (args.Ground.Comp.Plan is { Convoy.Count: > 0 } plan)
            SetOut(args.Ground, args.Ground.Comp.Origin, plan.Convoy);
    }

    /// <summary>Has them go round and round by these stops, from a point of the ground.</summary>
    public void SetOut(EntityUid ground, Vector2 origin, List<WGConvoyStop> way)
    {
        Forget();
        (_ground, _origin, _way) = (ground, origin, way);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_going.TryDequeue(out var ship))
        {
            Follow(ship);
            return;
        }

        var now = _timing.CurTime;
        if (now < _next || _ground is not { } ground || _way.Count == 0)
            return;

        if (TerminatingOrDeleted(ground))
        {
            Forget();
            return;
        }

        if (_made < Hulls.Length)
        {
            _making ??= _wrecks.Begin(Hulls[_made]);
            if (_making is { Ready: false, Failed: false })
                return;

            Make(ground, _made++, _making);
            _making = null;
            _next = now + MakesEvery;
            return;
        }

        _next = WGCathedralTurns.Next(now, Every);
        if (_world.Present().Any())
            SetOff();
    }

    private void Make(EntityUid ground, int number, WGWreckInMaking wreck)
    {
        if (!wreck.Ready || TerminatingOrDeleted(wreck.Ship))
            return;

        var stop = WGCathedralPlanner.Line(_way, _at, Hulls.Length)[number];
        var faces = Faces(wreck.Ship.Comp.LocalAABB, wreck.Helms);
        _wrecks.PutDown(wreck, At(ground, stop), Turn(faces, stop));
        var comp = EnsureComp<WGConvoyShipComponent>(wreck.Ship);
        (comp.Number, comp.Faces) = (number, faces);
        _meta.SetEntityName(wreck.Ship, Loc.GetString("wg-cathedral-convoy-name"));
        _line.Add(wreck.Ship);

        var page = SpawnAttachedTo(Page, wreck.Helms.Count > 0 ? wreck.Helms[0] : new EntityCoordinates(wreck.Ship, wreck.Ship.Comp.LocalAABB.Center));
        _meta.SetEntityName(page, Loc.GetString("wg-cathedral-mirror-log"));
        _paper.SetContent((page, Comp<PaperComponent>(page)), Loc.GetString($"wg-cathedral-convoy-page-{number + 1}"));
    }

    /// <summary>Which way a hull faces: along her length, toward whichever end her helm is at.</summary>
    private static int Faces(Box2 hull, List<EntityCoordinates> helms)
    {
        var helm = helms.Count > 0 ? helms[0].Position - hull.Center : Vector2.UnitY;
        return hull.Height >= hull.Width ? helm.Y >= 0f ? 2 : 0 : helm.X >= 0f ? 1 : 3;
    }

    private static Angle Turn(int faces, WGConvoyStop stop) => Angle.FromDegrees(90 * (stop.Quarter - faces));

    private EntityCoordinates At(EntityUid ground, WGConvoyStop stop) => new(ground, _origin + stop.At + new Vector2(0.5f, 0.5f));

    /// <summary>Takes them all one stop further at once, if nobody would see it and nothing is in the way. Whether it did.</summary>
    public bool GoOn()
    {
        if (!SetOff())
            return false;

        while (_going.TryDequeue(out var ship))
        {
            Follow(ship);
        }

        return true;
    }

    /// <summary>Has them all go one stop further, one after the other. Whether they can.</summary>
    private bool SetOff()
    {
        _going.Clear();
        _line.RemoveAll(ship => TerminatingOrDeleted(ship));
        if (_ground is not { } ground || _line.Count == 0)
            return false;

        var map = Transform(ground).MapID;
        var eyes = _world.Present().Where(visitor => !HasComp<GhostComponent>(visitor.Mob)).Select(visitor => Transform(visitor.Outside)).Where(xform => xform.MapID == map && !HasComp<WGConvoyShipComponent>(xform.GridUid))
            .Select(xform => _transform.GetWorldPosition(xform)).ToList();
        var line = WGCathedralPlanner.Line(_way, _at + 1, Hulls.Length);
        foreach (var ship in _line)
        {
            var next = line[Comp<WGConvoyShipComponent>(ship).Number];
            var there = Box2.CenteredAround(_transform.ToMapCoordinates(At(ground, next)).Position, WGCathedralPlanner.Room(next).Size);
            var here = _transform.GetWorldMatrix(ship).TransformBox(ship.Comp.LocalAABB);
            if (eyes.Any(eye => here.Enlarged(Seen).Contains(eye) || there.Enlarged(Seen).Contains(eye)))
                return false;

            // Somebody has set down on their way: they wait.
            _met.Clear();
            _maps.FindGridsIntersecting(map, there, ref _met, approx: true, includeMap: false);
            if (_met.Any(grid => grid.Owner != ground && !HasComp<WGConvoyShipComponent>(grid)))
                return false;
        }

        _at = (_at + 1) % _way.Count;
        foreach (var ship in _line)
        {
            _going.Enqueue(ship);
        }

        return true;
    }

    /// <summary>Brings one hull up to its place in the line, and tells whoever is aboard.</summary>
    private void Follow(Entity<MapGridComponent> ship)
    {
        if (TerminatingOrDeleted(ship) || _ground is not { } ground || TerminatingOrDeleted(ground))
            return;

        var comp = Comp<WGConvoyShipComponent>(ship);
        var stop = WGCathedralPlanner.Line(_way, _at, Hulls.Length)[comp.Number];
        _wrecks.Put(ship, At(ground, stop), Turn(comp.Faces, stop));
        foreach (var (_, mob) in _world.Visitors())
        {
            if (Transform(mob).GridUid != ship.Owner)
                continue;

            _popup.PopupEntity(Loc.GetString("wg-cathedral-convoy-goes"), mob, mob, PopupType.Small);
            _audio.PlayGlobal(Goes, mob);
        }
    }
}
