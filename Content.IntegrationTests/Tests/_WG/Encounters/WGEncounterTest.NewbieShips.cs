#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Hailing;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.Newbie;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Encounters;

/// <summary>NPC ships never board a new player's ship: none picks one, and one that gets the tag mid-run is let go.</summary>
public sealed partial class WGEncounterTest
{
    /// <summary>Tags a ship as a new player's for good: its owner is offline, so the refresh keeps the tag as it was.</summary>
    private void TagNewbieShip(EntityUid ship)
    {
        SEntMan.EnsureComponent<ShipOwnershipComponent>(ship).OwnerUserId = new NetUserId(Guid.NewGuid());
        SEntMan.EnsureComponent<WGNewbieShipComponent>(ship).OwnerTagged = true;
    }

    private void UntagNewbieShip(EntityUid ship)
    {
        SEntMan.RemoveComponent<WGNewbieShipComponent>(ship);
        SEntMan.RemoveComponent<ShipOwnershipComponent>(ship);
    }

    /// <summary>A hunter with the test player's ship 1500 m off, tagged or not.</summary>
    private (EntityUid Encounter, WGEncounterShipState Hunter, EntityUid Ship) StartNewbieHunt(Vector2 at, bool tagged)
    {
        var ship = ClampDeck(at).Grid;
        Server.System<SharedTransformSystem>().SetCoordinates(SPlayer, new EntityCoordinates(ship, new Vector2(1.5f, 0.5f)));
        if (tagged)
            TagNewbieShip(ship);

        var prototype = Server.ResolveDependency<IPrototypeManager>().Index<WGEncounterPrototype>(WGTestEncounterHunterProto);
        Assert.That(Server.System<WGEncounterSystem>().TrySpawn(prototype,
            new MapCoordinates(at + new Vector2(-1500f, 0f), MapData.MapId), out var encounter), Is.True);
        return (encounter, SEntMan.GetComponent<WGEncounterComponent>(encounter).Ships["hunter"], ship);
    }

    private async Task EndNewbieScene(EntityUid encounter, EntityUid ship)
    {
        await Server.WaitAssertion(() =>
        {
            Server.System<WGEncounterSystem>().End(encounter);
            SendPlayerHome(ship);
        });
        await RunTicks(10);
    }

    /// <summary>A hunter passes over a new player's ship, and goes for the same ship once it isn't one.</summary>
    [Test]
    public async Task HunterPassesOverANewbieShip()
    {
        var scene = default((EntityUid Encounter, WGEncounterShipState Hunter, EntityUid Ship));
        await Server.WaitAssertion(() => scene = StartNewbieHunt(new Vector2(-65000, 65000), true));
        await RunTicks(400);
        await Server.WaitAssertion(() =>
        {
            Assert.That(scene.Hunter.Prey, Is.Null, "It goes to board a new player's ship.");
            UntagNewbieShip(scene.Ship);
        });
        await WaitUntilServer(() => scene.Hunter.Prey == scene.Ship, 900);
        await EndNewbieScene(scene.Encounter, scene.Ship);
    }

    /// <summary>A hunter on its way drops a prey that gets the tag before it has docked, and holds.</summary>
    [Test]
    public async Task HunterDropsAPreyThatTurnsOutToBeANewbieShip()
    {
        var scene = default((EntityUid Encounter, WGEncounterShipState Hunter, EntityUid Ship));
        await Server.WaitAssertion(() => scene = StartNewbieHunt(new Vector2(-66000, 66000), false));
        await WaitUntilServer(() => scene.Hunter.Prey == scene.Ship, 900);
        await Server.WaitAssertion(() => TagNewbieShip(scene.Ship));
        await WaitUntilServer(() => scene.Hunter.Prey == null, 900);
        await Server.WaitAssertion(() =>
        {
            var orders = Server.System<WGCrewObjectiveSystem>().Snapshot().Single(crew => crew.Group == scene.Hunter.Group).Objectives;
            Assert.That(orders.Select(order => order.Kind), Is.EqualTo(new[] { WGCrewObjectiveKind.Hold }), "The run at it is called off.");
            UntagNewbieShip(scene.Ship);
        });
        await WaitUntilServer(() => scene.Hunter.Prey == scene.Ship, 900);
        await EndNewbieScene(scene.Encounter, scene.Ship);
    }

