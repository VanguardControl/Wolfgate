using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Caverns;
using Content.Server._WG.Folding;
using Content.Server._WG.Foraging;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Atmosphere;
using Content.Server._WG.Planets.Bounds;
using Content.Server.Parallax;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Planets;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>Builds the Shard: draws the plan, lays the ground and crypts before the world forms, and places the buildings after.</summary>
public sealed partial class WGCathedralLandSystem : EntitySystem
{
    /// <summary>Tiles laid in one call; the wait between calls keeps a tick inside the generation budget.</summary>
    private const int Batch = 768;

    /// <summary>How long after the world is made its walls are looked over for what can be put away.</summary>
    private static readonly TimeSpan FoldAfter = TimeSpan.FromSeconds(20);

    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private TileSystem _tile = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGFoldSystem _fold = default!;
    [Dependency] private WGPlanetNetworkSystem _networks = default!;
    [Dependency] private WGPlanetPreloadSystem _preload = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPlanetNetworkBuiltEvent>(OnNetworkBuilt, after: new[] { typeof(WGPlanetBoundsSystem) });
        // Before the cavern mouths and the sites, which then keep off the tiles laid here.
        SubscribeLocalEvent<WGPlanetPreloadStartingEvent>(OnPreloadStarting,
            before: new[] { typeof(WGCavernMouthSystem), typeof(WGPlanetPoiSystem) });
        SubscribeLocalEvent<WGPlanetPreloadedEvent>(OnPreloaded);
        SubscribeLocalEvent<WGTerrainOpenTilesEvent>(OnTerrainOpenTiles);
    }

    /// <summary>Everything the plan and the buildings lay is open ground: a church holds no air of its own.</summary>
    private void OnTerrainOpenTiles(ref WGTerrainOpenTilesEvent args)
    {
        if (!TryComp<WGCathedralLandComponent>(args.Map, out var land))
            return;

        foreach (var tile in land.Tiles.Values.Concat(land.OpenTiles))
        {
            args.Tiles.Add(tile);
        }
    }

    /// <summary>Tells every level where the church is, and makes the crypts the Choir's own as the rest of the world is.</summary>
    private void OnNetworkBuilt(ref WGPlanetNetworkBuiltEvent args)
    {
        if (!TryComp<WGCathedralLandComponent>(args.Ground, out var land) || !TryComp<WGPlanetNetworkComponent>(args.Network, out var network))
            return;

        // Every shadow here points at the church, and each client turns its own.
        RemComp<SunShadowCycleComponent>(args.Ground);
        EnsureComp<SunShadowComponent>(args.Ground);

        land.Below = args.Lower.Count > 0 ? args.Lower[0] : null;
        foreach (var level in network.Layers.Concat(args.Lower))
        {
            var layer = EnsureComp<WGCathedralLayerComponent>(level);
            layer.Centre = Middle(network.Centre) + new Vector2(0.5f, 0.5f);
            layer.Radius = CompOrNull<WGPlanetBoundsComponent>(args.Ground)?.Radius ?? args.Surface.Radius;
            layer.Ground = level == args.Ground;
            layer.Under = args.Lower.Contains(level);
            Dirty(level, layer);
            EnsureComp<WGBarrenGroundComponent>(level);
        }

        foreach (var level in args.Lower)
        {
            EnsureComp<WGChoirHomeComponent>(level);
        }
    }

    private void OnPreloadStarting(ref WGPlanetPreloadStartingEvent args)
    {
        if (!TryComp<WGCathedralLandComponent>(args.Ground, out var land) || land.Plan != null)
            return;

        land.Begun = true;
        land.Seed ??= _random.Next();
        land.Origin = Middle(args.Centre);
        // What grows comes of the same number as the land.
        if (TryComp<BiomeComponent>(args.Ground, out var biome))
            _biome.SetSeed(args.Ground, biome, land.Seed.Value);

        var laying = LayAsync((args.Ground, land), args.Radius);
        args.Holds.Add(laying);
        args.Claims.Add(laying);
    }

    /// <summary>The plan and what follows from it: the buildings, the tiles of the ground and of the crypts, and those of the ground's that nothing may grow on.</summary>
    private sealed record Drawing(WGCathedralPlan Plan, List<Building> Buildings)
    {
        public readonly Dictionary<Vector2i, Tile> Floors = new();
        public readonly Dictionary<Vector2i, Tile> Crypts = new();
        public readonly List<Vector2i> Bare = new();

        /// <summary>What the plan has and no tile was given for.</summary>
        public readonly HashSet<WGCathedralCell> Missing = new();
    }

    /// <summary>Works out the plan and every tile of it. It takes long, and touches nothing of the game's so that it can be done on another thread.</summary>
    private Drawing Draw(int seed, int radius, WGCathedralMaps maps, Dictionary<WGCathedralCell, ContentTileDefinition> tiles, Dictionary<ProtoId<ContentTileDefinition>, ContentTileDefinition> under)
    {
        var plan = WGCathedralPlanner.Plan(seed, radius, maps);
        var drawing = new Drawing(plan, Buildings(plan, maps));
        foreach (var stair in plan.WaysDown)
        {
            drawing.Floors[stair.Tile] = Tile.Empty;
            // A hole has to be pinned, or the biome fills it in; and so has the Convoy's way, or things grow on it.
            drawing.Bare.Add(stair.Tile);
        }

        var third = plan.LongRoad?.Third ?? Vector2i.Zero;
        foreach (var (cell, kind) in plan.Cells)
        {
            // The buildings bring their own.
            if (kind is WGCathedralCell.Hole or WGCathedralCell.Built or WGCathedralCell.Walk)
                continue;

            if (tiles.TryGetValue(kind, out var tile))
                drawing.Floors.TryAdd(cell, Pick(tile, WGLongRoad.Source(cell, third), seed));
            else
                drawing.Missing.Add(kind);
            if (kind == WGCathedralCell.Track)
                drawing.Bare.Add(cell);
        }

        foreach (var building in drawing.Buildings)
        {
            if (building.Below || building.Maps.Ground is not { } bare)
                continue;

            foreach (var cell in Box(building))
            {
                drawing.Floors.TryAdd(cell, Pick(under[bare], cell, seed));
            }
        }

        foreach (var (cell, kind) in plan.Crypts)
        {
            if (kind == WGCathedralCell.Built)
                continue;

            if (tiles.TryGetValue(kind, out var tile))
                drawing.Crypts[cell] = Pick(tile, cell, seed);
            else
                drawing.Missing.Add(kind);
        }

        return drawing;
    }

    /// <summary>Has the plan drawn beside the game and tells every level of it. Null if the world went meanwhile.</summary>
    private async Task<Drawing?> DrawAsync(Entity<WGCathedralLandComponent> ground, float radius)
    {
        var (seed, maps) = (ground.Comp.Seed!.Value, Maps(ground.Comp));
        var tiles = ground.Comp.Tiles.ToDictionary(pair => pair.Key, pair => (ContentTileDefinition) _tiles[pair.Value]);
        var under = _proto.EnumeratePrototypes<WGCathedralBuildingPrototype>().Select(building => building.Ground).OfType<ProtoId<ContentTileDefinition>>().Distinct()
            .ToDictionary(id => id, id => (ContentTileDefinition) _tiles[id]);
        var drawing = Task.Run(() => Draw(seed, (int) radius, maps, tiles, under));
        while (!drawing.IsCompleted)
        {
            await _preload.NextTick();
        }

        var drawn = await drawing;
        if (TerminatingOrDeleted(ground))
            return null;

        if (drawn.Missing.Count > 0)
            Log.Error($"{ToPrettyString(ground)} has no tile for {string.Join(", ", drawn.Missing)}.");

        var plan = drawn.Plan;
        ground.Comp.Plan = plan;
        if (TryComp<BiomeComponent>(ground, out var biome))
        {
            if (plan.LongRoad is { } road)
                _biome.WgRepeat((ground, biome), WGLongRoad.Ground(ground.Comp.Origin, road.Third));

            _networks.CopyRadar((ground, biome));
        }

        var layers = EntityQueryEnumerator<WGCathedralLayerComponent, WGPlanetLayerComponent>();
        var network = CompOrNull<WGPlanetLayerComponent>(ground)?.Network;
        while (layers.MoveNext(out var uid, out var layer, out var planet))
        {
            if (planet.Network != network)
                continue;

            layer.Bearings = plan.Bearings.ToList();
            layer.LongRoad = plan.LongRoad?.Third ?? Vector2i.Zero;
            layer.Radius = radius;
            Dirty(uid, layer);
        }

        return drawn;
    }

    private void OnPreloaded(ref WGPlanetPreloadedEvent args)
    {
        if (TryComp<WGCathedralLandComponent>(args.Ground, out var land) && land is { Plan: not null, Built: false })
            args.Work.Add(BuildAsync((args.Ground, land)));
    }

    /// <summary>Lays the ground, the buildings' floors on it and the crypts under it.</summary>
    private async Task LayAsync(Entity<WGCathedralLandComponent> ground, float radius)
    {
        _preload.ReportProgress(ground, "shard", WGWorldFormingStage.Sites, 0f);
        if (await DrawAsync(ground, radius) is not { } drawn)
            return;

        var buildings = drawn.Buildings;
        Pin(ground, drawn.Bare, ground.Comp.Origin);
        if (!await LayTiles(ground, ground.Comp.Origin, drawn.Floors, ground, 0f, 0.4f))
            return;

        if (ground.Comp.Below is { } below)
        {
            Pin(below, drawn.Crypts.Keys, ground.Comp.Origin);
            if (!await LayTiles(below, ground.Comp.Origin, drawn.Crypts, ground, 0.4f, 0.5f))
                return;
        }

        // The buildings last, over what is under them.
        for (var i = 0; i < buildings.Count; i++)
        {
            if (!await StandAsync(ground, buildings[i]))
                return;

            _preload.ReportProgress(ground, "shard", WGWorldFormingStage.Sites, 0.5f + 0.5f * (i + 1) / buildings.Count);
        }

        Log.Info($"Laid {drawn.Floors.Count} tiles, {drawn.Crypts.Count} below and {buildings.Count} buildings on {ToPrettyString(ground)} (seed {ground.Comp.Seed}).");
    }

    /// <summary>Stands everything the plan has where it goes, once there is ground to stand it on.</summary>
    private async Task BuildAsync(Entity<WGCathedralLandComponent> ground)
    {
        var plan = ground.Comp.Plan!;
        if (ground.Comp.Below is { } below)
        {
            foreach (var (cell, kind) in plan.Crypts)
            {
                if (!ground.Comp.Crypts.TryGetValue(kind, out var wall))
                    continue;

                var at = At(below, ground.Comp, cell);
                if (_fold.Enabled && _fold.IsPlain(wall))
                    _fold.Note(below, wall, at.Position);
                else
                    SpawnAttachedTo(wall, at);

                await _preload.Breathe();
                if (TerminatingOrDeleted(ground) || TerminatingOrDeleted(below))
                    return;
            }

            // Its foot lies away from where it comes out, and it opens the ground over itself.
            foreach (var stair in plan.WaysDown)
            {
                SpawnAttachedTo(ground.Comp.Stairs, At(below, ground.Comp, stair.Tile), rotation: Facing(stair.Tile - stair.Exit));
            }
        }

        foreach (var fitting in plan.Fittings)
        {
            Place(ground.Comp, ground, fitting);
            await _preload.Breathe();
            if (TerminatingOrDeleted(ground))
                return;
        }

        // The clients grow the weeds, and have to know where the plan wants none.
        if (TryComp<BiomeComponent>(ground, out var biome) && TryComp<MapGridComponent>(ground, out var grid))
        {
            foreach (var chunk in _biome.WgPinnedChunks((ground, biome)))
            {
                _biome.WgNoteBare((ground, biome, grid), chunk);
                await _preload.Breathe();
                if (TerminatingOrDeleted(ground))
                    return;
            }
        }

        Log.Info($"The Shard stands on {ToPrettyString(ground)}: {plan.Chapels.Length} chapels, {plan.Fittings.Count} fittings, {plan.WaysDown.Count} ways down.");
        var ev = new WGCathedralBuiltEvent(ground);
        RaiseLocalEvent(ref ev);
        // They have much to find and many to make, and leave it to be done. The timetable is drawn beside that, and may take longer.
        while (!_chores.Idle || CompOrNull<WGTimetableComponent>(ground)?.Drawing != null)
        {
            await _preload.NextTick();
            if (TerminatingOrDeleted(ground))
                return;
        }

        ground.Comp.Built = true;
        foreach (var level in Levels(ground))
        {
            _fold.Take(level, FoldAfter);
        }
    }

    /// <summary>All that the buildings stand on: the ground, the crypts and the upper storeys.</summary>
    public static IEnumerable<EntityUid> Levels(Entity<WGCathedralLandComponent> ground)
    {
        yield return ground;
        if (ground.Comp.Below is { } below)
            yield return below;

        foreach (var deck in ground.Comp.Decks.Values)
        {
            yield return deck;
        }
    }

    private void Place(WGCathedralLandComponent land, EntityUid level, WGCathedralFittingSite fitting)
    {
        if (land.Fittings.TryGetValue(fitting.Kind, out var id))
            SpawnAttachedTo(id, At(level, land, fitting.Tile), rotation: Angle.FromDegrees(90 * fitting.Quarter));
        else
            Log.Error($"The Shard has nothing to place for {fitting.Kind}.");
    }

    /// <summary>Lays tiles a batch at a time within the generation budget; false if the level went meanwhile.</summary>
    private async Task<bool> LayTiles(EntityUid level, Vector2i origin, Dictionary<Vector2i, Tile> tiles, EntityUid ground, float from, float to)
    {
        if (!TryComp<MapGridComponent>(level, out var grid))
            return false;

        var batch = new List<(Vector2i, Tile)>(Batch);
        var done = 0;
        foreach (var (cell, tile) in tiles)
        {
            batch.Add((origin + cell, tile));
            if (++done % Batch != 0 && done < tiles.Count)
                continue;

            _maps.SetTiles(level, grid, batch);
            batch.Clear();
            _preload.ReportProgress(ground, "shard", WGWorldFormingStage.Sites, from + (to - from) * done / tiles.Count);
            await _preload.Breathe();
            if (TerminatingOrDeleted(level) || TerminatingOrDeleted(ground))
                return false;
        }

        return true;
    }

    private void Pin(EntityUid level, IEnumerable<Vector2i> cells, Vector2i origin)
    {
        if (TryComp<BiomeComponent>(level, out var biome))
            _biome.WgPinTiles((level, biome), cells.Select(cell => cell + origin).ToHashSet());
    }

    private Tile Pick(ContentTileDefinition tile, Vector2i at, int seed)
    {
        return new Tile(tile.TileId, variant: _tile.PickVariant(tile, seed + at.X * 73856093 + at.Y * 19349663));
    }

    /// <summary>The tile a point lies in.</summary>
    private static Vector2i Middle(Vector2 centre)
    {
        return new Vector2i((int) MathF.Floor(centre.X), (int) MathF.Floor(centre.Y));
    }

    /// <summary>The middle of one of the plan's tiles, on any level of the world.</summary>
    public EntityCoordinates At(EntityUid level, WGCathedralLandComponent land, Vector2i cell)
    {
        return new EntityCoordinates(level, new Vector2(land.Origin.X + cell.X + 0.5f, land.Origin.Y + cell.Y + 0.5f));
    }

    /// <summary>The turn of something that faces south at rest, to face this way.</summary>
    private static Angle Facing(Vector2i way)
    {
        return new Vector2(way.X, way.Y).ToWorldAngle();
    }
}
