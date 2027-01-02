using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._Mono;
using Content.Server._Mono.Cleanup;
using Content.Server._NF.Shuttles.Components;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._Mono;
using Content.Shared._WG.PlanetCities;
using Content.Shared._WG.Planets;
using Content.Shared.Light.Components;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>The church, the steeple, the chapels and the houses, each from its own map files.</summary>
public sealed partial class WGCathedralLandSystem
{
    /// <summary>One building: what its places are filed under, where its middle is, its turn, its maps, and whether it lies in the crypts.</summary>
    private readonly record struct Building(string Name, Vector2i Centre, int Quarter, WGCathedralBuildingPrototype Maps, bool Below = false);

    /// <summary>The light under a roof where no lamp reaches.</summary>
    private static readonly Color Indoors = Color.FromHex("#70616a");

    /// <summary>The name the church's places are filed under. A chapel's is its kind.</summary>
    public const string ChurchName = "Church";

    /// <summary>The storey that places in the crypts are filed under. Their building is the kind of room it is.</summary>
    public const int Under = -1;

    [Dependency] private WGPlanetPoiSystem _pois = default!;

    /// <summary>A building's marked places of one kind, by storey and then as its maps are read: from the north, west to east.</summary>
    public static IEnumerable<WGCathedralPost> Posts(WGCathedralLandComponent land, string building, WGCathedralPostKind kind)
    {
        return land.Posts.Where(post => post.Kind == kind && post.Building == building);
    }

    private static List<Building> Buildings(WGCathedralPlan plan, WGCathedralMaps maps)
    {
        var buildings = new List<Building> { new(ChurchName, Vector2i.Zero, 0, maps.Church) };
        foreach (var chapel in plan.Chapels)
        {
            if (maps.Chapels.TryGetValue(chapel.Kind, out var map))
                buildings.Add(new Building(chapel.Kind.ToString(), chapel.Centre, chapel.Quarter, map));
        }

        foreach (var site in plan.Sites)
        {
            if (site.Map is { } map)
                buildings.Add(new Building(site.Kind.ToString(), site.Heart, site.Quarter, map));
        }

        foreach (var site in plan.CryptSites)
        {
            if (site.Map is { } map)
                buildings.Add(new Building(site.Kind.ToString(), site.Heart, site.Quarter, map, true));
        }

        return buildings;
    }

    /// <summary>What the plan has to leave room for.</summary>
    private WGCathedralMaps Maps(WGCathedralLandComponent land)
    {
        var maps = new WGCathedralMaps
        {
            Church = _proto.Index(land.Church),
            Chapels = land.Chapels.ToDictionary(pair => pair.Key, pair => _proto.Index(pair.Value)),
            Places = land.Places.ToDictionary(pair => pair.Key, pair => pair.Value.Select(id => _proto.Index(id)).ToArray()),
            Under = _proto.EnumeratePrototypes<WGCathedralBuildingPrototype>().ToDictionary(building => building.ID),
        };
        return maps;
    }

    /// <summary>Every tile of a building's box, from the plan's middle.</summary>
    private static IEnumerable<Vector2i> Box(Building building)
    {
        var half = building.Maps.Size / 2;
        for (var x = -half.X; x <= half.X; x++)
        for (var y = -half.Y; y <= half.Y; y++)
        {
            yield return building.Centre + WGCathedralPlanner.Turn(new Vector2i(x, y), building.Quarter);
        }
    }

    /// <summary>Lays every storey of a building and files its marked places. False if the world went meanwhile.</summary>
    private async Task<bool> StandAsync(Entity<WGCathedralLandComponent> ground, Building building)
    {
        for (var storey = 0; storey < building.Maps.Storeys.Count; storey++)
        {
            var level = building.Below ? ground.Comp.Below : Deck(ground, storey);
            if (level is { } deck && !await StandAsync(ground, building, building.Below ? Under : storey, building.Maps.Storeys[storey], deck))
                return false;
        }

        return true;
    }

