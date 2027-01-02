#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.MappingTools;
using Content.Shared._WG.MappingTools;
using Robust.Server.GameObjects;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.MappingTools;

/// <summary>
/// Mirroring covers the mirrored cells: a diagonal wall turns, a wide machine shifts, a lattice corner becomes the
/// other corner, and a whole ship keeps every anchor and comes back unchanged from a second mirror.
/// </summary>
[TestFixture]
public sealed class MappingToolsMirrorTest
{
    private const string Ship = "/SharedMaps/_WG/Community/akula.yml";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGMirrorTestWide
  components:
  - type: Transform
    anchored: true
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: ""-0.5,-0.5,1.5,0.5""
";

    [Test]
    public void BodyMath()
    {
        // A triangle filling the south-west half of its tile, and a body of two tiles side by side.
        var triangle = new List<Vector2> { new(-0.5f, -0.5f), new(0.5f, -0.5f), new(-0.5f, 0.5f) };
        var wide = new List<Vector2> { new(-0.5f, -0.5f), new(1.5f, -0.5f), new(1.5f, 0.5f), new(-0.5f, 0.5f) };
        // A strip along the east side of its tile, a little off the edge.
        var strip = new List<Vector2> { new(0.3f, -0.5f), new(0.5f, -0.5f), new(0.5f, 0.5f), new(0.3f, 0.5f) };
        Assert.Multiple(() =>
        {
            Assert.That(MappingToolsMath.TryMirrorBody(triangle, Angle.Zero, Angle.Zero, false, out _), Is.False);
            Assert.That(MappingToolsMath.TryMirrorBody(triangle, Angle.Zero, new Angle(Math.PI / 2), false, out var shift), Is.True);
            Assert.That(shift, Is.EqualTo(Vector2.Zero));

            Assert.That(MappingToolsMath.TryMirrorBody(wide, Angle.Zero, Angle.Zero, false, out shift), Is.True);
            Assert.That(shift, Is.EqualTo(new Vector2(-1f, 0f)));
            Assert.That(MappingToolsMath.TryMirrorBody(wide, Angle.Zero, Angle.Zero, true, out shift), Is.True);
            Assert.That(shift, Is.EqualTo(Vector2.Zero));

            Assert.That(MappingToolsMath.TryMirrorBody(strip, Angle.Zero, Angle.Zero, false, out _), Is.False,
                "A body inside its tile doesn't move to the next one.");
            Assert.That(MappingToolsMath.TryMirrorBody(strip, Angle.Zero, new Angle(Math.PI), false, out shift), Is.True);
            Assert.That(shift, Is.EqualTo(Vector2.Zero));
        });
    }

    [Test]
    public async Task ShapesAndTiles()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();
        var mapSys = entMan.System<MapSystem>();
        var tools = entMan.System<MappingToolsSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var session = pair.Player!;
        var grid = testMap.Grid;

        string TileId(int x) => mapSys.TryGetTileRef(grid, grid.Comp, new Vector2i(x, 0), out var tile)
            ? tileDefs[tile.Tile.TypeId].ID
            : string.Empty;

