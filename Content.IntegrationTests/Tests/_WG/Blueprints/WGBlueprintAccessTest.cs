#nullable enable
using System.Linq;
using Content.Server._Mono.Research.PointDiskPrinter.Components;
using Content.Server._WG.Blueprints;
using Content.Server.Power.Components;
using Content.Server.Research.Systems;
using Content.Shared._Mono.Research;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Blueprints;
using Content.Shared.Research.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Blueprints;

/// <summary>Who may spend a research server's points, asked by the messages a client could send, forged ones included.</summary>
[TestFixture]
[TestOf(typeof(WGBlueprintSystem))]
public sealed class WGBlueprintAccessTest
{
    /// <summary>For sale at 20,000, and every server knows what it stands behind.</summary>
    private const string Parts = "AdvancedParts";
    private const int PartsCost = 20000;
    private const int Funds = 100000;

    /// <summary>Hunted, and every server is ready for it.</summary>
    private const string Special = "SmartWeaponry";

    private static readonly Box2i Site = new(0, 0, 8, 8);

    /// <summary>
    /// On a station a message buys nothing at an open console, for somebody without the console's access, below the price or for
    /// what is hunted. The old window's message never does while hunts are on. The right one from the right person works.
    /// </summary>
    [Test]
    public async Task AForgedMessageBuysNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            entMan.RemoveComponent<ShuttleDeedComponent>(ship.Grid.Owner);
            server.System<ResearchSystem>().ModifyServerPoints(ship.Server, Funds - scene.Points(ship));
            var stranger = scene.Somebody(ship, 2.5f);
            var captain = scene.Somebody(ship, 2.5f, "Captain");

            void Expect(EntityUid user, BoundUserInterfaceMessage message, int points, string fault)
            {
                scene.Send(ship.Console, WGBlueprintLocatorUiKey.Key, user, message);
                Assert.That(scene.Points(ship), Is.EqualTo(points), fault);
                var known = entMan.GetComponent<TechnologyDatabaseComponent>(ship.Server).UnlockedTechnologies;
                Assert.That(known.Contains(Parts), Is.EqualTo(points < Funds), fault);
                Assert.That(known, Does.Not.Contain(Special), fault);
            }

