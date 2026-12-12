#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Warps;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Item;
using Content.Shared.VendingMachines;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.MoyoOutpost;

/// <summary>
/// The Last Light: its stock carries every piece of Moyo gear, and its grid loads with air, its vendor and six docks
/// facing open space.
/// </summary>
[TestFixture]
public sealed class LastLightTest
{
    private const string MapPath = "/Maps/_WG/MoyoOutpost/last_light.yml";
    private static readonly ProtoId<VendingMachineInventoryPrototype> Stock = "WGMoyoOutpostInventory";
    private static readonly EntProtoId Vendor = "WGVendingMachineMoyoOutpost";

    /// <summary>Moyo gear goes by these words in its ID.</summary>
    private static readonly Regex MoyoGear = new("Moyo|Abyss|Laminar|DeepBlue", RegexOptions.Compiled);

    /// <summary>Moyo items the outpost doesn't sell, and why.</summary>
    private static readonly HashSet<string> NotStocked = new()
    {
        "WGDeepBluePack1", // the one-pack stack the survival kit holds; the stock sells WGDeepBluePack
        "WGFoodMeatMoyo", // butchered from a Moyo, not gear
        "WGFishLegendAbyssalAngler", // a legendary catch from Fishing, not Moyo gear
    };

    /// <summary>Every spawnable Moyo item is in the outpost's stock, unless it is named in <see cref="NotStocked"/>.</summary>
    [Test]
    public async Task StockCoversMoyoGear()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var stock = protoMan.Index(Stock);
            var sold = stock.StartingInventory.Keys.ToHashSet();
            var missing = new List<string>();

            foreach (var proto in protoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || proto.HideSpawnMenu || !proto.ID.StartsWith("WG") || !MoyoGear.IsMatch(proto.ID))
                    continue;
                if (!proto.TryComp<ItemComponent>(out _, factory)
                    || proto.TryComp<OrganComponent>(out _, factory)
                    || proto.TryComp<BodyPartComponent>(out _, factory))
                    continue;
                if (!sold.Contains(proto.ID) && !NotStocked.Contains(proto.ID))
                    missing.Add(proto.ID);
            }

            Assert.That(missing, Is.Empty,
                $"Add these to {Stock} in Resources/Prototypes/_WG/MoyoOutpost/vendor.yml, or to NotStocked with a reason.");

            foreach (var id in sold)
            {
                Assert.That(protoMan.HasIndex<EntityPrototype>(id), $"{Stock} sells {id}, which doesn't exist.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The grid loads with its vendor, six docking locks that face open space, and air on every open floor tile.</summary>
    [Test]
    public async Task GridLoads()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var loader = server.System<MapLoaderSystem>();
        var maps = server.System<SharedMapSystem>();
        var atmos = server.System<AtmosphereSystem>();

        await server.WaitAssertion(() =>
        {
            maps.CreateMap(out var mapId);
            Assert.That(loader.TryLoadGrid(mapId, new ResPath(MapPath), out var loaded), $"{MapPath} should load.");
            var grid = loaded!.Value;

            var vendors = 0;
            var docks = 0;
            var warps = 0;
            var query = em.AllEntityQueryEnumerator<TransformComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out var xform, out var meta))
            {
                if (xform.GridUid != grid.Owner)
                    continue;
                if (meta.EntityPrototype?.ID == Vendor)
                    vendors++;
                if (em.HasComponent<WarpPointComponent>(uid))
                    warps++;
                if (!em.HasComponent<DockingComponent>(uid))
                    continue;

                docks++;
                var tile = maps.TileIndicesFor(grid.Owner, grid.Comp, xform.Coordinates);
                var ahead = tile + xform.LocalRotation.GetDir().ToIntVec();
                Assert.That(maps.GetTileRef(grid.Owner, grid.Comp, ahead).Tile.IsEmpty, Is.True,
                    $"The dock at {tile} faces {xform.LocalRotation.GetDir()} into a floor tile, not open space.");
            }

            Assert.That(vendors, Is.EqualTo(1), "The outpost should have one outfitter.");
            Assert.That(docks, Is.EqualTo(6), "The ring should hold six docking locks.");
            Assert.That(warps, Is.EqualTo(1), "The outpost should have one warp point for ghosts and admins.");

            var airless = new List<Vector2i>();
            foreach (var tile in maps.GetAllTiles(grid.Owner, grid.Comp))
            {
                if (atmos.IsTileAirBlocked(grid.Owner, tile.GridIndices, mapGridComp: grid.Comp))
                    continue;

                var mix = atmos.GetTileMixture(grid.Owner, null, tile.GridIndices);
                if (mix == null || mix.Pressure < 90f)
                    airless.Add(tile.GridIndices);
            }

            Assert.That(airless, Is.Empty, "Every open floor tile should start with air; rerun RegenerateMap.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Tool, not a check: loads the raw grid that Tools/_WG/MoyoOutpost/build_last_light.py writes, fills its air and
    /// saves it back through the engine. Run it by name with WG_LAST_LIGHT_MAP set to the map file's full path.
    /// </summary>
    [Test]
    [Explicit]
    public async Task RegenerateMap()
    {
        var path = Environment.GetEnvironmentVariable("WG_LAST_LIGHT_MAP");
        Assert.That(path, Is.Not.Null.And.Not.Empty, "Set WG_LAST_LIGHT_MAP to the map file's full path.");

        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var loader = server.System<MapLoaderSystem>();
        var maps = server.System<SharedMapSystem>();
        var atmos = server.System<AtmosphereSystem>();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            maps.CreateMap(out var mapId);
            using var reader = new StringReader(File.ReadAllText(path!));
            Assert.That(loader.TryLoadGrid(mapId, reader, path!, out var loaded), "The raw map should load.");
            var grid = loaded!.Value.Owner;
            em.EnsureComponent<GridAtmosphereComponent>(grid);
            atmos.WgFixGridAtmos(grid);

            using var writer = new StringWriter();
            Assert.That(loader.TrySaveGrid(grid, writer), "The grid should save.");
            File.WriteAllText(path!, writer.ToString());
        });

        await pair.CleanReturnAsync();
    }
}
