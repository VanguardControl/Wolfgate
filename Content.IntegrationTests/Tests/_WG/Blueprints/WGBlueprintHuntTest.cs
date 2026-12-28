#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server._WG.Blueprints;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server.Database;
using Content.Server.Parallax;
using Content.Server.Power.Components;
using Content.Server.Preferences.Managers;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Blueprints;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Preferences;
using Content.Shared.Salvage;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Blueprints;

/// <summary>Where a hunt goes, where it hides its shards, what ground it holds, and who may start one.</summary>
[TestFixture]
[TestOf(typeof(WGBlueprintSystem))]
public sealed class WGBlueprintHuntTest
{
    private const string First = "WGPatternOmnitool";
    private const string Second = "WGPatternJetpackBlack";
    private const string Third = "WGPatternAdminGlasses";

    /// <summary>A stand-in world ground with floor over its sites, and a ship with a research server and consoles.</summary>
    private sealed class Scene
    {
        public EntityUid GroundMap;
        public EntityUid ShipMap;
        public Entity<MapGridComponent> Ground;
        public WGPlanetPoiComponent Record = default!;
        public Entity<MapGridComponent> Ship;
        public List<Entity<WGBlueprintLocatorComponent>> Consoles = new();
    }

    /// <summary>Builds a scene on the server thread, one Moderate site for each bounds given.</summary>
    private static Scene Build(TestPair pair, int consoles, params Box2i[] sites)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
        var scene = new Scene();

        scene.GroundMap = maps.CreateMap(out var groundMapId);
        scene.Ground = maps.CreateGridEntity(groundMapId);
        scene.Record = entMan.AddComponent<WGPlanetPoiComponent>(scene.Ground.Owner);
        scene.Record.NetworkReady = true;
        foreach (var bounds in sites)
        {
            for (var x = bounds.Left; x < bounds.Right; x++)
            for (var y = bounds.Bottom; y < bounds.Top; y++)
            {
                maps.SetTile(scene.Ground.Owner, scene.Ground.Comp, new Vector2i(x, y), floor);
            }

            // As the world makes them: no list of tiles, which only a site with a footpath has.
            scene.Record.Sites.Add(new WGPlanetPoiSite
            {
                Name = "wg-poi-asclepiu-research",
                Bounds = bounds,
                Difficulty = DifficultyRating.Moderate,
                Signal = EntityUid.Invalid,
            });
        }

        scene.ShipMap = maps.CreateMap(out var shipMapId);
        scene.Ship = maps.CreateGridEntity(shipMapId);
        for (var x = 0; x <= consoles; x++)
        {
            maps.SetTile(scene.Ship.Owner, scene.Ship.Comp, new Vector2i(x, 0), floor);
        }

        entMan.SpawnEntity("ResearchAndDevelopmentServer", new EntityCoordinates(scene.Ship.Owner, 0.5f, 0.5f));
        for (var i = 0; i < consoles; i++)
        {
            var uid = entMan.SpawnEntity("ComputerResearchAndDevelopment", new EntityCoordinates(scene.Ship.Owner, 1.5f + i, 0.5f));
            // Without a receiver it counts as powered.
            entMan.RemoveComponent<ApcPowerReceiverComponent>(uid);
            var comp = entMan.GetComponent<WGBlueprintLocatorComponent>(uid);
            comp.Fees = new[] { 0, 0, 0 };
            scene.Consoles.Add((uid, comp));
        }

