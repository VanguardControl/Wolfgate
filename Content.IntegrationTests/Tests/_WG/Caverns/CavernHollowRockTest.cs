#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._DV.Planet;
using Content.Server._WG.Caverns;
using Content.Server.Parallax;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Caverns;

/// <summary>A cavern of solid rock grows only what somebody in it could see or reach, and more as they dig.</summary>
[TestFixture]
[TestOf(typeof(WGHollowRockSystem))]
public sealed class CavernHollowRockTest
{
    private const string Level = "WGCavernCathedralLevel";

    [Test]
    public async Task RockGrowsWhereItIsOpened()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var maps = em.System<SharedMapSystem>();
        var biomes = em.System<BiomeSystem>();
        await PlanetFixture.EnableFeature(pair);

        // A room of nine tiles, the middle of 48 by 48 of rock.
        var room = new List<Vector2i>();
        for (var x = 3; x <= 5; x++)
        for (var y = 3; y <= 5; y++)
            room.Add(new Vector2i(x, y));

        var map = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            map = em.System<PlanetSystem>().SpawnPlanet(Level);
            biomes.WgPinTiles((map, em.GetComponent<BiomeComponent>(map)), room);
            var floor = server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"];
            maps.SetTiles(map, em.GetComponent<MapGridComponent>(map), room.Select(tile => (tile, new Tile(floor.TileId))).ToList());
            for (var x = -3; x < 3; x++)
            for (var y = -3; y < 3; y++)
                biomes.WgLoadChunk((map, em.GetComponent<BiomeComponent>(map), em.GetComponent<MapGridComponent>(map)), new Vector2i(x, y) * 8);
        });

        var grid = em.GetComponent<MapGridComponent>(map);
        EntityUid? Rock(Vector2i at)
        {
            var there = maps.GetAnchoredEntities(map, grid, at);
            return there.MoveNext(out var uid) ? uid : null;
        }

        // Rock within two tiles of anything open, and none past that.
        void Agrees(HashSet<Vector2i> open)
        {
            for (var x = -20; x <= 20; x++)
            for (var y = -20; y <= 20; y++)
            {
                var at = new Vector2i(x, y);
                var near = open.Any(tile => Math.Abs(tile.X - x) <= BiomeSystem.WgRockDepth && Math.Abs(tile.Y - y) <= BiomeSystem.WgRockDepth);
                Assert.That(Rock(at) != null, Is.EqualTo(near && !open.Contains(at)), $"The rock at {at} is wrong.");
            }
        }

        var open = room.ToHashSet();
        await server.WaitAssertion(() => Agrees(open));

        // Digging out of the room, across a chunk's edge.
        foreach (var dug in new[] { new Vector2i(6, 4), new Vector2i(7, 4), new Vector2i(8, 4) })
        {
            await server.WaitPost(() => em.DeleteEntity(Rock(dug)!.Value));
            open.Add(dug);
            await pair.RunTicksSync(2);
            await server.WaitAssertion(() => Agrees(open));
        }

        // Somebody who ends up in the middle of it stands in a gap of their own.
        var lost = new Vector2i(-12, -12);
        await PlanetFixture.AttachViewer(pair, map, lost + new Vector2(0.5f, 0.5f));
        open.Add(lost);
        for (var attempt = 0; attempt < 60 && Rock(lost + Vector2i.One) == null; attempt++)
            await pair.RunTicksSync(1);

        await server.WaitAssertion(() => Agrees(open));
        await server.WaitPost(() => em.DeleteEntity(map));
        await pair.CleanReturnAsync();
    }
}