        await server.WaitAssertion(() =>
        {
            grid.Comp.CanSplit = false;
            var plating = new Tile(tileDefs["Plating"].TileId);
            mapSys.SetTiles(grid, grid.Comp, new List<(Vector2i, Tile)>
            {
                (new Vector2i(10, 0), new Tile(tileDefs["LatticeCornerNE"].TileId)),
                (new Vector2i(11, 0), plating),
                (new Vector2i(12, 0), plating),
                (new Vector2i(13, 0), plating),
                (new Vector2i(14, 0), plating),
            });

            var diagonal = entMan.SpawnAttachedTo("WallSolidDiagonal", new EntityCoordinates(grid, 11.5f, 0.5f));
            var wide = entMan.SpawnAttachedTo("WGMirrorTestWide", new EntityCoordinates(grid, 12.5f, 0.5f));
            TransformComponent Xform(EntityUid uid) => entMan.GetComponent<TransformComponent>(uid);
            var selection = new MappingSelection { Grid = entMan.GetNetEntity(grid), Area = new Box2i(10, 0, 15, 1) };

            tools.Mirror(session, selection, vertical: false);
            Assert.Multiple(() =>
            {
                Assert.That(TileId(14), Is.EqualTo("LatticeCornerNW"));
                Assert.That(Xform(diagonal).LocalPosition, Is.EqualTo(new Vector2(13.5f, 0.5f)));
                Assert.That(Math.Abs(Xform(diagonal).LocalRotation.Degrees % 180), Is.EqualTo(90).Within(0.01),
                    "A diagonal takes a quarter turn.");
                Assert.That(Xform(wide).LocalPosition, Is.EqualTo(new Vector2(11.5f, 0.5f)),
                    "It covered cells 12 and 13, and still does, so its origin moved.");
                Assert.That(Xform(wide).Anchored, Is.True);
            });

            tools.StepHistory(session, redo: false);
            tools.Move(session, selection, Vector2i.Zero, 2);
            Assert.That(TileId(14), Is.EqualTo("LatticeCornerSW"), "A turned corner points the other way too.");

            tools.StepHistory(session, redo: false);
            Assert.Multiple(() =>
            {
                Assert.That(TileId(10), Is.EqualTo("LatticeCornerNE"));
                Assert.That(Xform(diagonal).LocalRotation.Degrees, Is.EqualTo(0).Within(0.01));
                Assert.That(Xform(wide).LocalPosition, Is.EqualTo(new Vector2(12.5f, 0.5f)));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WholeShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = entMan.System<MapSystem>();
        var tools = entMan.System<MappingToolsSystem>();
        var loader = entMan.System<MapLoaderSystem>();
        var session = pair.Player!;

        await server.WaitAssertion(() =>
        {
            // Left uninitialised, as a map being edited is.
            mapSys.CreateMap(out var mapId, runMapInit: false);
            Assert.That(loader.TryLoadGrid(mapId, new ResPath(Ship), out var loaded), Is.True);
            var grid = loaded!.Value;
            grid.Comp.CanSplit = false;

            var before = Poses(entMan, grid);
            var tiles = Tiles(mapSys, grid);
            Assert.That(before, Has.Count.GreaterThan(400));

            var box = grid.Comp.LocalAABB;
            var selection = new MappingSelection
            {
                Grid = entMan.GetNetEntity(grid),
                Area = new Box2i((int) box.Left, (int) box.Bottom, (int) box.Right, (int) box.Top),
            };

            foreach (var vertical in new[] { false, true })
            {
                tools.Mirror(session, selection, vertical);
                var loose = new List<string>();
                foreach (var (uid, pose) in before)
                {
                    if (pose.Anchored && !entMan.GetComponent<TransformComponent>(uid).Anchored)
                        loose.Add(entMan.ToPrettyString(uid));
                }

                Assert.That(loose, Is.Empty, $"Everything anchored stays anchored; vertical: {vertical}.");

                tools.Mirror(session, selection, vertical);
                Assert.That(Tiles(mapSys, grid), Is.EquivalentTo(tiles), $"Two mirrors put the floor back; vertical: {vertical}.");
                var moved = new List<string>();
                foreach (var (uid, pose) in Poses(entMan, grid))
                {
                    var old = before[uid];
                    if ((old.Position - pose.Position).Length() > 0.01f ||
                        Math.Abs(Angle.ShortestDistance(old.Rotation, pose.Rotation).Degrees) > 0.5)
                    {
                        moved.Add($"{entMan.ToPrettyString(uid)}: {old.Position} {old.Rotation.Degrees} to {pose.Position} {pose.Rotation.Degrees}");
                    }
                }

                Assert.That(moved, Is.Empty, $"Two mirrors put everything back; vertical: {vertical}.");
            }
        });

        await pair.CleanReturnAsync();
    }

    private static Dictionary<EntityUid, (Vector2 Position, Angle Rotation, bool Anchored)> Poses(IEntityManager entMan,
        EntityUid grid)
    {
        var poses = new Dictionary<EntityUid, (Vector2, Angle, bool)>();
        var children = entMan.GetComponent<TransformComponent>(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            var xform = entMan.GetComponent<TransformComponent>(child);
            poses[child] = (xform.LocalPosition, xform.LocalRotation, xform.Anchored);
        }

        return poses;
    }

    private static List<(Vector2i Cell, int Type)> Tiles(MapSystem mapSys, Entity<MapGridComponent> grid)
    {
        var tiles = new List<(Vector2i, int)>();
        foreach (var tile in mapSys.GetAllTiles(grid, grid.Comp))
        {
            tiles.Add((tile.GridIndices, tile.Tile.TypeId));
        }

        return tiles;
    }
}
