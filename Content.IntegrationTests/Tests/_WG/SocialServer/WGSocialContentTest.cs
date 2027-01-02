#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Server._Mono.FireControl;
using Content.Server._NF.Atmos.Components;
using Content.Server._NF.GameRule;
using Content.Server._NF.Market.Components;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.SocialServer;
using Content.Server.Cargo.Components;
using Content.Server.GameTicking.Presets;
using Content.Server.Maps;
using Content.Shared._Mono.ShipGuns;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.CodaSites;
using Content.Shared._WG.Rests;
using Content.Shared._WG.SectorControl;
using Content.Shared.CCVar;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Construction.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.SocialServer;

/// <summary>What the social server's preset, config file, hubs, places and ship list may hold.</summary>
[TestFixture]
[TestOf(typeof(WGSocialRuleSystem))]
public sealed class WGSocialContentTest
{
    public const string Preset = "WGSocial";
    public const string Rule = "WGSocialRule";
    private const string ConfigPath = "/ConfigPresets/_WG/SocialServer/social.toml";

    /// <summary>Rule components that send events or enemies, end the shift, or spawn the main server's sector.</summary>
    private static readonly string[] Barred =
    [
        "BasicStationEventScheduler", "RampingStationEventScheduler", "NFAdventureRule", "RoundEndTimeRule",
        "MaxTimeRestartRule", "InactivityRule", "RoundstartStationVariationRule", "WGReaverCampaignRule",
        "WGAdsCampaignRule", "WGRemadeDiscoveryRule",
    ];

    private static readonly string[] Hubs =
        ["WGSocialBahama", "WGSocialTinnia", "WGSocialCaseys", "WGSocialGrifty", "WGSocialMcHobo", "WGSocialOmnichurch"];