            Expect(captain, new WGBlueprintBuyMessage(Parts, PartsCost), Funds, "A console with no access set spent a shared server's points.");
            scene.Restrict(ship.Console, "Captain");
            Expect(stranger, new WGBlueprintBuyMessage(Parts, PartsCost), Funds, "Somebody without the console's access bought technology.");
            Expect(stranger, new ConsoleUnlockTechnologyMessage(Parts), Funds, "The old window's message bought technology for a stranger.");
            Expect(captain, new ConsoleUnlockTechnologyMessage(Parts), Funds, "The old window's message works while hunts are on.");
            Expect(captain, new WGBlueprintBuyMessage(Parts, 1), Funds, "It was bought for more than the window showed.");
            Expect(captain, new WGBlueprintBuyMessage(Special, int.MaxValue), Funds, "Points bought what has to be hunted.");
            Expect(captain, new WGBlueprintBuyMessage("NoSuchTechnology", int.MaxValue), Funds, "Points went on nothing.");
            Expect(captain, new WGBlueprintBuyMessage(Parts, PartsCost), Funds - PartsCost, "The right message bought nothing.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Somebody who builds a console on a faction's station and gives it an access of their own can't spend the station's points:
    /// not on technology, not on a hunt. A member can, if they also have the console's access.
    /// </summary>
    [Test]
    public async Task ASelfBuiltConsoleDoesntSpendAFactionsPoints()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        WGBlueprintScene scene = default!;

        await server.WaitAssertion(() =>
        {
            scene = new WGBlueprintScene(pair, 1, Site);
            var ship = scene.Ships[0];
            entMan.RemoveComponent<ShuttleDeedComponent>(ship.Grid.Owner);
            scene.GiveServer(ship, "ResearchAndDevelopmentServerUssp");
            scene.Restrict(ship.Console, "Captain");
            server.System<ResearchSystem>().ModifyServerPoints(ship.Server, Funds - scene.Points(ship));
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeRecovered, 400);

            var builder = scene.Somebody(ship, 2.5f, "Captain");
            var member = scene.Somebody(ship, 2.5f, "Viper");
            var both = scene.Somebody(ship, 2.5f, "Captain", "Viper");
            string? Refusal(EntityUid user) => scene.Blueprints.SpendRefusal(user, ship.Console, ship.Server);
            Assert.That(Refusal(builder), Is.EqualTo("wg-codex-buy-no-faction"));
            Assert.That(Refusal(member), Is.EqualTo("research-console-no-access-popup"));
            Assert.That(Refusal(both), Is.Null, "One of the two factions that share a server can't use it.");

            scene.Send(ship.Console, WGBlueprintLocatorUiKey.Key, builder, new WGBlueprintBuyMessage(Parts, PartsCost));
            // Free, so nothing but the missing access stands in the way.
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeRecovered, 0);
            scene.Send(ship.Console, WGBlueprintLocatorUiKey.Key, builder, new WGBlueprintLocateMessage(["WGPatternAdminGlasses"], false));
            Assert.That(scene.Hunt(ship), Is.Null, "An outsider took a faction's one hunt.");
            scene.Cfg.SetCVar(WGBlueprintCVars.FeeRecovered, 400);
            Assert.That(scene.Points(ship), Is.EqualTo(Funds), "A console somebody built spends a faction's points.");

            scene.Send(ship.Console, WGBlueprintLocatorUiKey.Key, both, new WGBlueprintLocateMessage(["WGPatternAdminGlasses"], false));
            Assert.That(scene.Hunt(ship), Is.Not.Null);
            Assert.That(scene.Points(ship), Is.LessThan(Funds));
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A research disk terminal prints a shared server's points only for somebody with the access set on it, whichever disk is
    /// asked for. With hunts off it prints for anybody, as it did.
    /// </summary>
    [Test]
    public async Task ADiskTerminalAsksForAccess()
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
            var terminal = entMan.SpawnAttachedTo("ComputerTechnologyDiskTerminal", ship.At(5.5f));
            entMan.RemoveComponent<ApcPowerReceiverComponent>(terminal);
            research.RegisterClient(terminal, ship.Server);
            var comp = entMan.GetComponent<PointDiskConsoleComponent>(terminal);
            var stranger = scene.Somebody(ship, 4.5f);
            var captain = scene.Somebody(ship, 4.5f, "Captain");

            void Expect(EntityUid user, bool prints, string fault)
            {
                var disks = new (BoundUserInterfaceMessage Message, int Price)[]
                {
                    (new PointDiskConsolePrint1KDiskMessage(), comp.PricePer1KDisk),
                    (new PointDiskConsolePrint5KDiskMessage(), comp.PricePer5KDisk),
                    (new PointDiskConsolePrint10KDiskMessage(), comp.PricePer10KDisk),
                };
                foreach (var (message, price) in disks)
                {
                    research.ModifyServerPoints(ship.Server, Funds - scene.Points(ship));
                    scene.Send(terminal, PointDiskConsoleUiKey.Key, user, message);
                    Assert.That(scene.Points(ship), Is.EqualTo(prints ? Funds - price : Funds), $"{fault} ({message.GetType().Name})");
                    Assert.That(entMan.HasComponent<PointDiskConsolePrintingComponent>(terminal), Is.EqualTo(prints), fault);
                    entMan.RemoveComponent<PointDiskConsolePrintingComponent>(terminal);
                }
            }

            Expect(stranger, true, "A ship's own terminal doesn't print.");
            entMan.RemoveComponent<ShuttleDeedComponent>(ship.Grid.Owner);
            Expect(captain, false, "A terminal with no access set prints a shared server's points.");
            scene.Restrict(terminal, "Captain");
            Expect(stranger, false, "A terminal prints for somebody without its access.");
            Expect(captain, true, "A terminal doesn't print for those it is for.");

            scene.Cfg.SetCVar(WGBlueprintCVars.Enabled, false);
            Expect(stranger, true, "A terminal asks for access with hunts off.");
        });

        await scene.CleanUp();
        await pair.CleanReturnAsync();
    }
}
