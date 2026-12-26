using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.AdminObserver;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._WG.TidyMagnet;
using Content.Server.Administration.Managers;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Access.Components;
using Content.Shared.Damage;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Silicons.StationAi;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.TidyMagnet;

/// <summary>Tests who may set up a station's tidy magnet: staff at work and nobody else.</summary>
[TestFixture]
public sealed class TidyMagnetStaffTest
{
    private static readonly Vector2 GridPos = new(300f, 0f);

    /// <summary>A 12 by 12 floor with a magnet of the given kind at 5, 5.</summary>
    private static async Task<(EntityUid Grid, Entity<WGTidyMagnetComponent> Magnet)> SetUp(TestPair pair, MapId map,
        string proto = "WGTidyMagnet")
    {
        EntityUid grid = default, magnet = default;
        await pair.Server.WaitPost(() =>
        {
            grid = DrydockTest.CreateShip(pair, map, GridPos);
            DrydockTest.SetFloor(pair, grid, 12);
            magnet = DrydockTest.SpawnAnchored(pair, grid, proto, new Vector2i(5, 5));
        });
        await pair.RunTicksSync(5);
        return (grid, (magnet, pair.Server.EntMan.GetComponent<WGTidyMagnetComponent>(magnet)));
    }

    /// <summary>Takes the admin's rights away or gives them back, as they do by deadminning.</summary>
    private static async Task SetAtWork(TestPair pair, ICommonSession session, bool atWork)
    {
        var admins = pair.Server.ResolveDependency<IAdminManager>();
        await pair.Server.WaitPost(() =>
        {
            if (atWork)
                admins.ReAdmin(session);
            else
                admins.DeAdmin(session);
        });
        await pair.RunTicksSync(5);
    }

    private static void Send(TestPair pair, EntityUid magnet, BoundUserInterfaceMessage message, EntityUid user)
    {
        DrydockTest.RaiseUiMessage(pair, magnet, WGTidyMagnetUiKey.Key, message, user);
    }

    /// <summary>Tries every way there is to open or change a magnet, and checks that all or none of them work.</summary>
    private static void TryEverything(TestPair pair, EntityUid grid, Entity<WGTidyMagnetComponent> magnet, EntityUid user, bool allowed)
    {
        var em = pair.Server.EntMan;
        var ui = pair.Server.System<UserInterfaceSystem>();
        var interaction = pair.Server.System<SharedInteractionSystem>();
        magnet.Comp.Settings.PileLimit = 200;
        magnet.Comp.Target = null;
        magnet.Comp.TargetTile = new Vector2i(1, 1);
        var rack = DrydockTest.SpawnAnchored(pair, grid, "Rack", new Vector2i(6, 4));
        magnet.Comp.OverflowUnit = rack;

        ui.CloseUis(magnet.Owner);
        interaction.InteractionActivate(user, magnet);
        Assert.That(ui.IsUiOpen(magnet.Owner, WGTidyMagnetUiKey.Key, user), Is.EqualTo(allowed), "Opening the window.");
        ui.CloseUis(magnet.Owner);
        ui.OpenUi(magnet.Owner, WGTidyMagnetUiKey.Key, user);
        Assert.That(ui.IsUiOpen(magnet.Owner, WGTidyMagnetUiKey.Key, user), Is.EqualTo(allowed), "A window opened some other way.");

        var attempt = new BoundUserInterfaceMessageAttempt(user, magnet, WGTidyMagnetUiKey.Key, new OpenBoundInterfaceMessage());
        em.EventBus.RaiseLocalEvent(magnet, ref attempt);
        Assert.That(attempt.Cancelled, Is.EqualTo(!allowed), "A client's own request to open the window.");

        Send(pair, magnet, new WGTidyMagnetSettingsMessage(new WGTidyMagnetSettings { PileLimit = 7 }), user);
        Assert.That(magnet.Comp.Settings.PileLimit, Is.EqualTo(allowed ? 7 : 200), "Changing the settings.");
        Send(pair, magnet, new WGTidyMagnetClearTargetMessage(true), user);
        Assert.That(magnet.Comp.OverflowUnit, Is.EqualTo(allowed ? null : (EntityUid?) rack), "Clearing the overflow.");
        Send(pair, magnet, new WGTidyMagnetClearTargetMessage(false), user);
        Assert.That(magnet.Comp.TargetTile, Is.EqualTo(allowed ? null : (Vector2i?) new Vector2i(1, 1)), "Clearing the target.");

        var tool = em.SpawnAttachedTo("Multitool", new EntityCoordinates(grid, 5.5f, 3.5f));
        em.EventBus.RaiseLocalEvent(magnet, new InteractUsingEvent(user, tool, magnet, em.GetComponent<TransformComponent>(magnet).Coordinates));
        Assert.That(em.HasComponent<WGTidyMagnetLinkComponent>(tool), Is.EqualTo(allowed), "Starting a link.");

        // As if somebody else had started it.
        var link = em.EnsureComponent<WGTidyMagnetLinkComponent>(tool);
        link.Magnet = magnet;
        link.Expires = TimeSpan.MaxValue;
        em.EventBus.RaiseLocalEvent(tool,
            new BeforeRangedInteractEvent(user, tool, rack, em.GetComponent<TransformComponent>(rack).Coordinates, true));
        Assert.That(magnet.Comp.Target, Is.EqualTo(allowed ? (EntityUid?) rack : null), "Finishing a link.");
        em.DeleteEntity(tool);
        em.DeleteEntity(rack);
    }

