#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Foraging;
using Content.Server._WG.Planets;
using Content.Shared._Mono.CCVar;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Planets;
using Content.Shared.Damage;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The Monolithian Shard as a world: its ground, its church, the steeple over it and the crypts under it.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralLandSystem))]
public sealed class CathedralWorldTest
{
    private const string Surface = "WGSurfaceCathedral";

    /// <summary>A small world: two roads, and a chapel on each.</summary>
    internal const int Radius = 128;

    /// <summary>Builds the Shard whole, terrain and all, as a rise would, in a round of its own unless one has been begun for it.</summary>
    internal static async Task<(EntityUid Network, EntityUid Ground)> Build(TestPair pair, int seed, bool begun = false, int radius = Radius,
        Action<WGCathedralLandComponent>? alter = null)
    {
        if (!begun)
            await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        await PlanetFixture.EnableFeature(pair);
        EntityUid network = default, ground = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
            server.CfgMan.SetCVar(PlanetCVars.Preload, true);
            server.CfgMan.SetCVar(PlanetCVars.Radius, radius);
            server.CfgMan.SetCVar(CavernCVars.Caverns, true);
            var built = server.System<WGPlanetNetworkSystem>().BuildNetwork(proto.Index<WGPlanetSurfacePrototype>(Surface), Vector2.Zero, Surface, null);
            Assert.That(built, Is.Not.Null);
            network = built!.Value;
            ground = entMan.GetComponent<WGPlanetNetworkComponent>(network).GroundMap;
            entMan.GetComponent<WGCathedralLandComponent>(ground).Seed = seed;
            alter?.Invoke(entMan.GetComponent<WGCathedralLandComponent>(ground));
        });

        await CathedralTestGround.Done(pair, () => entMan.GetComponent<WGCathedralLandComponent>(ground).Built, 5);
        Assert.That(entMan.GetComponent<WGCathedralLandComponent>(ground).Built, Is.True, "The Shard never stood.");
        Assert.That(entMan.GetComponent<WGTimetableComponent>(ground).Table, Is.Not.Null, "It stands, and nobody has drawn its timetable.");
        await CathedralTestGround.NewTurn(pair);
        return (network, ground);
    }

    /// <summary>The church, two chapels, the steeple and the crypts stand where the plan has them, joined by stairs that work.</summary>
    [Test]
    public async Task TheShardStands()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (network, ground) = await Build(pair, 3);
        var maps = entMan.System<SharedMapSystem>();
        var land = entMan.GetComponent<WGCathedralLandComponent>(ground);
        var plan = land.Plan!;

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<WGPlanetNetworkComponent>(network);
            Assert.That(comp.LowerLayers, Has.Count.EqualTo(1));
            Assert.That(entMan.HasComponent<WGCathedralGridComponent>(ground), Is.True);
            foreach (var level in comp.Layers.Concat(comp.LowerLayers))
            {
                Assert.That(entMan.HasComponent<WGChoirHomeComponent>(level), Is.True, $"{entMan.ToPrettyString(level)} is not the Choir's own.");
                var layer = entMan.GetComponent<WGCathedralLayerComponent>(level);
                Assert.That(layer.Bearings, Is.EqualTo(plan.Bearings));
                Assert.That(layer.Radius, Is.EqualTo(Radius));
            }

            // One number for the land, for what grows on it and for the chart.
            Assert.That(entMan.GetComponent<BiomeComponent>(ground).Seed, Is.EqualTo(3));
            Assert.That(entMan.GetComponent<WGOrbitLayerComponent>(comp.OrbitMap).RadarSeed, Is.EqualTo(3));

            // What stands on the ground, by prototype.
            var standing = new Dictionary<string, List<Vector2i>>();
            var things = entMan.EntityQueryEnumerator<TransformComponent, MetaDataComponent>();
            while (things.MoveNext(out _, out var xform, out var meta))
            {
                if (xform.ParentUid == ground && xform.Anchored && meta.EntityPrototype is { } what)
                    standing.GetOrNew(what.ID).Add(new Vector2i((int) MathF.Floor(xform.LocalPosition.X), (int) MathF.Floor(xform.LocalPosition.Y)) - land.Origin);
            }

            int Count(string id) => standing.TryGetValue(id, out var where) ? where.Count : 0;

            int Posts(WGCathedralPostKind kind)
            {
                var count = 0;
                var posts = entMan.EntityQueryEnumerator<WGCathedralPostComponent, TransformComponent>();
                while (posts.MoveNext(out _, out var post, out var at))
                {
                    if (post.Kind == kind && at.ParentUid == ground)
                        count++;
                }

                return count;
            }

            Assert.Multiple(() =>
            {
                Assert.That(Count("WGCathedralAltar"), Is.EqualTo(1));
                Assert.That(Count("WGCathedralTollBier"), Is.EqualTo(1));
                Assert.That(Count("WGCathedralSingingPipe"), Is.EqualTo(8));
                Assert.That(Count("WGCathedralTollDoor"), Is.EqualTo(3));
                Assert.That(Posts(WGCathedralPostKind.Seat), Is.EqualTo(120));
                Assert.That(Posts(WGCathedralPostKind.KeptSeat), Is.EqualTo(24));
                Assert.That(Count("WGCathedralGreatDoorWest") + Count("WGCathedralGreatDoorEast"), Is.EqualTo(4));
                Assert.That(Count("WGCathedralLamp"), Is.GreaterThan(4));
            });

            // Nothing was laid on anything else that blocks the way.
            var solid = standing.Where(pair => pair.Key.EndsWith("Wall") || pair.Key.EndsWith("Column") || pair.Key.Contains("Tree"))
                .SelectMany(pair => pair.Value.Select(at => (pair.Key, at))).GroupBy(pair => pair.at).Where(group => group.Count() > 1).ToList();
            Assert.That(solid, Is.Empty, string.Join("; ", solid.Take(10).Select(group => $"{group.Key}: {string.Join(", ", group.Select(pair => pair.Key))}")));

            // The roof is on, and the biome has grown nothing indoors.
            var grid = entMan.GetComponent<MapGridComponent>(ground);
            var roof = entMan.GetComponent<RoofComponent>(ground);
            Assert.That(entMan.System<SharedRoofSystem>().IsRooved((ground, grid, roof), land.Origin + new Vector2i(0, -20)), Is.True, "It rains in the nave.");
            var indoors = standing.Where(pair => pair.Key.Contains("Tree") || pair.Key.Contains("Weeds") || pair.Key.Contains("Rock"))
                .SelectMany(pair => pair.Value).Where(at => at.X > plan.Church.Left && at.X < plan.Church.Right && at.Y > plan.Church.Bottom && at.Y < plan.Church.Top).ToList();
            Assert.That(indoors, Has.Count.LessThanOrEqualTo(2), "Only the cloister has a tree in it.");

            // Every stair has a foot to stand on and an open hole over it.
            foreach (var stair in plan.WaysDown)
            {
                Assert.That(maps.GetTileRef(ground, grid, land.Origin + stair.Tile).Tile.IsEmpty, Is.True, $"The stair at {stair.Tile} is covered over.");
                Assert.That(maps.GetTileRef(ground, grid, land.Origin + stair.Exit).Tile.IsEmpty, Is.False, $"The stair at {stair.Tile} comes out over nothing.");
            }

            var stairs = entMan.EntityQueryEnumerator<TransformComponent, MetaDataComponent>();
            var up = 0;
            while (stairs.MoveNext(out var uid, out var xform, out var meta))
            {
                if (meta.EntityPrototype?.ID != "WGCathedralStairs")
                    continue;

                up++;
                Assert.That(xform.Anchored, Is.True, $"{entMan.ToPrettyString(uid)} is loose.");
            }

            Assert.That(up, Is.EqualTo(6), "The church's stair, three in the steeple and two in the Belfry.");
            Assert.That(land.Decks.Keys, Is.EquivalentTo(new[] { 1, 2, 3, 4 }));
            foreach (var (layer, deck) in land.Decks)
            {
                var decking = entMan.GetComponent<MapGridComponent>(deck);
                Assert.That(maps.GetAllTiles(deck, decking).Count(), Is.GreaterThan(80), $"Deck {layer} is bare.");
                Assert.That(entMan.GetComponent<TransformComponent>(deck).MapUid, Is.EqualTo(comp.Layers[layer]));
                Assert.That(entMan.HasComponent<MapGridComponent>(comp.Layers[layer]), Is.False, "Ships can't fly past a map that is a grid.");
            }

            // With nobody near, the grid clean-up would take a deck for a wreck, after half an hour on a real server.
            var cleanup = entMan.System<GridCleanupSystem>();
            server.CfgMan.SetCVar(MonoCVars.GridCleanupDuration, 0f);
            foreach (var (layer, deck) in land.Decks)
                Assert.That(cleanup.WGShouldEntityCleanup(deck), Is.False, $"Deck {layer} would be cleaned up.");
            entMan.RemoveComponent<CleanupImmuneComponent>(land.Decks[1]);
            Assert.That(cleanup.WGShouldEntityCleanup(land.Decks[1]), Is.True, "Nothing would be, so this shows nothing.");
            entMan.AddComponent<CleanupImmuneComponent>(land.Decks[1]);
            server.CfgMan.SetCVar(MonoCVars.GridCleanupDuration, MonoCVars.GridCleanupDuration.DefaultValue);

            // The places that were marked on the maps.
            int Marked(string building, WGCathedralPostKind kind) => WGCathedralLandSystem.Posts(land, building, kind).Count();
            Assert.Multiple(() =>
            {
                Assert.That(Marked(WGCathedralLandSystem.ChurchName, WGCathedralPostKind.Seat), Is.EqualTo(120));
                Assert.That(Marked(WGCathedralLandSystem.ChurchName, WGCathedralPostKind.KeptSeat), Is.EqualTo(24));
                Assert.That(Marked(WGCathedralLandSystem.ChurchName, WGCathedralPostKind.Precentor), Is.EqualTo(1));
                Assert.That(Marked(WGCathedralLandSystem.ChurchName, WGCathedralPostKind.Case), Is.GreaterThanOrEqualTo(3));
                Assert.That(Marked(WGCathedralLandSystem.ChurchName, WGCathedralPostKind.Portrait), Is.EqualTo(1));
                Assert.That(Marked("Cells", WGCathedralPostKind.CellDoor), Is.EqualTo(12));
                Assert.That(Marked("Cells", WGCathedralPostKind.Station), Is.EqualTo(12));
                Assert.That(Marked("Cells", WGCathedralPostKind.Captive), Is.EqualTo(12));
                foreach (var chapel in new[] { "Belfry", "Cells" })
                {
                    Assert.That(Marked(chapel, WGCathedralPostKind.Altar), Is.GreaterThan(0), chapel);
                    Assert.That(Marked(chapel, WGCathedralPostKind.Keeper), Is.GreaterThan(0), chapel);
                    Assert.That(Marked(chapel, WGCathedralPostKind.Portrait), Is.EqualTo(2), chapel);
                }
            });
        });

        // The world has no edge: out at one side, with whatever they pull, is in at the other.
        await server.WaitAssertion(() =>
        {
            var layer = entMan.GetComponent<WGCathedralLayerComponent>(ground);
            var transform = entMan.System<SharedTransformSystem>();
            var out_ = new Angle(layer.Bearings[0] + 0.5f).ToVec();
            var walker = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, layer.Centre + out_ * (Radius - 9f)));
            var pulled = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, layer.Centre + out_ * (Radius - 10f)));
            var over = entMan.System<WGNoEdgeSystem>();
            Assert.That(over.TryCross(walker), Is.False, "They went over before they were out.");
            transform.SetWorldPosition(walker, layer.Centre + out_ * (Radius - 7.5f));
            transform.SetWorldPosition(pulled, layer.Centre + out_ * (Radius - 8.3f));
            Assert.That(entMan.System<PullingSystem>().TryStartPull(walker, pulled), Is.True);
            var between = transform.GetWorldPosition(pulled) - transform.GetWorldPosition(walker);
            var facing = transform.GetWorldRotation(walker);
            Assert.That(over.TryCross(walker), Is.True);
            var at = transform.GetWorldPosition(walker) - layer.Centre;
            Assert.Multiple(() =>
            {
                Assert.That(at.Length(), Is.EqualTo(Radius - 11f).Within(0.1f));
                Assert.That(Vector2.Dot(Vector2.Normalize(at), out_), Is.LessThan(-0.98f), "They came in on the wrong side.");
                Assert.That((transform.GetWorldPosition(pulled) - transform.GetWorldPosition(walker) - between).Length(), Is.LessThan(0.01f));
                Assert.That(transform.GetWorldRotation(walker), Is.EqualTo(facing));
                Assert.That(entMan.GetComponent<PullerComponent>(walker).Pulling, Is.EqualTo(pulled), "They lost whoever they pulled.");
            });
            entMan.DeleteEntity(walker);
            entMan.DeleteEntity(pulled);
        });

        // Somebody can stand in the nave and breathe.
        var mob = await PlanetFixture.AttachViewer(pair, ground, new Vector2(land.Origin.X + 0.5f, land.Origin.Y - 19.5f));
        await PlanetFixture.RunWorldSeconds(pair, 20f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(mob).MapUid, Is.EqualTo(ground), "They fell through the floor.");
            Assert.That(entMan.System<MobStateSystem>().IsAlive(mob), Is.True);
            Assert.That(entMan.GetComponent<DamageableComponent>(mob).TotalDamage.Float(), Is.LessThan(5f), "The nave is no place to breathe in.");
        });

        // No berries come up round them, as they would on any other world as warm as this.
        await Grow();
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.AllEntities<WGForageNodeComponent>(), Is.Empty);
            entMan.RemoveComponent<WGBarrenGroundComponent>(ground);
        });
        await Grow();
        await server.WaitAssertion(() => Assert.That(entMan.AllEntities<WGForageNodeComponent>(), Is.Not.Empty));

        async Task Grow()
        {
            var due = typeof(WGForagingSystem).GetField("_next", BindingFlags.Instance | BindingFlags.NonPublic)!;
            for (var minute = 0; minute < 8; minute++)
            {
                await server.WaitPost(() => due.SetValue(server.System<WGForagingSystem>(), TimeSpan.Zero));
                await pair.RunTicksSync(2);
            }
        }

        await pair.CleanReturnAsync();
    }
}
