using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server._FarHorizons.StarSystem;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.JoinQueue;
using Content.Server._WG.Lattice;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Server._WG.Rests;
using Content.Server.GameTicking;
using Content.Server.RoundEnd;
using Content.Server.Shuttles.Events;
using Content.Shared._Mono.ForceParent;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.World;

/// <summary>The Shard as a world: its gate in the Coda and who may pass (Rift), and its rising and sinking (Rising). There is one a round.</summary>
public sealed partial class WGCathedralWorldSystem : EntitySystem
{
    public const string GatePrototype = "WGCathedralGate";

    private static readonly ProtoId<WGCathedralPrototype> Shard = "WGCathedral";

    [Dependency] private ForceParentSystem _forceParent = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StarSystemMapSystem _stars = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralSystem _rites = default!;
    [Dependency] private WGRelicSystem _relics = default!;
    [Dependency] private WGEncounterSchedulerSystem _encounters = default!;
    [Dependency] private WGLatticeSystem _lattice = default!;
    [Dependency] private WGPlanetNetworkSystem _networks = default!;
    [Dependency] private WGPlanetPreloadSystem _preload = default!;
    [Dependency] private WGPlanetRegistrySystem _planets = default!;
    [Dependency] private WGRestSystem _rests = default!;
    [Dependency] private WGSeatSystem _seats = default!;

    private TimeSpan _nextLook;

    /// <summary>Whether it gets its gate and rises by itself, or only by an admin's hand.</summary>
    public bool Enabled => _config.GetCVar(WGCathedralCVars.Enabled);

