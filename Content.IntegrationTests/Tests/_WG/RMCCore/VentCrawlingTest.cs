using Content.Server.NodeContainer.Nodes;
using Content.Shared._WG.RMCCore.Vents;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.NodeContainer;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RMCCore;

/// <summary>Crawling in at one vent, along the pipes and out at another, on the pipes' own layer.</summary>
[TestFixture]
[TestOf(typeof(SharedVentCrawlingSystem))]
public sealed class VentCrawlingTest
{
    private const string Crawler = "WGProteanPuddleSlimeMob";

    /// <summary>A crawler goes in at a vent, along two pipes and out of the scrubber at the far end.</summary>
    [Test]
    public async Task CrawlLineTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var maps = entities.System<SharedMapSystem>();
        var containers = entities.System<SharedContainerSystem>();
        EntityUid crawler = default, vent = default, scrubber = default;
        var line = new EntityUid[4];

        await server.WaitPost(() =>
        {
            var grid = map.Grid;
            for (var x = 0; x < 4; x++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            vent = line[0] = SpawnFacing(entities, map, 0, "GasVentPump", PipeDirection.East);
            line[1] = SpawnFacing(entities, map, 1, "GasPipeStraight", PipeDirection.Lateral);
            line[2] = SpawnFacing(entities, map, 2, "GasPipeStraight", PipeDirection.Lateral);
            scrubber = line[3] = SpawnFacing(entities, map, 3, "GasVentScrubber", PipeDirection.West);
            crawler = entities.SpawnAtPosition(Crawler,maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(0, 0)));
            // The test map is vacuum.
            entities.System<SharedGodmodeSystem>().EnableGodmode(crawler);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var system = entities.System<SharedVentCrawlingSystem>();
            Assert.Multiple(() =>
            {
                foreach (var piece in line)
                {
                    var node = (PipeNode) entities.GetComponent<NodeContainerComponent>(piece).Nodes["pipe"];
                    Assert.That(entities.GetComponent<VentCrawlableComponent>(piece).TravelDirection, Is.EqualTo(node.CurrentPipeDirection),
                        $"{entities.ToPrettyString(piece)} should crawl the way its pipe connects");
                }

                for (var i = 0; i < line.Length - 1; i++)
                {
                    Assert.That(system.AreVentsConnectedInDirection(Duct(entities, line[i]), Duct(entities, line[i + 1]), PipeDirection.East),
                        $"piece {i} should lead on to piece {i + 1}");
                }

                Assert.That(entities.HasComponent<VentEntranceComponent>(vent) && entities.HasComponent<VentExitComponent>(vent));
                Assert.That(entities.HasComponent<VentEntranceComponent>(scrubber) && entities.HasComponent<VentExitComponent>(scrubber));
            });

            Assert.That(entities.System<SharedInteractionSystem>().InteractionActivate(crawler, vent), "the crawler should start into the vent");
        });

        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(containers.TryGetContainingContainer(crawler, out var holder) && holder.Owner == vent, "the crawler should be inside the vent");
            Assert.That(entities.HasComponent<VentCrawlingComponent>(crawler));
            entities.GetComponent<VentCrawlingComponent>(crawler).TravelDirection = Direction.East;
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(containers.TryGetContainingContainer(crawler, out var holder) && holder.Owner == scrubber,
                "the crawler should have crawled along the pipes to the scrubber");
        });

        // Nothing leads on east of the scrubber, so pressing on climbs out.
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid;
            var tile = maps.TileIndicesFor(grid.Owner, grid.Comp, entities.GetComponent<TransformComponent>(crawler).Coordinates);
            Assert.Multiple(() =>
            {
                Assert.That(containers.IsEntityInContainer(crawler), Is.False, "the crawler should climb out of the scrubber");
                Assert.That(tile, Is.EqualTo(new Vector2i(3, 0)), "it should come out on the scrubber's tile");
            });
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(entities.HasComponent<VentCrawlingComponent>(crawler), Is.False));

        await pair.CleanReturnAsync();
    }

    /// <summary>Ducts on different pipe layers don't join, and a pipe turned twice still follows its pipe.</summary>
    [Test]
    public async Task LayersAndRotationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var maps = entities.System<SharedMapSystem>();
        EntityUid vent = default, pipe = default, alt = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid;
            for (var x = 0; x < 3; x++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            vent = SpawnFacing(entities, map, 0, "GasVentPump", PipeDirection.East);
            pipe = SpawnFacing(entities, map, 1, "GasPipeStraight", PipeDirection.Lateral);
            alt = SpawnFacing(entities, map, 2, "GasPipeStraightAlt1", PipeDirection.Lateral);

            // Turn the middle pipe a quarter and back, as a player would with the rotate verbs.
            var xforms = entities.System<SharedTransformSystem>();
            var rotation = entities.GetComponent<TransformComponent>(pipe).LocalRotation;
            xforms.SetLocalRotation(pipe, rotation + Angle.FromDegrees(90));
            xforms.SetLocalRotation(pipe, rotation + Angle.FromDegrees(180));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var system = entities.System<SharedVentCrawlingSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<VentCrawlableComponent>(pipe).TravelDirection, Is.EqualTo(PipeDirection.Lateral),
                    "a straight pipe turned half round still runs east to west");
                Assert.That(system.AreVentsConnectedInDirection(Duct(entities, vent), Duct(entities, pipe), PipeDirection.East));
                Assert.That(entities.GetComponent<AtmosPipeLayersComponent>(alt).CurrentPipeLayer, Is.EqualTo(AtmosPipeLayer.Secondary));
                Assert.That(system.AreVentsConnectedInDirection(Duct(entities, pipe), Duct(entities, alt), PipeDirection.East), Is.False,
                    "a pipe on another layer should not join");
            });

            entities.System<SharedAtmosPipeLayersSystem>().SetPipeLayer((alt, entities.GetComponent<AtmosPipeLayersComponent>(alt)), AtmosPipeLayer.Primary);
            Assert.That(system.AreVentsConnectedInDirection(Duct(entities, pipe), Duct(entities, alt), PipeDirection.East),
                "moved to the same layer, the pipes should join");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Spawns an anchored pipe piece at x on row 0, turned until its pipe runs the given way.</summary>
    private static EntityUid SpawnFacing(IEntityManager entities, TestMapData map, int x, string proto, PipeDirection want)
    {
        var maps = entities.System<SharedMapSystem>();
        var grid = map.Grid;
        var uid = entities.SpawnAtPosition(proto,maps.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(x, 0)));
        var baseDirection = entities.GetComponent<VentCrawlableComponent>(uid).OriginalTravelDirection;

        for (var turn = 0; turn < 4; turn++)
        {
            var angle = Angle.FromDegrees(90 * turn);
            if (baseDirection.RotatePipeDirection(angle) != want)
                continue;

            entities.System<SharedTransformSystem>().SetLocalRotation(uid, angle);
            return uid;
        }

        Assert.Fail($"{proto} can't be turned to run {want}");
        return uid;
    }

    private static Entity<VentCrawlableComponent> Duct(IEntityManager entities, EntityUid uid)
    {
        return (uid, entities.GetComponent<VentCrawlableComponent>(uid));
    }
}
