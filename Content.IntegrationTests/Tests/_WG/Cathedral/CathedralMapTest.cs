#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Folding;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Planets;
using Content.Shared.Doors.Components;
using Content.Shared.Physics;
using Content.Shared.Tag;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The map files of the Shard's buildings, before any of them is laid on a world.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralBuildingPrototype))]
public sealed class CathedralMapTest
{
    /// <summary>One marked place on a map, and which storey it is on.</summary>
    internal readonly record struct Mark(int Storey, WGCathedralPostKind Kind, int Number, Vector2i Tile, string Proto);

    /// <summary>A building's maps with the storey each one is.</summary>
    internal static IEnumerable<(int Storey, ResPath Map)> Maps(WGCathedralBuildingPrototype building)
    {
        return building.Storeys.Select((map, storey) => (storey, map));
    }

    /// <summary>Loads one of the maps by itself, looks at it and deletes it again.</summary>
    internal static async Task Look(TestPair pair, ResPath path, Action<Entity<MapGridComponent>> look)
    {
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var map = maps.CreateMap(out var id, runMapInit: false);
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(id, path, out var grid), Is.True, $"{path} is no grid.");
            look(grid!.Value);
            server.EntMan.DeleteEntity(map);
        });
    }

    /// <summary>Every marked place of a building.</summary>
    internal static async Task<List<Mark>> Marks(TestPair pair, WGCathedralBuildingPrototype building)
    {
        var marks = new List<Mark>();
        var entMan = pair.Server.EntMan;
        foreach (var (storey, path) in Maps(building))
        {
            await Look(pair, path, grid =>
            {
                var children = entMan.GetComponent<TransformComponent>(grid).ChildEnumerator;
                while (children.MoveNext(out var child))
                {
                    if (entMan.TryGetComponent<WGCathedralPostComponent>(child, out var post))
                        marks.Add(new Mark(storey, post.Kind, post.Number, entMan.GetComponent<TransformComponent>(child).LocalPosition.Floored(), entMan.GetComponent<MetaDataComponent>(child).EntityPrototype!.ID));
                }
            });
        }

        return marks;
    }

    /// <summary>What the Shard's ground is made of.</summary>
    internal static WGCathedralLandComponent Land(IPrototypeManager proto)
    {
        var ground = proto.Index<WGPlanetSurfacePrototype>("WGSurfaceCathedral").GroundComponents!;
        return (WGCathedralLandComponent) ground.Values.Select(entry => entry.Component).First(comp => comp is WGCathedralLandComponent);
    }

    /// <summary>Every map fits its building's box, has air, and has nothing on a missing tile nor two walls on one.</summary>
    [Test]
    public async Task MapsKeepToTheirBoxes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var maps = server.System<SharedMapSystem>();
        var tags = server.System<TagSystem>();
        List<WGCathedralBuildingPrototype> buildings = new();
        HashSet<string> open = new();
        await server.WaitPost(() =>
        {
            buildings = proto.EnumeratePrototypes<WGCathedralBuildingPrototype>().ToList();
            var land = Land(proto);
            open = land.Tiles.Values.Concat(land.OpenTiles).Select(id => id.Id).ToHashSet();
        });

        Assert.That(buildings, Is.Not.Empty);
        foreach (var building in buildings)
        {
            Assert.That(building.Size.X % 2 == 1 && building.Size.Y % 2 == 1, Is.True, $"{building.ID} has no middle tile.");
            var half = building.Size / 2;
            foreach (var (_, path) in Maps(building))
            {
                await Look(pair, path, grid =>
                {
                    var wrong = new List<string>();
                    foreach (var tile in maps.GetAllTiles(grid, grid.Comp))
                    {
                        if (Math.Abs(tile.X) > half.X || Math.Abs(tile.Y) > half.Y)
                            wrong.Add($"the tile {tile.GridIndices} is outside the box");
                        var kind = tiles[tile.Tile.TypeId].ID;
                        if (!open.Contains(kind))
                            wrong.Add($"{kind} at {tile.GridIndices} would hold air of its own");
                    }

                    var walls = new HashSet<Vector2i>();
                    var children = entMan.GetComponent<TransformComponent>(grid).ChildEnumerator;
                    while (children.MoveNext(out var child))
                    {
                        var at = entMan.GetComponent<TransformComponent>(child).LocalPosition.Floored();
                        if (maps.GetTileRef(grid, grid.Comp, at).Tile.IsEmpty)
                            wrong.Add($"{entMan.ToPrettyString(child)} at {at} stands on nothing");
                        if (tags.HasTag(child, "Wall") && !walls.Add(at))
                            wrong.Add($"two walls on {at}");
                    }

                    Assert.That(wrong, Is.Empty, $"{path}: {string.Join("; ", wrong.Distinct().Take(12))}");
                });
            }
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Nothing on a map that can be folded has settings of its own, since only its prototype, place and turn are kept.</summary>
    [Test]
    public async Task WhatIsFoldedIsPlain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var files = server.ResolveDependency<IResourceManager>();
            var fold = server.System<WGFoldSystem>();
            var paths = server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<WGCathedralBuildingPrototype>().SelectMany(Maps).Select(map => map.Map).ToHashSet();
            Assert.That(paths, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var path in paths)
                {
                    var root = (YamlMappingNode) files.ContentFileReadYaml(path).Documents[0].RootNode;
                    foreach (var kind in ((YamlSequenceNode) root["entities"]).Cast<YamlMappingNode>())
                    {
                        var proto = kind["proto"].AsString();
                        if (proto.Length == 0 || !fold.IsPlain(proto))
                            continue;

                        var own = ((YamlSequenceNode) kind["entities"]).Cast<YamlMappingNode>().SelectMany(one => (YamlSequenceNode) one["components"])
                            .Select(comp => comp["type"].AsString()).Where(type => type != "Transform").Distinct();
                        Assert.That(own, Is.Empty, $"{path}: {proto} would lose what is set on it.");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The floor is open over every way down to the crypts, and there is floor to come out on.</summary>
    [Test]
    public async Task WaysDownAreOpen()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var stairs = new List<(WGCathedralBuildingPrototype Building, Vector2i Stair, Vector2i Out)>();
        await server.WaitPost(() =>
        {
            foreach (var building in server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<WGCathedralBuildingPrototype>())
            {
                if (building.Stair is { } stair)
                    stairs.Add((building, stair, building.StairOut));
            }
        });

        foreach (var (building, stair, way) in stairs)
        {
            await Look(pair, building.Storeys[0], grid =>
            {
                Assert.That(maps.GetTileRef(grid, grid.Comp, stair).Tile.IsEmpty, Is.True, $"{building.ID} has floor over its stair at {stair}.");
                Assert.That(maps.GetTileRef(grid, grid.Comp, stair + way).Tile.IsEmpty, Is.False, $"The stair of {building.ID} comes out over nothing at {stair + way}.");
                Assert.That(maps.GetAnchoredEntities(grid, grid.Comp, stair + way), Is.Empty, $"Something stands where the stair of {building.ID} comes out, at {stair + way}.");
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Where somebody hides, and would hide others, nothing climbs out of a tomb.</summary>
    [Test]
    public async Task NothingWakesWhereSomebodyHides()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        List<WGCathedralBuildingPrototype> hides = new();
        await server.WaitPost(() =>
        {
            var proto = server.ResolveDependency<IPrototypeManager>();
            hides = Land(proto).Places[WGCathedralSiteKind.Hide].Select(id => proto.Index(id)).ToList();
        });

        Assert.That(hides, Is.Not.Empty);
        foreach (var hide in hides)
        {
            await Look(pair, hide.Storeys[0], grid =>
            {
                var wakes = new List<string>();
                var children = entMan.GetComponent<TransformComponent>(grid).ChildEnumerator;
                while (children.MoveNext(out var child))
                {
                    if (entMan.TryGetComponent<WGCathedralSleeperComponent>(child, out var sleeper) && sleeper.Rises.Count > 0)
                        wakes.Add($"{entMan.ToPrettyString(child)}");
                }

                Assert.That(wakes, Is.Empty, $"{hide.ID} has somebody asleep in it.");
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Where the faithful walk in a village or a graveyard, and where a way of theirs ends, there is floor and nothing in the way.</summary>
    [Test]
    public async Task WalksAreClear()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        List<WGCathedralBuildingPrototype> buildings = new();
        await server.WaitPost(() => buildings = server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<WGCathedralBuildingPrototype>()
            .Where(building => building.Walks.Count > 0).ToList());
        Assert.That(buildings, Is.Not.Empty);
        foreach (var building in buildings)
        {
            var clear = building.Homes.ToHashSet();
            foreach (var walk in building.Walks)
            {
                for (var x = walk.Left; x <= walk.Right; x++)
                for (var y = walk.Bottom; y <= walk.Top; y++)
                {
                    clear.Add(new Vector2i(x, y));
                }
            }

            await Look(pair, building.Storeys[0], grid =>
            {
                var wrong = clear.Where(tile => maps.GetTileRef(grid, grid.Comp, tile).Tile.IsEmpty).Select(tile => $"no floor at {tile}").ToList();
                var children = entMan.GetComponent<TransformComponent>(grid).ChildEnumerator;
                while (children.MoveNext(out var child))
                {
                    var at = entMan.GetComponent<TransformComponent>(child).LocalPosition.Floored();
                    if (clear.Contains(at) && IsInTheWay(entMan, child))
                        wrong.Add($"{entMan.ToPrettyString(child)} at {at}");
                }

                Assert.That(wrong, Is.Empty, $"{building.ID}: {string.Join("; ", wrong.Take(12))}");
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Nobody gets through it, and it isn't a door.</summary>
    private static bool IsInTheWay(IEntityManager entMan, EntityUid uid)
    {
        return !entMan.HasComponent<DoorComponent>(uid) && !entMan.HasComponent<WGSungDoorComponent>(uid) && entMan.TryGetComponent<PhysicsComponent>(uid, out var body)
            && body is { CanCollide: true, Hard: true } && (body.CollisionLayer & (int) CollisionGroup.MobMask) != 0;
    }

    /// <summary>It keeps people off the tile it stands on. A rail only takes one edge of it, a chapel's part can be broken, and behind the shut hatch somebody is asleep.</summary>
    private static bool TakesTheTile(IEntityManager entMan, EntityUid uid, bool broken)
    {
        return IsInTheWay(entMan, uid) && !(broken && entMan.HasComponent<WGChapelPartComponent>(uid))
            && entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID != "WGCathedralHullDoorShut"
            && entMan.GetComponent<FixturesComponent>(uid).Fixtures.Values.Any(fixture => fixture.Hard && fixture.Shape.ComputeAABB(new Transform(0f), 0).Contains(Vector2.Zero));
    }

    /// <summary>The floor of a storey, and where in its box somebody gets to with the doors open: from outside on the ground, from one of its tiles further up.</summary>
    internal static (HashSet<Vector2i> Floor, HashSet<Vector2i> Reached) Walk(IEntityManager entMan, Entity<MapGridComponent> grid, WGCathedralBuildingPrototype building,
        int storey, bool broken)
    {
        var outside = new Box2i(-building.Size / 2 - Vector2i.One, building.Size / 2 + Vector2i.One);
        var shut = new HashSet<Vector2i>();
        var children = entMan.GetComponent<TransformComponent>(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (TakesTheTile(entMan, child, broken))
                shut.Add(entMan.GetComponent<TransformComponent>(child).LocalPosition.Floored());
        }

        var floor = entMan.System<SharedMapSystem>().GetAllTiles(grid, grid.Comp).Select(tile => tile.GridIndices).Where(tile => !shut.Contains(tile)).ToHashSet();
        var next = new Queue<Vector2i>();
        next.Enqueue(storey == 0 ? outside.BottomLeft : floor.First());
        var reached = new HashSet<Vector2i>(next);
        while (next.TryDequeue(out var tile))
        {
            foreach (var way in new[] { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right })
            {
                var to = tile + way;
                if (!shut.Contains(to) && (storey == 0 ? to.X >= outside.Left && to.X <= outside.Right && to.Y >= outside.Bottom && to.Y <= outside.Top : floor.Contains(to)) && reached.Add(to))
                    next.Enqueue(to);
            }
        }

        reached.RemoveWhere(tile => tile.X == outside.Left || tile.X == outside.Right || tile.Y == outside.Bottom || tile.Y == outside.Top);
        return (floor, reached);
    }

    /// <summary>With its doors open, a building's ground floor is reached from outside, and every storey above it is one piece.</summary>
    [Test]
    public async Task NoRoomIsWalledUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        List<WGCathedralBuildingPrototype> buildings = new();
        await server.WaitPost(() => buildings = server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<WGCathedralBuildingPrototype>().ToList());
        var wrong = new List<string>();
        foreach (var building in buildings)
        {
            foreach (var (storey, path) in Maps(building))
            {
                await Look(pair, path, grid =>
                {
                    // One tile behind a gargoyle isn't a room.
                    var (floor, reached) = Walk(entMan, grid, building, storey, broken: true);
                    floor.ExceptWith(reached);
                    var rooms = floor.Where(tile => floor.Contains(tile + Vector2i.Up) || floor.Contains(tile + Vector2i.Down)
                        || floor.Contains(tile + Vector2i.Left) || floor.Contains(tile + Vector2i.Right)).ToList();
                    if (rooms.Count > 0)
                        wrong.Add($"{path.Filename}: {string.Join(" ", rooms.Take(20))}");
                });
            }
        }

        Assert.That(wrong, Is.Empty, string.Join("; ", wrong));
        await pair.CleanReturnAsync();
    }
}
