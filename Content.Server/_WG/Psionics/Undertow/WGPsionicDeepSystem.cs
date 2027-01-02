using System.Numerics;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Psionics.Hooks;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Crescent.SpaceBiomes;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Atmos;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Undertow;

/// <summary>
/// The Deep: a pocket of pure Undertow on a map of its own, made the first time it is needed in a round. Each exile
/// gets an island of their own, far from any other, and is brought back where they stood.
/// </summary>
public sealed partial class WGPsionicDeepSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGGridStasisSystem _stasis = default!;

    /// <summary>The Deep's floor. Lay it with <see cref="DeepTile"/> so the hexes line up.</summary>
    public const string FloorTile = "WGPsionicDeepFloor";

    private const string Edge = "WGPsionicDeepEdge";

    /// <summary>
    /// The Deep's light: dim and cold, enough to see your own hands and the hexes underfoot. A map's light is read
    /// as a screen colour, so about a third of full light reaches the floor.
    /// </summary>
    private static readonly Color Light = Color.FromHex("#8294b3");

    /// <summary>Tiles across one island, its invisible rim included.</summary>
    private const int Island = 13;

    /// <summary>How far apart the islands lie, so nobody on one ever sees another.</summary>
    private const float Spacing = 500f;

    /// <summary>The hex pattern repeats every two tiles across and three up.</summary>
    public const int PatternX = 2;
    public const int PatternY = 3;

    private EntityUid? _deepMap;
    private MapId _deepMapId = MapId.Nullspace;
    private readonly Dictionary<int, EntityUid> _islands = new();
    private readonly HashSet<int> _used = new();
    private readonly List<EntityUid> _recall = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicDeepIslandComponent, MassDataChangedEvent>(OnIslandMass, after: new[] { typeof(AutomaticAtmosSystem) });
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _deepMap = null;
            _deepMapId = MapId.Nullspace;
            _islands.Clear();
            _used.Clear();
        });
    }

    /// <summary>
    /// A grid this size is given air of its own to hold, which starts empty. An island holds none, so whoever stands
    /// on it breathes the map's.
    /// </summary>
    private void OnIslandMass(Entity<WGPsionicDeepIslandComponent> ent, ref MassDataChangedEvent args)
    {
        RemComp<GridAtmosphereComponent>(ent);
    }

    /// <summary>The Deep's map, once it has been made this round.</summary>
    public EntityUid? DeepMap => _deepMap is { } map && !TerminatingOrDeleted(map) ? map : null;

    /// <summary>Whether someone is in the Deep right now.</summary>
    public bool IsInDeep(EntityUid who)
    {
        return HasComp<WGPsionicExileComponent>(who);
    }

    /// <summary>The Deep's floor tile for this spot, with the variant that keeps the hex lattice whole.</summary>
    public Tile DeepTile(Vector2i at)
    {
        var x = ((at.X % PatternX) + PatternX) % PatternX;
        var y = ((at.Y % PatternY) + PatternY) % PatternY;
        return new Tile(_tiles[FloorTile].TileId, 0, (byte) (x + PatternX * y));
    }

    /// <summary>
    /// Sends someone to the Deep for this long, alone on an island of their own, and brings them back where they
    /// stood, knocked down. False if they can't be sent.
    /// </summary>
    public bool Exile(EntityUid who, TimeSpan time)
    {
        if (TerminatingOrDeleted(who) || IsInDeep(who) || _bodies.IsDead(who))
            return false;

        // Somebody on their way to the other server is out of play, and sent away now there would be two of them.
        if (Paused(who))
            return false;

        var xform = Transform(who);
        if (xform.MapID == MapId.Nullspace || xform.MapUid == DeepMap)
            return false;

        var point = _transform.GetMapCoordinates(who, xform);
        var from = xform.GridUid is { } grid ? _transform.ToCoordinates(grid, point) : _transform.ToCoordinates(point);

        if (TryComp<BuckleComponent>(who, out var buckle) && buckle.Buckled)
            _buckle.TryUnbuckle((who, buckle), null, false);
        if (TryComp<PullableComponent>(who, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(who, pullable);
        if (TryComp<PullerComponent>(who, out var puller) && puller.Pulling is { } pulled && TryComp<PullableComponent>(pulled, out var theirs))
            _pulling.TryStopPull(pulled, theirs);

        // Nobody stays sunk on the way down.
        RemComp<WGPsionicSunkComponent>(who);

        var slot = 0;
        while (_used.Contains(slot))
            slot++;

        var island = EnsureIsland(slot);
        _used.Add(slot);

        var exile = EnsureComp<WGPsionicExileComponent>(who);
        exile.From = from;
        exile.FromMap = point;
        exile.Until = _timing.CurTime + time;
        exile.Slot = slot;
        exile.HadPlayer = HasComp<ActorComponent>(who);

        _transform.SetCoordinates(who, new EntityCoordinates(island, new Vector2(Island / 2f, Island / 2f)));
        _popup.PopupEntity(Loc.GetString("wg-psionics-deep-arrive"), who, who, PopupType.LargeCaution);
        return true;
    }

    /// <summary>Brings someone back from the Deep now, where they stood or on the nearest free tile, knocked down.</summary>
    public void Recall(EntityUid who)
    {
        if (!TryComp<WGPsionicExileComponent>(who, out var exile))
            return;

        var from = exile.From;
        var fromMap = exile.FromMap;
        _used.Remove(exile.Slot);
        RemComp<WGPsionicExileComponent>(who);

        EntityCoordinates to;
        if (from.IsValid(EntityManager))
            to = from;
        else if (_map.MapExists(fromMap.MapId))
            to = _transform.ToCoordinates(fromMap);
        else
        {
            Log.Warning($"Nowhere to bring {ToPrettyString(who)} back to from the Deep.");
            return;
        }

        _transform.SetCoordinates(who, to);
        FreeTile(who);
        _stun.TryKnockdown(who, TimeSpan.FromSeconds(_cfg.GetCVar(WGPsionicUndertowCVars.DeepKnockdown)), true);
        _popup.PopupEntity(Loc.GetString("wg-psionics-deep-return"), who, who, PopupType.LargeCaution);
        var ev = new WGPsionicDeepReturnedEvent(who);
        RaiseLocalEvent(who, ref ev);
    }

    /// <summary>If something solid now stands where they stood, the nearest open tile.</summary>
    private void FreeTile(EntityUid who)
    {
        var xform = Transform(who);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var here = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        if (!_turf.IsTileBlocked(gridUid, here, CollisionGroup.MobMask, grid))
            return;

        for (var radius = 1; radius <= 6; radius++)
        {
            for (var x = -radius; x <= radius; x++)
            {
                for (var y = -radius; y <= radius; y++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != radius)
                        continue;

                    var tile = here + new Vector2i(x, y);
                    if (!_map.TryGetTileRef(gridUid, grid, tile, out var tileRef)
                        || tileRef.Tile.IsEmpty
                        || _turf.IsTileBlocked(gridUid, tile, CollisionGroup.MobMask, grid))
                        continue;

                    _transform.SetCoordinates(who, _map.GridTileToLocal(gridUid, grid, tile));
                    return;
                }
            }
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _recall.Clear();
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionicExileComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var exile, out var xform))
        {
            // Carried off by an admin: no longer held.
            if (xform.MapUid != DeepMap)
            {
                _used.Remove(exile.Slot);
                RemCompDeferred<WGPsionicExileComponent>(uid);
                continue;
            }

            // Time up, dead, ghosted or gone: home first.
            if (now >= exile.Until || _bodies.IsDead(uid) || exile.HadPlayer && !HasComp<ActorComponent>(uid))
                _recall.Add(uid);
        }

        foreach (var uid in _recall)
            Recall(uid);
    }

    // The place.

    private EntityUid EnsureDeep()
    {
        if (DeepMap is { } made)
            return made;

        var mapUid = _map.CreateMap(out var mapId);
        _meta.SetEntityName(mapUid, Loc.GetString("wg-psionics-deep-name"));
        EnsureComp<WGPsionicDeepMapComponent>(mapUid);
        _map.SetAmbientLight(mapId, Light);

        // The air belongs to the place, not to an island: still, the same everywhere, and nothing can vent it.
        var moles = new float[Atmospherics.AdjustedNumberOfGases];
        moles[(int) Gas.Oxygen] = Atmospherics.OxygenMolesStandard;
        moles[(int) Gas.Nitrogen] = Atmospherics.NitrogenMolesStandard;
        _atmos.SetMapAtmosphere(mapUid, false, new GasMixture(moles, Atmospherics.T20C));
        _deepMap = mapUid;
        _deepMapId = mapId;
        _islands.Clear();
        Log.Info("The Deep was made.");
        return mapUid;
    }

    private EntityUid EnsureIsland(int slot)
    {
        EnsureDeep();
        if (_islands.TryGetValue(slot, out var existing) && !TerminatingOrDeleted(existing))
            return existing;

        var gridEnt = _map.CreateGridEntity(_deepMapId);
        var grid = gridEnt.Owner;
        _meta.SetEntityName(grid, Loc.GetString("wg-psionics-deep-name"));
        EnsureComp<WGPsionicDeepIslandComponent>(grid);
        _transform.SetWorldPosition(grid, new Vector2(slot * Spacing, 0f));

        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < Island; x++)
        {
            for (var y = 0; y < Island; y++)
            {
                var at = new Vector2i(x, y);
                tiles.Add((at, DeepTile(at)));
            }
        }

        _map.SetTiles(grid, gridEnt.Comp, tiles);

        // Every new grid is given a roof, and a roof keeps the map's light off its floor: the Deep would be black.
        RemComp<ImplicitRoofComponent>(grid);

        // Something to stand on, and it is never tidied away.
        var gravity = EnsureComp<GravityComponent>(grid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(grid, gravity);
        EnsureComp<CleanupImmuneComponent>(grid);

        // Nor put to sleep: a creature sent here while it slept would be paused with it, and never brought back.
        _stasis.Pin(grid, "deep");

        // Without a name of its own the place would be announced as uncharted space.
        var biome = EnsureComp<SpaceBiomeSourceComponent>(grid);
        biome.Id = WGPsionicDeepMapComponent.Biome;
        biome.SwapDistance = null;
        biome.Priority = 100f;
        Dirty(grid, biome);

        for (var x = 0; x < Island; x++)
        {
            for (var y = 0; y < Island; y++)
            {
                if (x == 0 || y == 0 || x == Island - 1 || y == Island - 1)
                    SpawnAttachedTo(Edge, _map.GridTileToLocal(grid, gridEnt.Comp, new Vector2i(x, y)));
            }
        }

        _islands[slot] = grid;
        return grid;
    }
}

/// <summary>Someone held in the Deep, and where they go back to.</summary>
[RegisterComponent]
public sealed partial class WGPsionicExileComponent : Component
{
    [ViewVariables]
    public EntityCoordinates From;

    /// <summary>Where they stood on the map, if what they stood on is gone.</summary>
    [ViewVariables]
    public MapCoordinates FromMap;

    [ViewVariables]
    public TimeSpan Until;

    [ViewVariables]
    public int Slot;

    /// <summary>Whether a player was in the body when it was sent; if they leave it, it comes home.</summary>
    [ViewVariables]
    public bool HadPlayer;
}

/// <summary>One island of the Deep.</summary>
[RegisterComponent]
public sealed partial class WGPsionicDeepIslandComponent : Component;

/// <summary>Raised on someone who has just come back from the Deep.</summary>
[ByRefEvent]
public readonly record struct WGPsionicDeepReturnedEvent(EntityUid Who);
