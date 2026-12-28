#nullable enable
using System.Linq;
using Content.Server._WG.Blueprints;
using Content.Server.Anomaly;
using Content.Server.Anomaly.Components;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.Research.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Blueprints;
using Content.Shared.Anomaly.Components;
using Content.Shared.CCVar;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.Salvage;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Blueprints;

/// <summary>What points buy beside the hunts, what it costs whom, and where the points come from.</summary>
[TestFixture]
[TestOf(typeof(WGBlueprintSystem))]
public sealed class WGBlueprintPriceTest
{
    /// <summary>For sale at 20,000, and every server knows what it stands behind.</summary>
    private const string Parts = "AdvancedParts";
    private const int PartsCost = 20000;

    /// <summary>For sale, behind <see cref="Parts"/>.</summary>
    private const string BetterParts = "SuperParts";

    /// <summary>Hunted, and every server is ready for it.</summary>
    private const string Special = "SmartWeaponry";

    private static readonly Box2i Site = new(0, 0, 8, 8);

    /// <summary>
    /// Each ship that has bought a technology takes a fifth off its price for the others, down to 40%. Points don't buy what
    /// is hunted, known or not ready, nor at a console that can't spend them.
    /// </summary>
    [Test]
    public async Task BuyingTakesThePriceOfTheMoment()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 6, Site);
            var research = server.System<ResearchSystem>();
            Assert.That(server.ProtoMan.Index<TechnologyPrototype>(Parts).Cost, Is.EqualTo(PartsCost), "Test setup: another price.");

            string Refused(WGBlueprintScene.Ship ship, string technology, int most = int.MaxValue)
            {
                Assert.That(scene.Blueprints.TryBuy(ship.Console, ship.Console, technology, most, out var error), Is.False, $"{technology} was bought.");
                return error;
            }

            void Give(WGBlueprintScene.Ship ship, int points) => research.ModifyServerPoints(ship.Server, points - scene.Points(ship));

            var paid = new[] { 20000, 16000, 12000, 8000, 8000 };
            for (var i = 0; i < paid.Length; i++)
            {
                var ship = scene.Ships[i];
                Give(ship, paid[i] - 1);
                Assert.That(Refused(ship, Parts), Is.EqualTo("wg-codex-buy-no-points"));
                Give(ship, PartsCost);
                Assert.That(Refused(ship, Parts, paid[i] - 1), Is.EqualTo("wg-codex-buy-dearer"), "It costs more than the window showed.");
                Assert.That(scene.Points(ship), Is.EqualTo(PartsCost), "A refused purchase took points.");
                Assert.That(scene.Blueprints.TryBuy(ship.Console, ship.Console, Parts, paid[i], out var error), Is.True, error);
                Assert.That(scene.Points(ship), Is.EqualTo(PartsCost - paid[i]), $"The wrong price with {i} other buyers.");
                var known = entMan.GetComponent<TechnologyDatabaseComponent>(ship.Server).UnlockedTechnologies;
                Assert.That(known, Does.Contain(Parts));
                Assert.That(Refused(ship, Parts), Is.EqualTo("wg-codex-buy-invalid"), "A known technology was sold again.");
            }

            var last = scene.Ships[5];
            Give(last, 1000000);
            Assert.That(Refused(last, Special), Is.EqualTo("wg-codex-buy-invalid"), "Points bought a technology that has to be hunted.");
            Assert.That(Refused(last, "DataFarmingTechnology"), Is.EqualTo("wg-codex-buy-invalid"));
            Assert.That(Refused(last, "TsfAdvancedWeapons"), Is.EqualTo("wg-codex-buy-invalid"), "An ordinary server learned a faction's technology.");
            Assert.That(Refused(last, BetterParts), Is.EqualTo("wg-codex-buy-prerequisites"));

            // Late in the round it is cheap for everybody, and not cheaper still for the other buyers.
            scene.Cfg.SetCVar(WGBlueprintCVars.PriceDropStart, -2f);
            scene.Cfg.SetCVar(WGBlueprintCVars.PriceDropEnd, -1f);
            var parts = server.ProtoMan.Index<TechnologyPrototype>(Parts);
            var better = server.ProtoMan.Index<TechnologyPrototype>(BetterParts);
            Assert.That(scene.Blueprints.Price(last.Server, parts), Is.EqualTo(8000));
            Assert.That(scene.Blueprints.Price(last.Server, better), Is.EqualTo(10000));

            // As on a station that many share.
            entMan.RemoveComponent<ShuttleDeedComponent>(last.Grid.Owner);
            Assert.That(Refused(last, Parts), Is.EqualTo("wg-codex-buy-no-access"), "Anybody can spend a shared server's points.");

            var tally = server.System<WGBlueprintTallySystem>().Lines();
            Assert.That(tally.Any(line => line.StartsWith("bought for") && line.Contains(Parts)), Is.True, "The tally misses the purchases.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A faction's server charges by the members online, civilians included, and by the most of them lately. The same goes for
    /// its hunts. An ordinary server has no crew.
    /// </summary>
    [Test]
    public async Task ASmallFactionPaysLess()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1);
            scene.AddSite(Site, DifficultyRating.Hazardous);
            var ship = scene.Ships[0];
            var blueprints = scene.Blueprints;
            var research = server.System<ResearchSystem>();
            var parts = server.ProtoMan.Index<TechnologyPrototype>(Parts);
            Assert.That(blueprints.CrewOf(ship.Server), Is.Null, "An ordinary ship's server has a faction.");
            Assert.That(blueprints.Price(ship.Server, parts), Is.EqualTo(PartsCost));

            scene.GiveServer(ship, "ResearchAndDevelopmentServerTSFMC");
            var faction = ship.Server;
            var body = scene.Somebody(ship, 2.5f, "Tsfmc");
            entMan.EnsureComponent<CompanyComponent>(body).CompanyName = "TSFCivilian";
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);

            blueprints.CountCrews();
            Assert.That(blueprints.CrewOf(faction), Is.EqualTo(1));
            Assert.That(blueprints.Price(faction, parts), Is.EqualTo(PartsCost / 2));

            // Logging off changes nothing for a while.
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            blueprints.CountCrews();
            Assert.That(blueprints.CrewOf(faction), Is.EqualTo(1), "Logging off for a moment changes the price.");

            // Points pay all of a Lost fee, and half of it is all there is to pay.
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeLost, 400);
            research.ModifyServerPoints(faction, 1000 - scene.Points(ship));
            var hunt = scene.Locate(ship, ["WGPatternMirrorShield"], body);
            Assert.That(hunt.CrewShare, Is.EqualTo(0.5f));
            Assert.That(scene.Points(ship), Is.EqualTo(800), "A small faction doesn't pay half the fee.");
            blueprints.Abandon(faction);

            scene.Cfg.SetCVar(WGBlueprintCVars.CrewSmall, 0);
            scene.Cfg.SetCVar(WGBlueprintCVars.CrewFull, 1);
            Assert.That(blueprints.Price(faction, parts), Is.EqualTo(PartsCost), "A full crew pays less.");
            scene.Locate(ship, ["WGPatternMirrorShield"], body);
            Assert.That(scene.Points(ship), Is.EqualTo(400));
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The server USSP and Viper share counts the members of both, and nobody else's. A count is forgotten once it is older than
    /// the setting says.
    /// </summary>
    [Test]
    public async Task UsspAndViperAreOneCrewAndCountsExpire()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var players = await server.AddDummySessions(4);
        // They join a few ticks after they connect.
        await pair.RunTicksSync(10);
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            scene.GiveServer(ship, "ResearchAndDevelopmentServerUssp");
            var companies = new[] { "USSP", "USSP", "TheViperGroup", "TSF" };
            for (var i = 0; i < players.Length; i++)
            {
                var body = scene.Somebody(ship, 2.5f);
                entMan.EnsureComponent<CompanyComponent>(body).CompanyName = companies[i];
                server.PlayerMan.SetStatus(players[i], SessionStatus.InGame);
                server.PlayerMan.SetAttachedEntity(players[i], body);
            }

            scene.Blueprints.CountCrews();
            Assert.That(scene.Blueprints.CrewOf(ship.Server), Is.EqualTo(3));

            foreach (var player in players)
            {
                server.PlayerMan.SetAttachedEntity(player, null);
            }

            scene.Blueprints.CountCrews();
            Assert.That(scene.Blueprints.CrewOf(ship.Server), Is.EqualTo(3), "The crew is forgotten at once.");
            // Less than a tick, instead of half an hour of ticks.
            scene.Cfg.SetCVar(WGBlueprintCVars.CrewMinutes, 0.0001f);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            scene.Blueprints.CountCrews();
            Assert.That(scene.Blueprints.CrewOf(scene.Ships[0].Server), Is.Zero, "An old count never expires.");
        });

        await scene.CleanUp();
        await server.RemoveAllDummySessions();
        await pair.CleanReturnAsync();
    }

    /// <summary>A new round forgets who bought what, who was online and what was tallied.</summary>
    [Test]
    public async Task ANewRoundStartsWithFullPrices()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var parts = server.ProtoMan.Index<TechnologyPrototype>(Parts);
        WGBlueprintScene scene = default!;

        bool Tallied() => server.System<WGBlueprintTallySystem>().Lines().Any(line => line.Contains(Parts + " 1"));

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 2, Site);
            var (buyer, faction) = (scene.Ships[0], scene.Ships[1]);
            server.System<ResearchSystem>().ModifyServerPoints(buyer.Server, PartsCost - scene.Points(buyer));
            Assert.That(scene.Blueprints.TryBuy(buyer.Console, buyer.Console, Parts, PartsCost, out var error), Is.True, error);
            Assert.That(scene.Blueprints.Price(faction.Server, parts), Is.LessThan(PartsCost));
            Assert.That(Tallied(), Is.True);

            scene.GiveServer(faction, "ResearchAndDevelopmentServerTSFMC");
            var body = scene.Somebody(faction, 2.5f);
            entMan.EnsureComponent<CompanyComponent>(body).CompanyName = "TSF";
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            scene.Blueprints.CountCrews();
            Assert.That(scene.Blueprints.CrewOf(faction.Server), Is.EqualTo(1));

            // Hunts stay on without this scene's world, and nobody is put into the new round.
            scene.Cfg.SetCVar(WGBlueprintCVars.SpaceSites, 1);
            scene.Cfg.SetCVar(WGBlueprintCVars.SpaceOnly, true);
            server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, true);
            server.System<GameTicker>().RestartRound();
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var blueprints = server.System<WGBlueprintSystem>();
            Assert.That(server.System<ResearchSystem>().WGHunting, Is.True, "Test setup: hunts are off.");
            server.System<SharedMapSystem>().CreateMap(out var map);
            var ordinary = entMan.Spawn("ResearchAndDevelopmentServer", new MapCoordinates(0f, 0f, map));
            var faction = entMan.Spawn("ResearchAndDevelopmentServerTSFMC", new MapCoordinates(5f, 0f, map));
            Assert.That(blueprints.Price(ordinary, parts), Is.EqualTo(PartsCost), "Last round's buyers make technology cheaper.");
            Assert.That(blueprints.CrewOf(faction), Is.Zero, "Last round's crew is still counted.");
            Assert.That(Tallied(), Is.False, "Last round's purchases are still in the tally.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A second server, or a rebuilt one, is the same ship: it makes nothing cheaper for the first and is no other ship in the tally.</summary>
    [Test]
    public async Task ASecondServerIsNoOtherShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            var tally = server.System<WGBlueprintTallySystem>();
            var before = tally.Ships;
            for (var i = 0; i < 2; i++)
            {
                if (i == 1)
                    scene.GiveServer(ship, "ResearchAndDevelopmentServer");
                server.System<ResearchSystem>().ModifyServerPoints(ship.Server, PartsCost - scene.Points(ship));
                Assert.That(scene.Blueprints.TryBuy(ship.Console, ship.Console, Parts, PartsCost, out var error), Is.True, error);
                Assert.That(scene.Points(ship), Is.Zero, "A ship gets a cut for its own purchase.");
            }

            Assert.That(tally.Ships, Is.EqualTo(before + 1), "A second server counts as another ship.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>A request holds a technology with the prerequisite it needs, if both are of one kind. Alone it is refused.</summary>
    [Test]
    public async Task APrerequisiteComesInTheSameRequest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1);
            scene.AddSite(Site, DifficultyRating.Hazardous);
            var ship = scene.Ships[0];
            const string cloning = "WGTechCloningTechnology";
            const string chemistry = "WGTechBluespaceChemistry";
            Assert.That(scene.Refused(ship, cloning, chemistry), Is.EqualTo("wg-blueprint-locator-prerequisites"), "What stands in front of both is missing.");

            var research = server.System<ResearchSystem>();
            foreach (var need in server.ProtoMan.Index<TechnologyPrototype>("BluespaceChemistry").TechnologyPrerequisites)
            {
                research.AddTechnology(ship.Server, need.Id);
            }

            Assert.That(scene.Refused(ship, cloning), Is.EqualTo("wg-blueprint-locator-prerequisites"));
            var hunt = scene.Locate(ship, [cloning, chemistry]);
            Assert.That(hunt.Shards, Has.Count.EqualTo(2));
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// While hunts are on a faction station's farm earns and no other does, in whichever place it stands. With hunts off all
    /// of them earn as they did.
    /// </summary>
    [Test]
    public async Task OnlyAFactionStationsFarmEarns()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            var research = server.System<ResearchSystem>();
            // Without a receiver a machine counts as powered.
            entMan.RemoveComponent<ApcPowerReceiverComponent>(ship.Server);
            var faction = entMan.SpawnAttachedTo("ResearchAndDevelopmentServerMMC", ship.At(4.5f));
            entMan.RemoveComponent<ApcPowerReceiverComponent>(faction);

            int Earns(string farm, EntityUid at)
            {
                var uid = entMan.SpawnAttachedTo(farm, ship.At(6.5f));
                entMan.RemoveComponent<ApcPowerReceiverComponent>(uid);
                research.RegisterClient(uid, at);
                var points = research.GetPointsPerSecond(at);
                entMan.DeleteEntity(uid);
                return points;
            }

            Assert.That(Earns("DatafarmResearchFaction", faction), Is.Zero, "A farm aboard a bought ship earns.");
            entMan.RemoveComponent<ShuttleDeedComponent>(ship.Grid.Owner);
            Assert.Multiple(() =>
            {
                Assert.That(Earns("DatafarmResearchFaction", faction), Is.EqualTo(35));
                Assert.That(Earns("DatafarmResearchFaction", ship.Server), Is.Zero, "A farm earns for an ordinary server.");
                // Sevastopol's and the Anomalous Lab's, and one that somebody builds.
                foreach (var farm in new[] { "DatafarmResearchFaction200", "DatafarmResearch", "WGDecodingArray" })
                {
                    Assert.That(Earns(farm, faction), Is.Zero, farm);
                    Assert.That(Earns(farm, ship.Server), Is.Zero, farm);
                }
            });

            scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, false);
            Assert.That(Earns("DatafarmResearchFaction", faction), Is.EqualTo(35));
            Assert.That(Earns("DatafarmResearchFaction200", ship.Server), Is.EqualTo(200));
            Assert.That(Earns("DatafarmResearch", ship.Server), Is.EqualTo(20));
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>An anomaly stops paying at the limit, which counts its own value: an experimental vessel gets twice that. With hunts off there is none.</summary>
    [Test]
    public async Task AnAnomalyPaysUpToALimit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            var anomaly = entMan.SpawnAttachedTo("AnomalyIce", ship.At(6.5f));
            var comp = entMan.GetComponent<AnomalyComponent>(anomaly);
            var limit = WGBlueprintCVars.AnomalyLimit.DefaultValue;
            Assert.That(limit, Is.EqualTo(50000));

            int Pays(string vessel, int earned)
            {
                var uid = entMan.SpawnAttachedTo(vessel, ship.At(4.5f));
                entMan.RemoveComponent<ApcPowerReceiverComponent>(uid);
#pragma warning disable RA0002 // As a scanner links them, and as a long stay in the vessel leaves them.
                entMan.GetComponent<AnomalyVesselComponent>(uid).Anomaly = anomaly;
                comp.PointsEarned = earned;
#pragma warning restore RA0002
                var ev = new ResearchServerGetPointsPerSecondEvent(ship.Server, 0);
                entMan.EventBus.RaiseLocalEvent(uid, ref ev);
                entMan.DeleteEntity(uid);
                return ev.Points;
            }

            var worth = server.System<AnomalySystem>().GetAnomalyPointValue(anomaly);
            Assert.That(worth, Is.GreaterThan(3), "Test setup: a worthless anomaly.");
            Assert.That(Pays("MachineAnomalyVessel", 0), Is.EqualTo(worth));
            Assert.That(Pays("MachineAnomalyVessel", limit - 3), Is.EqualTo(3), "The last payment goes over the limit.");
            Assert.That(Pays("MachineAnomalyVesselExperimental", limit - 3), Is.EqualTo(6));
            Assert.That(Pays("MachineAnomalyVessel", limit), Is.Zero, "An anomaly pays past its limit.");

            scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, false);
            Assert.That(Pays("MachineAnomalyVessel", limit * 2), Is.EqualTo(worth), "An anomaly has a limit with hunts off.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }
}
