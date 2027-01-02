#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Gravity;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Atmos;
using Content.Shared.Gravity;
using Content.Shared.NPC;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.NpcNav;

/// <summary>A piece of a planet's ground for tests of who walks over it, and ships to stand on it.</summary>
internal static class GroundTestKit
{
    /// <summary>How far the ground reaches from its middle, in tiles.</summary>
    public const int Reach = 56;

    /// <summary>A map that is its own grid, all floor, with air and weight, as a planet's ground is. Its navmesh is built.</summary>
    public static async Task<(EntityUid Uid, MapId Id)> Ground(TestPair pair)
    {
        var server = pair.Server;
        EntityUid map = default;
        MapId id = default;
        await server.WaitPost(() =>
        {
            map = server.System<SharedMapSystem>().CreateMap(out id);
            Floor(pair, map, new Box2i(-Reach, -Reach, Reach, Reach), (_, _) => true);
            server.System<AtmosphereSystem>().SetMapAtmosphere(map, false, GroundCoverTest.Air(Atmospherics.T20C));
            server.EntMan.EnsureComponent<GravityComponent>(map);
            server.System<GravitySystem>().EnableGravity(map);
        });

        var built = false;
        for (var i = 0; i < 300 && !built; i++)
        {
            await server.WaitRunTicks(1);
            await server.WaitPost(() => built = server.EntMan.TryGetComponent<GridPathfindingComponent>(map, out var comp)
                && comp.Chunks.Count > 0 && comp.DirtyChunks.Count == 0);
        }

        Assert.That(built, Is.True, "The ground's navmesh was never built.");
        return (map, id);
    }

    /// <summary>A ship of a shape, standing on the ground with her middle at a point.</summary>
    public static async Task<EntityUid> Land(TestPair pair, MapId map, Vector2 at, double degrees, Vector2i size,
        Func<int, int, bool>? shape = null)
    {
        var server = pair.Server;
        EntityUid ship = default;
        await server.WaitPost(() =>
        {
            ship = server.System<SharedMapSystem>().CreateGridEntity(map).Owner;
            var turn = Angle.FromDegrees(degrees);
            server.System<SharedTransformSystem>().SetWorldPositionRotation(ship,
                at - turn.RotateVec(new Vector2(size.X, size.Y) / 2f), turn);
            Floor(pair, ship, new Box2i(0, 0, size.X, size.Y), shape ?? ((_, _) => true));
        });
        return ship;
    }

    /// <summary>How far a point is from a ship's deck, in tiles: 0 is on her.</summary>
    public static float Off(TestPair pair, EntityUid ship, Vector2 world)
    {
        var at = Vector2.Transform(world, pair.Server.System<SharedTransformSystem>().GetInvWorldMatrix(ship));
        return pair.Server.System<SharedMapSystem>().GetAllTiles(ship, pair.Server.EntMan.GetComponent<MapGridComponent>(ship))
            .Min(tile => (at - new Box2(tile.GridIndices, tile.GridIndices + Vector2i.One).ClosestPoint(at)).Length());
    }

    private static void Floor(TestPair pair, EntityUid grid, Box2i box, Func<int, int, bool> shape)
    {
        var server = pair.Server;
        var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = box.Left; x < box.Right; x++)
        for (var y = box.Bottom; y < box.Top; y++)
        {
            if (shape(x, y))
                tiles.Add((new Vector2i(x, y), plating));
        }

        server.System<SharedMapSystem>().SetTiles(grid, server.EntMan.EnsureComponent<MapGridComponent>(grid), tiles);
    }
}
