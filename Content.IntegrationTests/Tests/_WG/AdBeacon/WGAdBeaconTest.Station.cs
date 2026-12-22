#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.AdBeacon;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.AdBeacon;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.AdBeacon;

/// <summary>Adverts from shops on a station.</summary>
public sealed partial class WGAdBeaconTest
{
    [Test]
    public async Task OnlyAStationBeaconReachesPeopleOnItsOwnGrid([Values] bool boughtShip)
    {
        await SetupStation(boughtShip);
        await RunSeconds(OneCheck);

        // A bought ship is a station too, but its deed makes it a ship.
        Assert.That(_people.Delivered, Has.Count.EqualTo(boughtShip ? 0 : 1));
        await AssertCash(boughtShip ? Cash : Cash - Price);
    }

    [Test]
    public async Task ShopsOnAStationAdvertiseSeparately()
    {
        await SetupStation();
        await RunSeconds(OneCheck);
        Assert.That(_people.Delivered, Has.Count.EqualTo(1), "the first shop's advert did not play.");

        await Server.WaitPost(() => SpawnBeacon(_ship));
        await RunSeconds(OneCheck);
        Assert.That(_people.Delivered.Select(play => play.Advert.Beacon).Distinct().Count(), Is.EqualTo(2),
            "the second shop's advert waited for the first shop's cooldown.");
        Assert.That(_people.Delivered, Has.Count.EqualTo(2), "a shop's advert played twice to somebody who stayed.");
        await AssertCash(Cash - Price);
    }

    [Test]
    public async Task ShopsOnAStationKeepTheirOwnBroadcasts()
    {
        await SetupPilotedShip(Near);
        await Server.WaitAssertion(() =>
        {
            MakeStation();
            Assert.That(Ads.TrySetEnabled((_beacon, SEntMan.GetComponent<WGAdBeaconComponent>(_beacon)), false));
            var rival = SpawnBeacon(_ship);
            var channel = SEntMan.System<WGHelmBroadcastSystem>();
            channel.Deliver(new WGAdvert(_ship, _beacon, "First", true), _target);
            channel.Deliver(new WGAdvert(_ship, rival, "Rival", true), _target);
            channel.Deliver(new WGAdvert(_ship, _beacon, "Second", true), _target);

            Assert.That(Broadcasts().Select(b => b.Text), Is.EqualTo(new[] { "Rival", "Second" }));
        });
    }

    [Test]
    public async Task AStationsAdvertGivesTheBeaconsPosition()
    {
        await SetupPdaChannel(ship: "Central");
        await Server.WaitAssertion(() =>
        {
            MakeStation();
            // The beacon stands half a metre along each axis, enough to round differently from the station.
            SEntMan.System<SharedTransformSystem>().SetWorldPosition(_ship, new Vector2(10.2f, -4.8f));
            WearPda();
        });
        await RunSeconds(OneCheck);

        await AssertAdverts(1, "the advert did not arrive.");
        Assert.That(await LastAdvert(), Does.Contain("Central (11, -4)"));
    }

    private async Task SetupStation(bool boughtShip = false)
    {
        await SetupAdvertiser(Cash);
        await Server.WaitPost(() =>
        {
            MakeStation();
            if (boughtShip)
                SEntMan.AddComponent<ShuttleDeedComponent>(_ship);
        });
        await AttachNewBody(new EntityCoordinates(_ship, new Vector2(1.5f, 1.5f)));
        await Server.WaitPost(() => Ads.PeopleChannel = _people);
    }

    private void MakeStation()
    {
        SEntMan.AddComponent<StationMemberComponent>(_ship).Station = SEntMan.Spawn();
    }
}
