#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.Client._WG.PdaUi;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._WG.AdBeacon;
using Content.Shared._WG.AdBeacon;
using Content.Shared.CartridgeLoader;
using Content.Shared.Chat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.AdBeacon;

/// <summary>Who sees an advert on their PDA, and what it says there.</summary>
public sealed partial class WGAdBeaconTest
{
    private const string Pda = "PassengerPDA";
    private const string Borg = "BorgChassisEngineer";

    private static readonly Vector2 Beside = new(20f, 0f);

    private int _linesBefore;

    public enum Obstacle
    {
        NoPda,
        PdaInABag,
        NotificationsOff,
        BlockAds,
        Dead,
    }

    [Test]
    public async Task APersonCarryingTwoPdasGetsOneNotificationAndOneCharge()
    {
        await SetupPdaChannel();
        await Server.WaitAssertion(() =>
        {
            WearPda();
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(_body, SpawnOnBody(Pda), checkActionBlocker: false),
                "the second PDA was not picked up.");
        });
        await RunSeconds(OneCheck);

        await AssertAdverts(1, "a person carrying two PDAs did not get one notification.");
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task APersonWhoWouldNotSeeTheAdvertIsNotCharged([Values] Obstacle obstacle)
    {
        await SetupPdaChannel();

        // The server has to know before the PDA goes on, or a check in between sends the advert.
        await OverrideCVar(Side.Client, WGAdBeaconCVars.BlockAds, obstacle == Obstacle.BlockAds);
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            if (obstacle == Obstacle.PdaInABag)
                BagPda();
            else if (obstacle != Obstacle.NoPda)
                SetNotifications(WearPda(), obstacle != Obstacle.NotificationsOff);

            if (obstacle == Obstacle.Dead)
                SEntMan.System<MobStateSystem>().ChangeMobState(_body, MobState.Dead);
        });
        await RunSeconds(OneCheck);
        await AssertAdverts(0, "a person who can't get adverts got one.");
        await AssertCash(Cash);

        await OverrideCVar(Side.Client, WGAdBeaconCVars.BlockAds, false);
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<MobStateSystem>().ChangeMobState(_body, MobState.Alive);
            if (SEntMan.System<InventorySystem>().TryGetSlotEntity(_body, "id", out var worn))
                SetNotifications(worn.Value, true);
            else
                WearPda();
        });
        await RunSeconds(OneCheck);
        await AssertAdverts(1, "the advert did not arrive once nothing stopped it, so the test proves nothing.");
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task ANamedAdvertGivesTheShipsPosition()
    {
        await SetupPdaChannel(ship: "Grub Tub");
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedTransformSystem>().SetWorldPosition(_ship, new Vector2(10f, -5f));
            WearPda();
        });
        await RunSeconds(OneCheck);

        await AssertAdverts(1, "the advert did not arrive.");
        Assert.That(await LastAdvert(), Does.Contain("Grub Tub (10, -5)"));
    }

    [Test]
    public async Task APersonWhoStaysGetsOneAdvert()
    {
        await SetupPdaChannel();
        await Server.WaitAssertion(() => WearPda());
        await RunSeconds(Cooldown + 2 * OneCheck);

        await AssertAdverts(1, "a person who stayed in range did not get exactly one advert.");
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task ACyborgGetsAdvertsOnItsBuiltInPda()
    {
        await SetupPdaChannel(Borg);
        await RunSeconds(OneCheck);

        await AssertAdverts(1, "a cyborg did not get the advert on its own PDA.");
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task MarkupInAShipsNameIsPlainText()
    {
        const string name = "[color=red]Grub Tub[/color]";
        await SetupPdaChannel(ship: name);
        await Server.WaitAssertion(() => WearPda());
        await RunSeconds(OneCheck);

        await AssertAdverts(1, "the advert did not arrive.");
        Assert.That(await LastAdvert(), Does.Contain(name), "the notification read the markup in a ship's name.");
    }

    [Test]
    [TestCase(false, IFFFlags.None)]
    [TestCase(true, IFFFlags.HideLabel)]
    [TestCase(true, IFFFlags.Hide)]
    public async Task AnUnnamedAdvertIsHeadedAdvert(bool showShip, IFFFlags flags)
    {
        const string name = "Grub Tub";
        await SetupPdaChannel(ship: name);
        await Server.WaitAssertion(() =>
        {
            SEntMan.GetComponent<WGAdBeaconComponent>(_beacon).ShowShip = showShip;
            if (flags != IFFFlags.None)
                SEntMan.System<SharedShuttleSystem>().AddIFFFlag(_ship, flags);
            WearPda();
        });
        await RunSeconds(OneCheck);

        await AssertAdverts(1, "the advert did not arrive.");
        var line = await LastAdvert();
        Assert.That(line, Does.Not.Contain(name), "the notification named a ship that withholds its name.");
        Assert.That(line, Does.Not.Contain("("), "the notification gave away where the ship is.");
        await Client.WaitAssertion(() => Assert.That(line, Does.Contain(Loc.GetString("wg-ad-broadcast-anonymous"))));
    }

    [Test]
    public async Task ThePdaSwitchFollowsThePlayersSetting()
    {
        await OverrideCVar(Side.Client, WGAdBeaconCVars.BlockAds, false);
        PdaOsMenu menu = default!;
        await Client.WaitPost(() =>
        {
            menu = new PdaOsMenu();
            menu.OpenCentered();
            menu.ToSettings();
        });
        await RunTicksSync(5);
        await AssertSwitch(false);

        await Click(menu.BlockAdsButton);
        await AssertSwitch(true);

        await Client.WaitPost(() =>
            Client.ResolveDependency<IConfigurationManager>().SetCVar(WGAdBeaconCVars.BlockAds, false));
        await AssertSwitch(false);
        await Client.WaitPost(() => menu.Close());

        async Task AssertSwitch(bool blocked)
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(menu.BlockAdsButton.State, Is.EqualTo(Loc.GetString(blocked ? "pda-ui-toggle-on" : "pda-ui-toggle-off")));
                Assert.That(Client.ResolveDependency<IConfigurationManager>().GetCVar(WGAdBeaconCVars.BlockAds), Is.EqualTo(blocked));
            });
        }
    }

    [Test]
    public async Task BlockAdsSwitchesOffAfterTwoHours()
    {
        await OverrideCVar(Side.Client, WGAdBeaconCVars.BlockAds, false);
        await OverrideCVar(Side.Client, WGAdBeaconCVars.BlockAds, true);
        var config = Client.ResolveDependency<IConfigurationManager>();
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var until = config.GetCVar(WGAdBeaconCVars.BlockAdsUntil);
            var expected = DateTimeOffset.UtcNow.AddHours(2).ToUnixTimeSeconds();
            Assert.That(until, Is.EqualTo(expected).Within(60), "Block Ads was not set to last two hours.");
            Assert.That(config.GetCVar(WGAdBeaconCVars.BlockAds), "Block Ads switched off early.");
        });

        var justExpired = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        await OverrideCVar(Side.Client, WGAdBeaconCVars.BlockAdsUntil, justExpired);
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(config.GetCVar(WGAdBeaconCVars.BlockAds), Is.False, "Block Ads stayed on past its two hours.");
            Assert.That(config.GetCVar(WGAdBeaconCVars.BlockAdsUntil), Is.Zero, "the next use would not get its own two hours.");
        });
        await Server.WaitAssertion(() => Assert.That(Ads.BlocksAds(ServerSession!), Is.False, "the server still blocks adverts."));
    }

    private async Task Click(Control control)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var position = new ScreenCoordinates(control.GlobalPixelPosition + control.PixelSize / 2, control.Window?.Id ?? default);
            var click = new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, position, true, control.Size / 2, control.PixelSize / 2);
            await Client.DoGuiEvent(control, click);
            await RunTicksSync(1);
        }
    }

    private async Task SetupPdaChannel(string prototype = "MobHuman", string? ship = null)
    {
        await SetupAdvertiser(Cash);
        await Server.WaitPost(() =>
        {
            SEntMan.GetComponent<WGAdBeaconComponent>(_beacon).ShowShip = true;
            if (ship != null)
                SEntMan.System<MetaDataSystem>().SetEntityName(_ship, ship);

            // Nobody can be reached until the test has dressed the body.
            Ads.PeopleChannel = null;
        });
        await AttachNewBody(new EntityCoordinates(_map.MapUid, Beside), prototype);
        _linesBefore = await CountAdverts();
        await Server.WaitPost(() => Ads.PeopleChannel = SEntMan.System<WGPdaAdvertSystem>());
    }

    private EntityUid SpawnOnBody(string prototype)
    {
        return SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(_body).Coordinates);
    }

    private EntityUid WearPda()
    {
        var pda = SpawnOnBody(Pda);
        Assert.That(SEntMan.System<InventorySystem>().TryEquip(_body, pda, "id", force: true), "the PDA was not put on.");
        return pda;
    }

    private void BagPda()
    {
        var bag = SpawnOnBody("ClothingBackpack");
        Assert.That(SEntMan.System<InventorySystem>().TryEquip(_body, bag, "back", force: true), "the bag was not put on.");
        Assert.That(SEntMan.System<SharedStorageSystem>().Insert(bag, SpawnOnBody(Pda), out _, playSound: false),
            "the PDA did not go in the bag.");
    }

    private void SetNotifications(EntityUid pda, bool enabled)
    {
        SEntMan.GetComponent<CartridgeLoaderComponent>(pda).NotificationsEnabled = enabled;
    }

    private async Task AssertAdverts(int expected, string message)
    {
        await RunTicksSync(5);
        Assert.That(await CountAdverts() - _linesBefore, Is.EqualTo(expected), message);
    }

    private async Task<int> CountAdverts()
    {
        var count = 0;
        await Client.WaitPost(() => count = AdvertLines().Length);
        return count;
    }

    private async Task<string> LastAdvert()
    {
        var line = string.Empty;
        await Client.WaitPost(() => line = FormattedMessage.FromMarkupPermissive(AdvertLines()[^1].WrappedMessage).ToString());
        return line;
    }

    private ChatMessage[] AdvertLines()
    {
        return Client.ResolveDependency<IUserInterfaceManager>()
            .GetUIController<ChatUIController>()
            .History
            .Select(entry => entry.Msg)
            .Where(msg => msg.Channel == ChatChannel.Notifications && msg.Message.Contains(Text))
            .ToArray();
    }
}
