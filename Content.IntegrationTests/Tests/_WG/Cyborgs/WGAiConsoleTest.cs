#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.Cockpit;
using Content.Server._WG.Drydock;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.Cockpit;
using Content.Shared._WG.Shuttles;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>What an AI reaches from its core: drydock and station administration consoles under a person's rules, and the cockpit.</summary>
[TestFixture]
public sealed class WGAiConsoleTest
{
    [Test]
    public async Task AiReachesConsolesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var access = entMan.System<AccessReaderSystem>();
            foreach (var proto in new[] { "WGComputerDrydock", "WGComputerMobileDrydock", "WGComputerDrydockTerminal" })
            {
                var console = entMan.SpawnAttachedTo(proto, map.GridCoords);
                Assert.That(entMan.HasComponent<StationAiWhitelistComponent>(console), Is.True, $"An AI can't use {proto}.");
                entMan.DeleteEntity(console);
            }

            var mobile = entMan.SpawnAttachedTo("WGComputerMobileDrydock", map.GridCoords);
            Assert.That(entMan.System<SharedUserInterfaceSystem>().HasUi(mobile, WiresUiKey.Key), Is.True,
                "A crew can't open the wires of a mobile drydock console to cut its AI off.");
            entMan.DeleteEntity(mobile);

            // Each faction's AI passes its own station's readers, and no other AI does.
            foreach (var (core, own, other) in new[]
                     {
                         ("PlayerStationAiTSFMC", "StationAdminBankATMNfsd", "StationAdminBankATMBlackMarket"),
                         ("PlayerStationAiPDV", "StationAdminBankATMBlackMarket", "StationAdminBankATMNfsd"),
                     })
            {
                var brain = SpawnAi(entMan, core, map.GridCoords);
                var ownConsole = entMan.SpawnAttachedTo(own, map.GridCoords);
                var otherConsole = entMan.SpawnAttachedTo(other, map.GridCoords);
                Assert.That(entMan.HasComponent<StationAiWhitelistComponent>(ownConsole), Is.True);
                Assert.That(access.IsAllowed(brain, ownConsole), Is.True, $"{core} has no access to {own}.");
                Assert.That(PassesCompany(entMan, brain, ownConsole), Is.True, $"{core} isn't of the company {own} asks for.");
                Assert.That(PassesCompany(entMan, brain, otherConsole), Is.False, $"{core} passes {other}.");
            }

