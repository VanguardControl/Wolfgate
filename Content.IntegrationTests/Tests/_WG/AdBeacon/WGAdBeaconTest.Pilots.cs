#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._WG.AdBeacon;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.AdBeacon;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.AdBeacon;

/// <summary>That a pilot gets an advert at the helm or on their PDA, not both.</summary>
public sealed partial class WGAdBeaconTest
{
    [Test]
    public async Task AHelmAdvertIsNotRepeatedOnThePilotsPda([Values] bool startsBeside)
    {
        await SetupPilotInReachOfBoth(startsBeside ? Beside : Near);
        await RunSeconds(OneCheck);
        await AssertDelivered(ships: 1, people: 0);

        await MoveTarget(Beside);
        await RunSeconds(OneCheck);
        await AssertDelivered(ships: 1, people: 0);
        await AssertCash(Cash - Price);

        await MoveTarget(Far);
        await RunSeconds(Cooldown);
        await Server.WaitPost(() => SEntMan.System<ShuttleConsoleSystem>().RemovePilot(_body));
        await MoveTarget(Beside);
        await RunSeconds(OneCheck);
        await AssertDelivered(ships: 1, people: 1);
    }

    [Test]
    public async Task APdaAdvertIsNotRepeatedAtTheHelmUntilANewPilotTakesOne()
    {
        await SetupPilotInReachOfBoth(Beside);
        await Server.WaitPost(() => SEntMan.System<ShuttleConsoleSystem>().RemovePilot(_body));
        await RunSeconds(OneCheck);
        await AssertDelivered(ships: 0, people: 1);

        await Server.WaitPost(TakeHelm);
        await RunSeconds(OneCheck);
        await AssertDelivered(ships: 0, people: 1);
        await AssertCash(Cash - Price);

        await AddPersonAboard(flying: true);
        await RunSeconds(OneCheck);
        await AssertDelivered(ships: 1, people: 1);
        await AssertCash(Cash - 2 * Price);
    }

    [Test]
    public async Task TwoBeaconsAdvertsToAPilotKeepTheGap([Values] bool firstPlaysToShips)
    {
        const float gap = 8f;
        await SetupPilotInReachOfBoth(Far);
        await ForgetEarlierTests();
        await OverrideCVar(Side.Server, WGAdBeaconCVars.RecipientGap, gap);
        await Server.WaitPost(() =>
        {
            var rival = SpawnBeacon(SpawnShip(new Vector2(0f, 20f)));
            SetAudience(_beacon, firstPlaysToShips ? WGAdAudience.Ships : WGAdAudience.People);
            SetAudience(rival, firstPlaysToShips ? WGAdAudience.People : WGAdAudience.Ships);
        });
        await MoveTarget(Beside);
        await RunSeconds(OneCheck);
        await Server.WaitAssertion(() => Assert.That(_ships.Delivered.Count + _people.Delivered.Count, Is.EqualTo(1),
            "a pilot got two beacons' adverts inside the gap."));

        await RunSeconds(gap);
        await AssertDelivered(ships: 1, people: 1);
    }

    [Test]
    public async Task APassengerStillGetsTheirOwnAdvert()
    {
        await SetupPilotInReachOfBoth(Beside);
        var passenger = await AddPersonAboard(flying: false);
        await RunSeconds(OneCheck);

        await AssertDelivered(ships: 1, people: 1);
        Assert.That(_people.Delivered[0].Recipient, Is.EqualTo(passenger));
        await AssertCash(Cash - 2 * Price);
    }

    [Test]
    public async Task APilotWhoseShipBlocksAdsStillGetsThemOnTheirPda()
    {
        await SetupPilotInReachOfBoth(Beside);
        await Server.WaitPost(() => SwitchShipBlockAds(true));
        await RunSeconds(OneCheck);
        await AssertDelivered(ships: 0, people: 1);
    }

    private async Task SetupPilotInReachOfBoth(Vector2 position)
    {
        await SetupPilotedShip(position);
        await Server.WaitPost(() => Ads.PeopleChannel = _people);
    }

    private async Task<ICommonSession> AddPersonAboard(bool flying)
    {
        var session = (await Server.AddDummySessions(1)).Single();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(_target, new Vector2(2.5f, 1.5f)));
            Assert.That(Server.PlayerMan.SetAttachedEntity(session, body));
            if (!flying)
                return;

            var helm = SpawnHelm(_target);
            SEntMan.EnsureComponent<PilotComponent>(body);
            SEntMan.System<ShuttleConsoleSystem>().AddPilot(helm, body, SEntMan.GetComponent<ShuttleConsoleComponent>(helm));
        });
        return session;
    }

    /// <summary>The player is the same in every test, and so is what they last received until a check finds no gap.</summary>
    private async Task ForgetEarlierTests()
    {
        await RunSeconds(OneCheck);
    }

    private void SetAudience(EntityUid beacon, WGAdAudience audience)
    {
        SEntMan.GetComponent<WGAdBeaconComponent>(beacon).Audience = audience;
    }

    private async Task AssertDelivered(int ships, int people)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(_ships.Delivered, Has.Count.EqualTo(ships), "wrong number of helm adverts.");
                Assert.That(_people.Delivered, Has.Count.EqualTo(people), "wrong number of PDA adverts.");
            });
        });
    }
}