        return scene;
    }

    private static async Task CleanUp(TestPair pair, Scene scene)
    {
        await pair.Server.WaitPost(() =>
        {
            pair.Server.EntMan.DeleteEntity(scene.GroundMap);
            pair.Server.EntMan.DeleteEntity(scene.ShipMap);
        });
    }

    /// <summary>Two hunts on sites that share a chunk: it stays held until the last of them lets go, however each ends.</summary>
    [Test]
    public async Task AHuntHoldsItsGroundUntilItsSiteIsFree()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var biomes = server.System<BiomeSystem>();
        var blueprints = server.System<WGBlueprintSystem>();
        var transforms = server.System<SharedTransformSystem>();
        Scene scene = default!;

        await server.WaitAssertion(() =>
        {
            // Chunks are 8 tiles wide, so the sites both stand on the one at 0, 0 and the second also on the one at 8, 0.
            scene = Build(pair, 2, new Box2i(0, 0, 6, 6), new Box2i(6, 0, 12, 6));
            entMan.AddComponent<BiomeComponent>(scene.Ground.Owner);
            var shared = Vector2i.Zero;
            var other = new Vector2i(8, 0);
            var one = scene.Consoles[0];
            var two = scene.Consoles[1];

            bool Held(Vector2i chunk) => biomes.WgIsHeld(scene.Ground.Owner, chunk);

            void Locate(Entity<WGBlueprintLocatorComponent> console, string pattern)
            {
                console.Comp.NextHunt = TimeSpan.Zero;
                Assert.That(blueprints.TryLocate(console, console, new List<string> { pattern }, out var error), Is.True, error);
            }

            Locate(one, First);
            Assert.That(Held(shared), Is.True, "A running hunt does not hold its site's ground.");
            Locate(two, Second);
            Assert.That(Held(other), Is.True, "The two hunts do not hold both sites' ground.");

            // Abandoned.
            blueprints.Abandon(one);
            Assert.That(Held(shared), Is.True, "Ending one hunt let go of ground another still holds.");

            // Its shard carried off the site: the site is given back while the hunt runs on.
            var taken = two.Comp.Hunt!.Shards.Single();
            transforms.SetCoordinates(taken, new EntityCoordinates(scene.Ship.Owner, 0.5f, 0.5f));
            blueprints.ReleaseEmptySites();
            Assert.That(two.Comp.Hunt, Is.Not.Null, "Taking the shard off the site ended the hunt.");
            Assert.That(Held(shared) || Held(other), Is.False, "A site with no shard left in it is still held.");
            Assert.That(scene.Record.Sites.All(site => site.BlueprintClaim == null), Is.True, "A site with no shard left in it is still claimed.");
            blueprints.Abandon(two);

            // Every shard used up.
            Locate(one, First);
            entMan.DeleteEntity(one.Comp.Hunt!.Shards.Single());
            Assert.That(one.Comp.Hunt, Is.Null, "The hunt outlived its shards.");
            Assert.That(Held(shared) || Held(other), Is.False, "A finished hunt still holds ground.");

            // The console taken apart.
            Locate(two, Second);
            Assert.That(Held(shared), Is.True);
            entMan.DeleteEntity(two.Owner);
            Assert.That(Held(shared) || Held(other), Is.False, "A console taken apart still holds ground.");
        });

        await CleanUp(pair, scene);
        await pair.CleanReturnAsync();
    }

    /// <summary>Shards go in the crates of a sleeping site first, then on floor nothing stands on, never all in one spot.</summary>
    [Test]
    public async Task ShardsGoInCratesThenOnFreeFloor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var blueprints = server.System<WGBlueprintSystem>();
        var containers = server.System<SharedContainerSystem>();
        Scene scene = default!;
        var crate = EntityUid.Invalid;
        var middle = new Vector2i(3, 3);

        await server.WaitPost(() =>
        {
            scene = Build(pair, 1, new Box2i(0, 0, 6, 6));
            crate = entMan.SpawnEntity("CrateGenericSteel", new EntityCoordinates(scene.Ground.Owner, 1.5f, 1.5f));
            entMan.SpawnEntity("WallSolid", new EntityCoordinates(scene.Ground.Owner, middle.X + 0.5f, middle.Y + 0.5f));
        });

        // The wall has to be in the physics lookup before a tile reads as blocked.
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            // A site nobody is near is paused, crates and all.
            server.System<MetaDataSystem>().SetEntityPaused(crate, true);

            var console = scene.Consoles[0];
            Assert.That(blueprints.TryLocate(console, console, new List<string> { First, Second, Third }, out var error), Is.True, error);

            var inCrate = 0;
            var tiles = new List<Vector2i>();
            foreach (var shard in console.Comp.Hunt!.Shards)
            {
                if (containers.TryGetContainingContainer((shard, null, null), out var container))
                {
                    Assert.That(container.Owner, Is.EqualTo(crate));
                    inCrate++;
                    continue;
                }

                tiles.Add(maps.LocalToTile(scene.Ground.Owner, scene.Ground.Comp, entMan.GetComponent<TransformComponent>(shard).Coordinates));
            }

            Assert.That(inCrate, Is.EqualTo(1), "The sleeping crate got no shard.");
            Assert.That(tiles, Has.Count.EqualTo(2));
            Assert.That(tiles, Is.Unique, "The shards on the floor lie in one spot.");
            Assert.That(tiles, Does.Not.Contain(middle), "A shard lies inside a wall.");
        });

        await CleanUp(pair, scene);
        await pair.CleanReturnAsync();
    }

    /// <summary>A cleared site is passed over until it has had its time to fill back up, and a pocket world always is.</summary>
    [Test]
    public async Task ClearedSitesRecoverAndPocketWorldsAreLeftAlone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var blueprints = server.System<WGBlueprintSystem>();
        Scene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = Build(pair, 1, new Box2i(0, 0, 6, 6));
            var console = scene.Consoles[0];
            var site = scene.Record.Sites[0];
            var request = new List<string> { First };
            var now = server.Timing.CurTime;

            site.Cleared = true;
            site.ClearedAt = now;
            Assert.That(blueprints.TryLocate(console, console, request, out var error), Is.False, "A hunt took a site just cleared.");
            Assert.That(error, Is.EqualTo("wg-blueprint-locator-no-site"));

            site.ClearedAt = now - TimeSpan.FromHours(1);

            var network = entMan.Spawn(null, MapCoordinates.Nullspace);
            var comp = entMan.AddComponent<WGPlanetNetworkComponent>(network);
            comp.GroundMap = scene.Ground.Owner;
            comp.Surface = "WGSurfaceVestigia";
            Assert.That(blueprints.TryLocate(console, console, request, out error), Is.False, "A hunt was sent to a pocket world.");
            Assert.That(error, Is.EqualTo("wg-blueprint-locator-no-site"));

            entMan.DeleteEntity(network);
            Assert.That(blueprints.TryLocate(console, console, request, out error), Is.True, error);
            Assert.That(site.Cleared, Is.False, "The site was not opened again.");
        });

        await CleanUp(pair, scene);
        await pair.CleanReturnAsync();
    }

    /// <summary>A console with access set on it starts and drops hunts only for those who have it.</summary>
    [Test]
    public async Task ALockedConsoleRefusesStrangers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var readers = server.System<AccessReaderSystem>();
        Scene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = Build(pair, 1, new Box2i(0, 0, 6, 6));
            var console = scene.Consoles[0];
            var stranger = entMan.SpawnEntity("MobHuman", new EntityCoordinates(scene.Ship.Owner, 0.5f, 0.5f));
            Assert.That(readers.GetMainAccessReader(console, out var found), Is.True);
            var reader = found!.Value;

            void Send<T>(T message) where T : BoundUserInterfaceMessage
            {
                message.Actor = stranger;
                entMan.EventBus.RaiseLocalEvent(console.Owner, message);
            }

            readers.SetAccesses(reader.Owner, reader.Comp, new List<ProtoId<AccessLevelPrototype>> { "Captain" });
            Send(new WGBlueprintLocateMessage(new List<string> { First }));
            Assert.That(console.Comp.Hunt, Is.Null, "A stranger started a hunt at a locked console.");

            readers.SetAccesses(reader.Owner, reader.Comp, new List<ProtoId<AccessLevelPrototype>>());
            Send(new WGBlueprintLocateMessage(new List<string> { First }));
            Assert.That(console.Comp.Hunt, Is.Not.Null, "An open console refused a hunt.");

            readers.SetAccesses(reader.Owner, reader.Comp, new List<ProtoId<AccessLevelPrototype>> { "Captain" });
            Send(new WGBlueprintAbandonMessage());
            Assert.That(console.Comp.Hunt, Is.Not.Null, "A stranger dropped a hunt at a locked console.");
        });

        await CleanUp(pair, scene);
        await pair.CleanReturnAsync();
    }

    /// <summary>What points don't cover comes out of the bank, and the ledger names the hunt.</summary>
    [Test]
    public async Task TheBankPaysTheRestAndTheLedgerSaysWhy()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var bank = server.System<BankSystem>();
        var blueprints = server.System<WGBlueprintSystem>();
        var ledger = server.System<WGBankLedgerSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var session = pair.Player!;
        var slot = 0;
        var note = string.Empty;
        var flush = Task.CompletedTask;
        Scene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = Build(pair, 1, new Box2i(0, 0, 6, 6));
            var console = scene.Consoles[0];
            console.Comp.Fees = new[] { 300, 300, 300 };
            note = server.ResolveDependency<ILocalizationManager>().GetString("wg-blueprint-ledger-note");

            var payer = entMan.SpawnEntity("MobHuman", new EntityCoordinates(scene.Ship.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<BankAccountComponent>(payer);
            server.PlayerMan.SetAttachedEntity(session, payer);

            var preferences = prefs.GetPreferences(session.UserId);
            slot = preferences.SelectedCharacterIndex;
            Assert.That(bank.TryBankDeposit(session, preferences, (HumanoidCharacterProfile) preferences.SelectedCharacter, 1000, out _), Is.True);
            Assert.That(blueprints.TryLocate(console, payer, new List<string> { First }, out var error), Is.True, error);
            flush = ledger.FlushAsync();
        });
        await flush;

        var rows = await db.GetBankLedgerAsync(session.UserId.UserId, slot, 1);
        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].Amount, Is.EqualTo(-300), "The bank did not pay the whole fee of a server with no points.");
            Assert.That((WGBankLedgerKind) rows[0].Kind, Is.EqualTo(WGBankLedgerKind.Purchase));
            Assert.That(rows[0].Note, Is.EqualTo(note));
        });

        await CleanUp(pair, scene);
        await pair.CleanReturnAsync();
    }
}