    /// <summary>With its crew already aboard, a hunter keeps its prey whatever tag the ship gets.</summary>
    [Test]
    public async Task ATagDoesNotEndARaidWithTheCrewAboard()
    {
        var scene = default((EntityUid Encounter, WGEncounterShipState Hunter, EntityUid Ship));
        await Server.WaitAssertion(() => scene = StartNewbieHunt(new Vector2(-67000, 67000), false));
        await WaitUntilServer(() => scene.Hunter.Prey == scene.Ship, 900);
        await Server.WaitAssertion(() =>
        {
            var boarder = EntityUid.Invalid;
            var crew = SEntMan.EntityQueryEnumerator<WGCrewComponent>();
            while (crew.MoveNext(out var uid, out var member))
            {
                if (member.Group == scene.Hunter.Group && member.Duty != WGCrewDuties.Pilot)
                    boarder = uid;
            }

            Assert.That(boarder.IsValid(), Is.True, "The hunter has a hand to send.");
            // Off his feet, or he would walk home before the hunt next looks.
            SEntMan.RemoveComponent<Content.Server.NPC.HTN.HTNComponent>(boarder);
            Server.System<SharedTransformSystem>().SetCoordinates(boarder, new EntityCoordinates(scene.Ship, new Vector2(1.5f, 0.5f)));
            TagNewbieShip(scene.Ship);
        });
        await RunTicks(200);
        await Server.WaitAssertion(() => Assert.That(scene.Hunter.Prey, Is.EqualTo(scene.Ship), "Changing pilots shook off a raid already aboard."));
        await EndNewbieScene(scene.Encounter, scene.Ship);
    }

    /// <summary>
    /// An extorter hangs up on a mark that gets the tag while it waits for its toll, and doesn't board it. It asks nothing
    /// of a new player's ship after, and picks the same ship again once the tag is gone.
    /// </summary>
    [Test]
    public async Task ExtorterLetsANewbieShipGoAndMakesNoDemandOfOne()
    {
        var scene = await StartExtortion("WGTestExtorter", new Vector2(-44000, 44000), true);
        await Server.WaitAssertion(() => TagNewbieShip(scene.PlayerShip));
        await WaitUntilServer(() => scene.Extort.Phase == WGExtortPhase.Roam, 300);
        await Server.WaitAssertion(() =>
        {
            Assert.That(scene.Extort.Mark, Is.Null, "The mark is let go.");
            Assert.That(scene.Extort.Raids, Is.Zero, "It boards a new player's ship.");
            Assert.That(scene.Extort.Tolls, Is.Zero);
            Assert.That(Server.System<HailingSystem>().GetState(scene.Helm), Is.Null, "The hail is hung up.");
            scene.Extort.NextMark = TimeSpan.Zero;
        });
        await RunTicks(400);
        await Server.WaitAssertion(() =>
        {
            Assert.That(scene.Extort.Phase, Is.EqualTo(WGExtortPhase.Roam), "It goes after a new player's ship.");
            Assert.That(scene.Extort.Mark, Is.Null);
            UntagNewbieShip(scene.PlayerShip);
            scene.Extort.NextMark = TimeSpan.Zero;
        });
        await WaitUntilServer(() => scene.Extort.Mark == scene.PlayerShip, 900);
        await EndExtortion(scene);
    }

    /// <summary>
    /// An abductor passes over a new player's ship, an admin can't order it at one, and it drops one that gets the tag on
    /// the way. Untagged, it picks the same ship.
    /// </summary>
    [Test]
    public async Task AbductorPassesOverANewbieShip()
    {
        var at = new Vector2(-9000f, -9000f);
        var (encounter, ship, abduct, _) = await StartAbductor(at);
        EntityUid mark = default;
        await Server.WaitAssertion(() =>
        {
            mark = PutPlayerOnGrid(at + new Vector2(0f, 2000f));
            // The test body is bare, and an abductor wants someone living: the player takes a real one aboard.
            var body = SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(mark, new Vector2(0.5f)));
            Server.PlayerMan.SetAttachedEntity(ServerSession, body, force: true);
            TagNewbieShip(mark);
            abduct.NextMark = TimeSpan.Zero;
        });
        await RunTicks(300);
        await Server.WaitAssertion(() =>
        {
            Assert.That(abduct.Mark, Is.Null, "It goes to take someone off a new player's ship.");
            Assert.That(abduct.Phase, Is.EqualTo(WGAbductPhase.Roam));
            var refusal = Server.System<WGEncounterSystem>().AdminOrder((encounter, SEntMan.GetComponent<WGEncounterComponent>(encounter)),
                "abductor", WGEncounterAdminOrder.Board, mark, null);
            Assert.That(refusal, Is.EqualTo(Server.ResolveDependency<ILocalizationManager>().GetString("wg-encounter-admin-order-newbie")));
            Assert.That(abduct.Mark, Is.Null);

            UntagNewbieShip(mark);
            abduct.NextMark = TimeSpan.Zero;
        });
        await WaitUntilServer(() => abduct.Mark == mark, 900);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ship.Boarded, Is.Null, "Precondition: it isn't aboard yet.");
            TagNewbieShip(mark);
        });
        await WaitUntilServer(() => abduct.Mark == null, 900);
        await Server.WaitAssertion(() =>
        {
            Assert.That(abduct.Phase, Is.EqualTo(WGAbductPhase.Roam), "Its mark gone, it roams.");
            Server.PlayerMan.SetAttachedEntity(ServerSession, SPlayer, force: true);
        });
        await EndNewbieScene(encounter, mark);
    }
}