    private async Task<bool> StandAsync(Entity<WGCathedralLandComponent> ground, Building building, int storey, ResPath map, EntityUid level)
    {
        var land = ground.Comp;
        var middle = land.Origin + building.Centre;
        var half = building.Maps.Size / 2;
        var box = new Box2i(-half, half + Vector2i.One);
        var came = new HashSet<EntityUid>();
        HashSet<Vector2i> tiles;
        try
        {
            tiles = await _pois.StampAsync((level, Comp<MapGridComponent>(level)), map, box, middle, building.Quarter, came);
        }
        catch (Exception e)
        {
            // A chapel that is missing is better than a world that is, or than half a chapel.
            Log.Error($"{map} could not be laid on {ToPrettyString(level)}: {e}");
            foreach (var uid in came)
            {
                QueueDel(uid);
            }

            return !TerminatingOrDeleted(ground) && !TerminatingOrDeleted(level);
        }

        if (TerminatingOrDeleted(ground) || TerminatingOrDeleted(level))
            return false;

        // Nothing grows indoors.
        if (TryComp<BiomeComponent>(level, out var biome))
            _biome.WgPinTiles((level, biome), tiles);

        // The crypts have the light of their own cavern.
        var roof = EnsureComp<RoofComponent>(level);
        if (!building.Below && roof.Color != Indoors)
        {
            roof.Color = Indoors;
            Dirty(level, roof);
        }

        var posts = new List<(WGCathedralPost Post, Vector2i Drawn)>();
        foreach (var uid in came)
        {
            if (TerminatingOrDeleted(uid) || !TryComp<WGCathedralPostComponent>(uid, out var mark))
                continue;

            var tile = Transform(uid).LocalPosition.Floored();
            var stands = mark.Marker ? (EntityUid?) null : uid;
            if (mark.Hangs is { } hangs)
            {
                tile += WGCathedralPlanner.Turn(mark.Over, building.Quarter);
                stands = SpawnAttachedTo(hangs, new EntityCoordinates(level, tile + new Vector2(0.5f, 0.5f)));
            }

            var post = new WGCathedralPost(building.Name, mark.Kind, mark.Number, storey, level, tile, stands);
            posts.Add((post, WGCathedralPlanner.Turn(tile - middle, -building.Quarter & 3)));
            if (mark.Marker)
                QueueDel(uid);
        }

        land.Posts.AddRange(posts.OrderByDescending(post => post.Drawn.Y).ThenBy(post => post.Drawn.X).Select(post => post.Post));
        return true;
    }

    /// <summary>What a building's storeys stand on: the ground or a static grid over it. A grid on the layer's own map would stop every ship there.</summary>
    private EntityUid? Deck(Entity<WGCathedralLandComponent> ground, int layer)
    {
        if (layer == 0)
            return ground;

        if (ground.Comp.Decks.TryGetValue(layer, out var known) && !TerminatingOrDeleted(known))
            return known;

        if (!TryComp<WGPlanetLayerComponent>(ground, out var planet)
            || !TryGetEntity(planet.Network, out var uid)
            || !TryComp<WGPlanetNetworkComponent>(uid, out var network)
            || layer >= network.Layers.Count)
            return null;

        var grid = _maps.CreateGridEntity(Comp<MapComponent>(network.Layers[layer]).MapId);
        grid.Comp.CanSplit = false;
        _meta.SetEntityName(grid, Loc.GetString("wg-cathedral-world-deck", ("deck", layer)));
        EnsureComp<CEZMappingAnchorGridComponent>(grid);
        EnsureComp<WGPlanetCityGridComponent>(grid);
        EnsureComp<ForceAnchorComponent>(grid);
        EnsureComp<GridGodModeComponent>(grid);
        // To the clean-up it is a small wreck with nobody near.
        EnsureComp<CleanupImmuneComponent>(grid);
        _physics.SetBodyType(grid, BodyType.Static);
        ground.Comp.Decks[layer] = grid;
        return grid;
    }
}
