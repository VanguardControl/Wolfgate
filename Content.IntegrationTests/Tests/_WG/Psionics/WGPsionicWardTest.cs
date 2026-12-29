#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Stasis;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Stasis;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Ward: a pane from wall to wall that only air minds.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicWardSystem))]
public sealed class WGPsionicWardTest
{
    [Test]
    public async Task APaneReachesFromWallToWallAndHoldsTheAir()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var atmos = server.System<AtmosphereSystem>();
        var transform = server.System<SharedTransformSystem>();
        var psionics = server.System<WGPsionicsSystem>();
        Entity<WGPsionComponent> ent = default;
        EntityUid end = default;

        // Floor nine tiles wide and three deep. A wall runs along the middle of it, with a gap of three and a doorway.
        await server.WaitPost(() =>
        {
            for (var x = -3; x <= 5; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            foreach (var x in new[] { -3, -2, 2, 4, 5 })
            {
                var wall = entMan.SpawnAtPosition("WallSolid", maps.GridTileToLocal(map.Grid, map.Grid.Comp, new Vector2i(x, 0)));
                if (x == 2)
                    end = wall;
            }

            atmos.SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            ent = psionics.MakePsion(entMan.SpawnAtPosition("MobHuman", Spot(0, -1)), 2, "WGPsionicStasis")!.Value;
        });
        await pair.RunTicksSync(5);

        EntityCoordinates Spot(int x, int y)
        {
            return maps.GridTileToLocal(map.Grid, map.Grid.Comp, new Vector2i(x, y));
        }

        bool Raise(int x, int y)
        {
            psionics.SetHolds(ent, 2);
            var raised = psionics.TryCast(ent, "WGPsionicWard", null, Spot(x, y));
            Assert.That(ent.Comp!.Holds, Is.EqualTo(raised ? 0 : 2), "it cost something else than two Focus, or a refusal cost any.");
            return raised;
        }

        List<Vector2i> Panes()
        {
            var tiles = new List<Vector2i>();
            var query = entMan.EntityQueryEnumerator<WGPsionicWardComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var xform))
            {
                tiles.Add(maps.TileIndicesFor(map.Grid, map.Grid.Comp, xform.Coordinates));
            }

            return tiles.OrderBy(tile => tile.X).ToList();
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(Raise(2, 0), Is.False, "a wall was closed again.");
            Assert.That(Raise(0, 9), Is.False, "a pane stood on nothing.");
            Assert.That(Raise(0, 1), Is.False, "a pane was raised with nothing at its ends.");
            Assert.That(Panes(), Is.Empty);

            Assert.That(Raise(1, 0), "a gap of three tiles was refused.");
            Assert.That(Panes(), Is.EqualTo(new[] { new Vector2i(-1, 0), new Vector2i(0, 0), new Vector2i(1, 0) }));
            Assert.That(Panes().All(tile => atmos.IsTileAirBlocked(map.Grid, tile, mapGridComp: map.Grid.Comp)), "air gets through.");
            var pane = entMan.AllEntities<WGPsionicWardComponent>().First();
            Assert.That(pane.Comp.Across, "the pane stands across the wall and not along it.");
            Assert.That(entMan.HasComponent<PhysicsComponent>(pane), Is.False, "people would walk into it.");

            // The last one stays until another takes its place.
            Assert.That(Raise(0, 1), Is.False);
            Assert.That(Panes(), Has.Count.EqualTo(3), "a refusal took the last one down.");
            transform.SetCoordinates(ent, Spot(3, -1));
            Assert.That(Raise(3, 0), "a doorway was refused.");
            Assert.That(Panes(), Is.EqualTo(new[] { new Vector2i(3, 0) }), "they kept two up at once.");

            // With the wall gone the gap runs on past what one pane can close.
            entMan.DeleteEntity(end);
            Assert.That(Raise(0, 0), "five tiles were refused.");
            Assert.That(Panes(), Has.Count.EqualTo(5));

            server.System<ExplosionSystem>().QueueExplosion(transform.ToMapCoordinates(Spot(0, 0)),
                "Default", 40f, 5f, 10f, null, tileBreakScale: 0f);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Panes(), Does.Not.Contain(new Vector2i(0, 0)), "a blast didn't break it.");
            if (entMan.EntityExists(ent))
                entMan.DeleteEntity(ent);

            foreach (var pane in entMan.AllEntities<WGPsionicWardComponent>().ToArray())
            {
                pane.Comp.Until = TimeSpan.Zero;
            }
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1f));
        await server.WaitAssertion(() => Assert.That(Panes(), Is.Empty, "a ward outlived its time."));
        await pair.CleanReturnAsync();
    }
}