    [Test]
    public async Task OnlyStaffAtWorkCanChangeAStationMagnet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var session = await AdminKitFixture.Admin(pair);
        var (grid, magnet) = await SetUp(pair, map.MapId);
        var ghost = await AdminKitFixture.Enter(pair, session, new EntityCoordinates(grid, 5.5f, 3.5f));
        await pair.Server.WaitAssertion(() => TryEverything(pair, grid, magnet, ghost, true));

        // The same ghost off duty still carries every access there is.
        await SetAtWork(pair, session, false);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<AccessReaderComponent>(magnet), Is.False);
            TryEverything(pair, grid, magnet, ghost, false);

            // Neither an open access list, nor an emag, nor being an AI changes that.
            em.EnsureComponent<AccessReaderComponent>(magnet);
            em.EnsureComponent<EmaggedComponent>(magnet).EmagType = EmagType.Interaction | EmagType.Access;
            em.EnsureComponent<StationAiHeldComponent>(ghost);
            TryEverything(pair, grid, magnet, ghost, false);
        });

        // A body of flesh, off duty and at work.
        var body = await AdminKitFixture.Living(pair, new EntityCoordinates(grid, 5.5f, 3.5f));
        await pair.Server.WaitAssertion(() => TryEverything(pair, grid, magnet, body, false));
        await SetAtWork(pair, session, true);
        await pair.Server.WaitAssertion(() => TryEverything(pair, grid, magnet, body, true));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CrewStillSetUpAShipsMagnet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var session = await AdminKitFixture.Admin(pair);
        var (grid, magnet) = await SetUp(pair, map.MapId, "WGHullTidyMagnet");
        var body = await AdminKitFixture.Living(pair, new EntityCoordinates(grid, 5.5f, 3.5f));
        await SetAtWork(pair, session, false);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(magnet.Comp.StaffOnly, Is.False);
            Send(pair, magnet, new WGTidyMagnetSettingsMessage(new WGTidyMagnetSettings { PileLimit = 7 }), body);
            Assert.That(magnet.Comp.Settings.PileLimit, Is.EqualTo(7));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NothingBreaksOrLoosensAStationMagnet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var (_, magnet) = await SetUp(pair, map.MapId);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<DamageableComponent>(magnet), Is.False);
            foreach (var name in new[] { "Anchorable", "Construction", "Machine", "Item", "Pullable", "RCDDeconstructable", "WiresPanel",
                         "StationAiWhitelist", "ShipRepairable", "Destructible" })
            {
                var type = pair.Server.ResolveDependency<IComponentFactory>().GetRegistration(name).Type;
                Assert.That(em.HasComponent(magnet, type), Is.False, $"{name} would give players a way to it.");
            }
        });
        await pair.CleanReturnAsync();
    }
}