            var vessel = SpawnAi(entMan, "PlayerStationAiVessel", map.GridCoords);
            var admin = entMan.SpawnAttachedTo("StationAdminBankATMNfsd", map.GridCoords);
            Assert.That(PassesCompany(entMan, vessel, admin), Is.False, "A ship's own AI passes a faction's station administration.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A faction crew can't have its ship's unaligned AI break the faction's own hulls for it.</summary>
    [Test]
    public async Task AiBreaksForItsShipTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var drydock = entMan.System<WGDrydockSystem>();
            var brain = SpawnAi(entMan, "PlayerStationAiVessel", map.GridCoords);
            var hull = entMan.SpawnAttachedTo(null, map.GridCoords);
            entMan.EnsureComponent<CompanyComponent>(hull).CompanyName = "TSF";

            Assert.That(drydock.FactionBreakRefusal(hull, brain), Is.Null, "An AI on an unaligned ship can break a faction hull, as its crew can.");
            entMan.EnsureComponent<CompanyComponent>(map.Grid.Owner).CompanyName = "TSF";
            Assert.That(drydock.FactionBreakRefusal(hull, brain), Is.Not.Null, "An AI broke a hull of its own ship's faction.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AiFliesFromTheCockpitTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 6; x++)
            for (var y = 0; y < 3; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);

            EntityCoordinates At(float x, float y) => new(map.Grid.Owner, new Vector2(x, y));
            var brain = SpawnAi(entMan, "PlayerStationAiVessel", At(0.5f, 0.5f));
            server.PlayerMan.SetAttachedEntity(pair.Player!, brain);
            var helm = entMan.SpawnAttachedTo("ComputerShuttle", At(5.5f, 0.5f));
            var gun = entMan.SpawnAttachedTo("ComputerGunneryConsole", At(5.5f, 2.5f));
            var gunnery = entMan.SpawnAttachedTo("GunneryServerLow", At(3.5f, 2.5f));
            foreach (var powered in new[] { helm, gun, gunnery })
                entMan.GetComponent<ApcPowerReceiverComponent>(powered).Powered = true;
            entMan.RemoveComponent<AccessReaderComponent>(helm);
            entMan.RemoveComponent<AccessReaderComponent>(gun);

            var cockpit = entMan.System<SharedWGCockpitSystem>();
            Assert.That(cockpit.CanEnter(brain, helm), Is.False, "An AI that isn't flying entered the cockpit.");

            entMan.EnsureComponent<PilotComponent>(brain);
            entMan.System<ShuttleConsoleSystem>().AddPilot(helm, brain, entMan.GetComponent<ShuttleConsoleComponent>(helm));
            Assert.That(cockpit.CanEnter(brain, helm), Is.True, "An AI at the helm can't enter the cockpit.");

            var ui = entMan.System<SharedUserInterfaceSystem>();
            ui.OpenUi(helm, ShuttleConsoleUiKey.Key, brain);
            var guns = entMan.System<WGCockpitGunnerySystem>();
            Assert.That(guns.SetSession(brain, helm, true, true), Is.True);
            Assert.That(guns.GetConsole(brain), Is.EqualTo(gun), "The cockpit didn't link the gunnery console the AI's cameras cover.");

            // Cutting the AI wire of the gunnery console takes the guns away.
            entMan.System<SharedStationAiSystem>().SetWhitelistEnabled(
                (gun, entMan.GetComponent<StationAiWhitelistComponent>(gun)), false);
            Assert.That(guns.GetConsole(brain), Is.Null, "An AI cut off from the gunnery console still has its guns.");

            guns.SetSession(brain, helm, false);
            ui.CloseUi(helm, ShuttleConsoleUiKey.Key, brain);
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The external ship camera shows other hulls, and an AI flying by it works only its own ship's airlocks.</summary>
    [Test]
    public async Task FlyingAiWorksOnlyItsOwnAirlocksTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            var other = maps.CreateGridEntity(map.MapId);
            entMan.System<SharedTransformSystem>().SetCoordinates(other, new EntityCoordinates(map.MapUid, new Vector2(20f, 0f)));
            maps.SetTile(other.Owner, other.Comp, Vector2i.Zero, map.Tile.Tile);

            var brain = SpawnAi(entMan, "PlayerStationAiVessel", map.GridCoords);
            var own = entMan.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 0.5f)));
            var theirs = entMan.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(other.Owner, new Vector2(0.5f, 0.5f)));
            entMan.EnsureComponent<ShuttleCameraComponent>(brain).View = ShuttleCameraView.External;

            Assert.That(HasMenu(entMan, brain, own), Is.True, "An AI lost its own ship's airlocks while flying.");
            Assert.That(HasMenu(entMan, brain, theirs), Is.False, "An AI can work another ship's airlock from its flight camera.");
        });

        await pair.CleanReturnAsync();
    }

    private static bool HasMenu(IEntityManager entMan, EntityUid ai, EntityUid door)
    {
        var text = Loc.GetString("ai-open");
        return entMan.System<SharedVerbSystem>().GetLocalVerbs(door, ai, typeof(AlternativeVerb)).Any(verb => verb.Text == text);
    }

    private static bool PassesCompany(IEntityManager entMan, EntityUid user, EntityUid console)
    {
        return entMan.TryGetComponent<CompanyComponent>(user, out var company)
            && entMan.GetComponent<CompanyAccessReaderComponent>(console).RequiredCompanies.Contains(company.CompanyName);
    }

    private static EntityUid SpawnAi(IEntityManager entMan, string proto, EntityCoordinates coords)
    {
        var core = entMan.SpawnAttachedTo(proto, coords);
        Assert.That(entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out var brain),
            "The core spawned empty.");

        // An AI only works anything from a core that is bolted down.
        var xform = entMan.GetComponent<TransformComponent>(core);
        if (!xform.Anchored)
            entMan.System<SharedTransformSystem>().AnchorEntity((core, xform));
        return brain;
    }
}
