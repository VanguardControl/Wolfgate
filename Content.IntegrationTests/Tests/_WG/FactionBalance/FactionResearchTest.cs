using System.Collections.Generic;
using System.Linq;
using Content.Server._Mono.Research.PointDiskPrinter.Components;
using Content.Server._NF.GameRule;
using Content.Server._WG.Blueprints;
using Content.Server.Research.Components;
using Content.Server.Research.Systems;
using Content.Shared._WG.Blueprints;
using Content.Shared.Access.Components;
using Content.Shared.Prototypes;
using Content.Shared.Research.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.FactionBalance;

/// <summary>
/// Checks that every faction station's data farm is linked, powered and worth the same, whether pattern hunts are on
/// (Blueprints) or not, that its R&D consoles may spend the points, and that nothing claims points it can't pay.
/// </summary>
[TestFixture]
public sealed class FactionResearchTest
{
    /// <summary>What a faction station's own data farm pays a second.</summary>
    private const int StationPointsPerSecond = 35;

    /// <summary>The same on the maps of a Hyperwar round with hunts off.</summary>
    private const int HyperwarPointsPerSecond = 600;

    [TestCase("HeliosFortress", 2, "PDV")]
    [TestCase("HeliosFortressHyperwar", 2, "PDV")]
    [TestCase("Hokkaido", 1, "Mieyo")]
    [TestCase("TSFMCHalcyon", 4, "Tsfmc")]
    [TestCase("TSFMCHalcyonHyperwar", 4, "Tsfmc")]
    [TestCase("USSPCamelot", 5, "USSP", "Viper")]
    [TestCase("WGAsfLantern", 1, "WGAsf")]
    public async Task FactionStationsEarnTheSame(string poi, int consoles, params string[] access)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.ResolveDependency<IEntityManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var loader = entities.System<MapLoaderSystem>();
        var maps = entities.System<SharedMapSystem>();
        MapId mapId = default;
        EntityUid grid = default;

        await server.WaitAssertion(() =>
        {
            // The pool's rounds have no worlds; hunts would leave the stage to points research.
            server.CfgMan.SetCVar(WGBlueprintCVars.SpaceOnly, true);
            maps.CreateMap(out mapId);
            var station = prototypes.Index<PointOfInterestPrototype>(poi);
            Assert.That(loader.TryLoadGrid(mapId, station.GridPath, out var loaded), Is.True, $"{poi} loads as a grid.");
            grid = loaded!.Value.Owner;
        });

        // APC supply ramps up over several seconds.
        await server.WaitRunTicks(1800);

        await server.WaitAssertion(() =>
        {
            var research = entities.System<ResearchSystem>();
            var servers = 0;
            var query = entities.EntityQueryEnumerator<ResearchServerComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var comp, out var xform))
            {
                if (xform.GridUid != grid)
                    continue;

                servers++;
                Assert.That(comp.Points, Is.Positive, $"{entities.ToPrettyString(uid)} on {poi} earned nothing while hunts are on.");
                Assert.That(research.GetPointsPerSecond(uid, comp), Is.EqualTo(StationPointsPerSecond),
                    $"{entities.ToPrettyString(uid)} on {poi} earns something else while hunts are on.");
                // Points research, as it is with pattern hunts switched off.
                server.CfgMan.SetCVar(WGBlueprintCVars.Enabled, false);
                var rate = research.GetPointsPerSecond(uid, comp);
                server.CfgMan.SetCVar(WGBlueprintCVars.Enabled, true);
                Assert.That(rate, Is.EqualTo(poi.EndsWith("Hyperwar") ? HyperwarPointsPerSecond : StationPointsPerSecond),
                    $"{entities.ToPrettyString(uid)} on {poi} has a different data farm from the other factions.");
            }

            Assert.That(servers, Is.EqualTo(1), $"{poi} should have one research server.");

            // Without access set a console can't spend the station's points, and whoever pays at it uses their own bank.
            var blueprints = entities.System<WGBlueprintSystem>();
            var found = 0;
            var consoleQuery = entities.EntityQueryEnumerator<WGBlueprintLocatorComponent, AccessReaderComponent, TransformComponent>();
            while (consoleQuery.MoveNext(out var uid, out _, out var reader, out var xform))
            {
                if (xform.GridUid != grid)
                    continue;

                found++;
                var lists = reader.AccessLists;
                Assert.That(lists.SelectMany(list => list).Select(level => level.Id), Is.EquivalentTo(access), $"{entities.ToPrettyString(uid)} on {poi} has the wrong access.");
                Assert.That(lists.All(list => list.Count == 1), Is.True, $"{entities.ToPrettyString(uid)} on {poi} asks for more than one access at once.");
                Assert.That(research.TryGetClientServer(uid, out var linked, out _), Is.True);
                Assert.That(blueprints.PointsUsable(uid, linked!.Value), Is.True);
            }

            Assert.That(found, Is.EqualTo(consoles), $"{poi} has another number of R&D consoles.");

            // A disk terminal prints the points for whoever may spend them.
            var terminalQuery = entities.EntityQueryEnumerator<PointDiskConsoleComponent, TransformComponent>();
            while (terminalQuery.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid != grid)
                    continue;

                Assert.That(entities.TryGetComponent(uid, out AccessReaderComponent reader), Is.True, $"{entities.ToPrettyString(uid)} on {poi} has no access set.");
                var lists = reader.AccessLists;
                Assert.That(lists.SelectMany(list => list).Select(level => level.Id), Is.EquivalentTo(access));
            }
            maps.DeleteMap(mapId);
            server.CfgMan.SetCVar(WGBlueprintCVars.SpaceOnly, WGBlueprintCVars.SpaceOnly.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A server only counts the points of its clients, so a point source that isn't one never pays.</summary>
    [Test]
    public async Task PointSourcesAreClients()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var dead = new List<string>();
            foreach (var proto in prototypes.EnumeratePrototypes<EntityPrototype>())
            {
                if (!proto.Abstract && proto.HasComponent<ResearchPointSourceComponent>(factory)
                    && !proto.HasComponent<ResearchClientComponent>(factory))
                    dead.Add(proto.ID);
            }

            Assert.That(dead, Is.Empty, "Point sources no research server counts: " + string.Join(", ", dead));
        });

        await pair.CleanReturnAsync();
    }
}