    [Test]
    public async Task PresetHasNoEventsEnemiesOrEnd()
    {
        await using var pair = await PoolManager.GetServerClient();
        var protos = pair.Server.ProtoMan;
        await pair.Server.WaitAssertion(() =>
        {
            var preset = protos.Index<GamePresetPrototype>(Preset);
            Assert.That(preset.ShowInVote, Is.False);
            Assert.That(preset.Rules, Does.Contain(Rule));
            foreach (var id in preset.Rules)
            {
                var rule = protos.Index<EntityPrototype>(id);
                Assert.That(rule.Components.Keys.Intersect(Barred), Is.Empty, $"{id} doesn't belong on the social server.");
            }

            var maps = protos.Index<GameMapPoolPrototype>(preset.MapPool!).Maps;
            Assert.That(maps, Has.Count.EqualTo(1), "The hub is one map.");
            Assert.That(protos.HasIndex<WGSocialHubPrototype>(maps.First()), $"{maps.First()} isn't fitted out as a hub.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The names in <see cref="Barred"/> are real, so a rename can't quietly empty the check above.</summary>
    [Test]
    public async Task BarredRulesExist()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var factory = pair.Server.EntMan.ComponentFactory;
            foreach (var name in Barred)
                Assert.That(factory.TryGetRegistration(name, out _), $"{name} is no component.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>No place of the main sector may spawn, and the social places may spawn nowhere else.</summary>
    [Test]
    public async Task OnlyItsOwnPlaces()
    {
        await using var pair = await PoolManager.GetServerClient();
        var protos = pair.Server.ProtoMan;
        await pair.Server.WaitAssertion(() =>
        {
            var places = RuleOf(protos, pair.Server.EntMan).Places;
            Assert.That(places, Is.Not.Empty);
            foreach (var id in places)
            {
                var place = protos.Index(id);
                Assert.That(place.SpawnGamePreset.Select(p => p.Id), Is.EqualTo(new[] { Preset }), $"{id} spawns in other presets.");
                Assert.That(protos.HasIndex<GameMapPrototype>(id.Id), Is.False, $"{id} has a station, which brings jobs and dead drops.");
            }

            var stray = protos.EnumeratePrototypes<PointOfInterestPrototype>()
                .Where(p => p.SpawnGamePreset.Any(preset => preset.Id == Preset) && !p.ID.StartsWith("WGSocialPlace"))
                .Select(p => p.ID);
            Assert.That(stray, Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Every setting in the file exists and has the right type; the engine only logs one that doesn't.</summary>
    [Test]
    public async Task ConfigFileIsValid()
    {
        // Dirty: the file changes the server's default settings.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        await pair.Server.WaitAssertion(() =>
        {
            var config = pair.Server.ResolveDependency<IConfigurationManager>();
            var resources = pair.Server.ResolveDependency<IResourceManager>();
            using var reader = new StreamReader(resources.ContentFileRead(ConfigPath));
            var wanted = Settings(reader.ReadToEnd());
            Assert.That(wanted, Has.Count.GreaterThan(20));
            Assert.That(wanted.Where(name => name.Contains("intimacy")), Is.Empty, "The owner sets those on the server.");

            using var stream = resources.ContentFileRead(ConfigPath);
            Assert.That(wanted.Except(config.GetRegisteredCVars()), Is.Empty, "These settings don't exist.");
            // Logs an error, which fails the test, for a value of the wrong type.
            config.LoadDefaultsFromTomlStream(stream);
            Assert.That(config.GetCVar(EncountersCVars.Enabled), Is.False);
            Assert.That(config.GetCVar(SectorControlCVars.Enabled), Is.False);
            Assert.That(config.GetCVar(WGCodaSiteCVars.AutoPlace), Is.False);
            Assert.That(config.GetCVar(WGRestCVars.Count), Is.Zero);
            Assert.That(config.GetCVar(CCVars.EmergencyShuttleAutoCallTime), Is.Zero);
            Assert.That(config.GetCVar(WGStasisCVars.Enabled));
            Assert.That(config.GetCVar(CCVars.EventsEnabled), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Each ship sold is civilian, micro or small, and has no ship gun or mining laser on its grid.</summary>
    [Test]
    public async Task ShipsAreSmallAndUnarmed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var protos = pair.Server.ProtoMan;
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var ships = new List<ProtoId<VesselPrototype>>();
        await pair.Server.WaitPost(() => ships.AddRange(RuleOf(protos, em).Ships));
        Assert.That(ships, Is.Not.Empty);

        foreach (var id in ships)
        {
            await pair.Server.WaitAssertion(() =>
            {
                var vessel = protos.Index(id);
                Assert.That(vessel.Category, Is.AnyOf(VesselSize.Micro, VesselSize.Small), $"{id} is too big.");
                Assert.That(vessel.Group, Is.EqualTo(ShipyardConsoleUiKey.Shipyard), $"{id} isn't civilian.");
                Assert.That(em.System<MapLoaderSystem>().TryLoadGrid(map.MapId, vessel.ShuttlePath, out var grid), $"{id} didn't load.");

                var guns = em.EntityQueryEnumerator<FireControllableComponent, TransformComponent>();
                while (guns.MoveNext(out var gun, out _, out var xform))
                    Assert.That(xform.GridUid, Is.Not.EqualTo(grid!.Value.Owner), $"{id} has {em.ToPrettyString(gun)}.");
                em.DeleteEntity(grid!.Value.Owner);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Every fitting of every hub stands on floor with nothing solid in its tile, so any of them can be picked.</summary>
    [Test]
    [TestCaseSource(nameof(Hubs))]
    public async Task HubFittingsFit(string id)
    {
        await using var pair = await PoolManager.GetServerClient();
        var protos = pair.Server.ProtoMan;
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var hub = protos.Index<WGSocialHubPrototype>(id);
            var game = protos.Index<GameMapPrototype>(id);
            Assert.That(game.IsGrid);
            Assert.That(hub.Components.ContainsKey("BecomesStation"));
            Assert.That(em.System<MapLoaderSystem>().TryLoadGrid(map.MapId, game.MapPath, out var loaded));

            var grid = loaded!.Value;
            var maps = em.System<SharedMapSystem>();
            var turfs = em.System<TurfSystem>();
            foreach (var fitting in hub.Fittings)
            {
                Assert.That(protos.HasIndex<EntityPrototype>(fitting.Proto.Id), $"{fitting.Proto} doesn't exist.");
                foreach (var tile in fitting.Tiles)
                {
                    Assert.That(maps.TryGetTileRef(grid.Owner, grid.Comp, tile, out var turf) && !turf.Tile.IsEmpty, $"{fitting.Proto} at {tile} is in space.");
                    Assert.That(turfs.IsTileBlocked(turf, CollisionGroup.Impassable), Is.False, $"{fitting.Proto} at {tile} is blocked.");
                }
            }

            em.DeleteEntity(grid.Owner);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>New Nash brings its own way in, shipyard, cryo pods and cargo orders. Nobody can sell goods or buy guns on it.</summary>
    [Test]
    public async Task NashIsReadyAndBuysNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            var game = pair.Server.ProtoMan.Index<GameMapPrototype>("WGSocialNash");
            Assert.That(em.System<MapLoaderSystem>().TryLoadMap(game.MapPath, out var map, out var grids));
            Assert.That(grids, Has.Count.EqualTo(1), "The first grid is made the station, so there may be only one.");

            foreach (var id in new[] { "SpawnPointLatejoin", "SpawnPointObserver", "ComputerShipyard", "MachineCryoSleepPod" })
                Assert.That(CountOf<MetaDataComponent>(meta => meta.EntityPrototype?.ID == id), Is.Positive, $"New Nash has no {id}.");

            foreach (var id in new[] { "VendingMachineAmmoPOI", "LessLethalVendingMachinePOI" })
                Assert.That(CountOf<MetaDataComponent>(meta => meta.EntityPrototype?.ID == id), Is.Zero, $"New Nash has {id}.");

            Assert.That(CountOf<CargoOrderConsoleComponent>(), Is.Positive);
            Assert.That(CountOf<CargoPalletConsoleComponent>(), Is.Zero);
            Assert.That(CountOf<MarketConsoleComponent>(), Is.Zero);
            Assert.That(CountOf<GasSaleConsoleComponent>(), Is.Zero);

            em.DeleteEntity(map!.Value.Owner);

            int CountOf<T>(Func<T, bool>? wanted = null) where T : IComponent
            {
                var count = 0;
                var query = em.AllEntityQueryEnumerator<T, TransformComponent>();
                while (query.MoveNext(out _, out var comp, out var xform))
                {
                    if (xform.MapUid == map!.Value.Owner && (wanted == null || wanted(comp)))
                        count++;
                }

                return count;
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What is taken off the cargo list exists, and no ship gun or ship ammo is left on it.</summary>
    [Test]
    public async Task CargoHasNoShipWeapons()
    {
        await using var pair = await PoolManager.GetServerClient();
        var protos = pair.Server.ProtoMan;
        var factory = pair.Server.EntMan.ComponentFactory;
        await pair.Server.WaitAssertion(() =>
        {
            var rule = RuleOf(protos, pair.Server.EntMan);
            var goods = protos.EnumeratePrototypes<CargoProductPrototype>().ToList();
            var categories = rule.UnsoldCategories.ToHashSet();
            var unsold = rule.UnsoldGoods.ToHashSet();
            Assert.That(categories, Is.Not.Empty);
            foreach (var category in categories)
                Assert.That(goods.Any(good => good.Category == category), $"Nothing is in {category}.");
            foreach (var id in unsold)
                Assert.That(protos.HasIndex(id), $"{id} doesn't exist.");

            var left = goods.Where(good => good.Group == "market" && !categories.Contains(good.Category)
                && !unsold.Contains(good.ID)).ToList();
            Assert.That(left, Is.Not.Empty);
            foreach (var good in left)
            {
                var product = protos.Index<EntityPrototype>(good.Product);
                if (product.TryComp<FlatpackComponent>(out var pack, factory) && pack.Entity is { } inside)
                    product = protos.Index<EntityPrototype>(inside);
                Assert.That(product.HasComp<ShipGunClassComponent>(factory), Is.False, $"{good.ID} is a ship gun.");
            }
        });
        await pair.CleanReturnAsync();
    }

    private static WGSocialRuleComponent RuleOf(IPrototypeManager protos, IEntityManager em)
    {
        Assert.That(protos.Index<EntityPrototype>(Rule).TryComp<WGSocialRuleComponent>(out var rule, em.ComponentFactory));
        return rule!;
    }

    /// <summary>The full names of the settings in a config file.</summary>
    private static HashSet<string> Settings(string toml)
    {
        var found = new HashSet<string>();
        var section = string.Empty;
        foreach (var raw in toml.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
                section = line.Trim('[', ']');
            else if (line.Length > 0 && line[0] != '#')
                Assert.That(found.Add($"{section}.{line.Split('=')[0].Trim()}"), $"{line} is set twice.");
        }

        return found;
    }
}