    /// <summary>How the round's Shard behaves; as the usual one does while it has no gate.</summary>
    public WGCathedralPrototype Rules => _proto.Index(TryGetWorld(out var world) ? world.Value.Comp.Cathedral : Shard);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => ForgetVisitors());
        SubscribeLocalEvent<WGCathedralRiftComponent, WGRiftAttemptEvent>(OnRiftAttempt);
        SubscribeLocalEvent<WGCathedralRiftComponent, WGRiftCarriedEvent>(OnRiftCarried);
        // Broadcast, so it sits beside the Rests' own for the pocket.
        SubscribeLocalEvent<ConsoleFTLAttemptEvent>(OnFtlAttempt);
    }

    /// <summary>No drive works in the Shard's orbit either: a ship goes back up and out by the rift, or down to the sector while it is up.</summary>
    private void OnFtlAttempt(ref ConsoleFTLAttemptEvent args)
    {
        if (args.Cancelled || !OnWorld(Transform(args.Uid).MapUid))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString("wg-cathedral-ftl-dead");
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now >= _nextLook)
        {
            _nextLook = now + TimeSpan.FromSeconds(10);
            PlaceMissing();
        }

        if (!TryGetWorld(out var world))
            return;

        Step(world.Value, now);
        CountVisitors(world.Value, now);
    }

    /// <summary>The Shard, wherever it is; false before its gate has been placed.</summary>
    public bool TryGetWorld([NotNullWhen(true)] out Entity<WGCathedralWorldComponent>? world)
    {
        var gates = EntityQueryEnumerator<WGCathedralWorldComponent>();
        while (gates.MoveNext(out var uid, out var comp))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            world = (uid, comp);
            return true;
        }

        world = null;
        return false;
    }

    /// <summary>Whether a map is one of the Shard's own levels: its ground, its sky, its orbit or its crypts.</summary>
    public bool OnWorld(EntityUid? map)
    {
        // Its levels say so themselves once the land is laid, gate or no gate.
        return map is { } level && (HasComp<WGCathedralLayerComponent>(level) || TryComp<WGPlanetLayerComponent>(level, out var layer)
            && TryGetWorld(out var world) && world.Value.Comp.Network is { } network && layer.Network == GetNetEntity(network));
    }

    /// <summary>The sector a map belongs to: itself, or the gate's for the Shard's pocket and each of its levels.</summary>
    public EntityUid? SectorOf(EntityUid? map)
    {
        if (map is not { } level || HasComp<WGLatticeFieldComponent>(level) || !TryGetWorld(out var world))
            return map;

        var pocket = world.Value.Comp.PocketBody is { } body && !TerminatingOrDeleted(body) ? Transform(body).MapUid : null;
        return level == pocket || OnWorld(level) ? world.Value.Comp.Sector : map;
    }

    /// <summary>The Shard's ground, once it has been made.</summary>
    public bool TryGetGround([NotNullWhen(true)] out Entity<WGCathedralLandComponent>? ground)
    {
        var grounds = EntityQueryEnumerator<WGCathedralLandComponent, WGCathedralLayerComponent>();
        while (grounds.MoveNext(out var uid, out var land, out var layer))
        {
            if (!layer.Ground || TerminatingOrDeleted(uid))
                continue;

            ground = (uid, land);
            return true;
        }

        ground = null;
        return false;
    }

    /// <summary>Every player on any level of the Shard, but for those inside a vehicle there.</summary>
    public IEnumerable<(ICommonSession Session, EntityUid Mob)> Visitors()
    {
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } mob && OnWorld(Transform(mob).MapUid))
                yield return (session, mob);
        }
    }

    /// <summary>Every player on any level of the Shard, and what they are to anybody out there: themselves, or the vehicle they are in.</summary>
    public IEnumerable<(ICommonSession Session, EntityUid Mob, EntityUid Outside)> Present()
    {
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } mob && Outside(mob) is var outside && OnWorld(Transform(outside).MapUid))
                yield return (session, mob, outside);
        }
    }

    /// <summary>How many living players are on the Shard who aren't of the Choir.</summary>
    public int Crowd()
    {
        if (TryGetWorld(out var world) && world.Value.Comp.Crowd is { } set)
            return set;

        return Present().Count(one => _mobs.IsAlive(one.Mob) && !Belongs(one.Mob));
    }

    /// <summary>How many players have a body.</summary>
    public int InPlay()
    {
        return TryGetWorld(out var world) && world.Value.Comp.Crowd is { } set ? set : _seats.InPlay;
    }

    /// <summary>Somebody, or the vehicle they are in, whose inside is a map of its own.</summary>
    public EntityUid Outside(EntityUid mob)
    {
        return TryComp<VehicleInteriorOccupantComponent>(mob, out var inside) && Exists(inside.Vehicle) ? inside.Vehicle : mob;
    }

    /// <summary>Where something is in the Shard's sector: its own place on the sector map, or that of the world it is on. Null anywhere else.</summary>
    public Vector2? SectorPosition(EntityUid uid)
    {
        if (!TryGetWorld(out var world))
            return null;

        var xform = Transform(uid);
        if (xform.MapUid == world.Value.Comp.Sector)
            return _transform.GetWorldPosition(xform);

        if (!TryComp<WGPlanetLayerComponent>(xform.MapUid, out var layer) || !TryGetEntity(layer.Network, out var network)
            || CompOrNull<WGPlanetNetworkComponent>(network)?.Planet is not { } body || TerminatingOrDeleted(body)
            || Transform(body).MapUid != world.Value.Comp.Sector)
            return null;

        return _transform.GetWorldPosition(body);
    }

    /// <summary>Places the round's one gate, in the first sector with a Lattice whose Rests have found their places.</summary>
    private void PlaceMissing()
    {
        if (_ticker.RunLevel != GameRunLevel.InRound || !Enabled || !_config.GetCVar(PlanetCVars.PlanetNetworks) || TryGetWorld(out _))
            return;

        var fields = EntityQueryEnumerator<WGLatticeFieldComponent>();
        while (fields.MoveNext(out var map, out _))
        {
            if (!_rests.Settled(map))
                continue;

            PlaceGate(map);
            return;
        }
    }

    /// <summary>Places the gate in the deep Coda, clear of Rests and grids where possible.</summary>
    public Entity<WGCathedralWorldComponent> PlaceGate(EntityUid map)
    {
        var proto = _proto.Index(Shard);
        var rests = _rests.RestsOn(map, true);
        var best = Vector2.Zero;
        var most = -1f;
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var at = _random.NextAngle().ToVec() * _random.NextFloat(proto.GateNearest, proto.GateFarthest);
            if (_rests.Clear(map, at, rests, proto.GateFromRests, proto.GateFromGrids))
                return OpenGate(map, at);

            var nearest = float.MaxValue;
            foreach (var rest in rests)
            {
                nearest = MathF.Min(nearest, (rest.Position - at).Length());
            }

            if (nearest <= most)
                continue;

            most = nearest;
            best = at;
        }

        Log.Warning($"Found no clear place for the Shard's gate on {ToPrettyString(map)}; it stands {most:0} m from a Rest.");
        return OpenGate(map, best);
    }

    /// <summary>Opens the gate at a point of a sector, and starts its clock.</summary>
    public Entity<WGCathedralWorldComponent> OpenGate(EntityUid map, Vector2 at)
    {
        var gate = SpawnAttachedTo(GatePrototype, new EntityCoordinates(map, at));
        _forceParent.SetForceParent(gate, new EntityCoordinates(map, at));
        var world = Comp<WGCathedralWorldComponent>(gate);
        var proto = _proto.Index(world.Cathedral);
        world.Sector = map;
        world.Rift = _rests.OpenRift(new MapCoordinates(at, Comp<MapComponent>(map).MapId), gate, false, proto.Pocket);
        // It asks nothing. It looks at who is flying.
        Comp<WGRiftComponent>(world.Rift).Toll = null;
        EnsureComp<WGCathedralRiftComponent>(world.Rift).Gate = gate;

        // The first wait is counted from the start of the round, not from here.
        var now = _timing.CurTime;
        var wait = WGCathedralClock.Wait(proto, 0, 0) - _ticker.RoundDuration();
        world.Next = WGCathedralClock.OnStroke(now + (wait > TimeSpan.Zero ? wait : TimeSpan.Zero));
        Log.Info($"The Shard's gate stands at {at} on {ToPrettyString(map)}; it first tolls at {world.Next}.");
        return (gate, world);
    }
}
