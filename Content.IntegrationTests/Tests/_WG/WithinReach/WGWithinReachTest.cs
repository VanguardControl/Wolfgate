#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.WithinReach;
using Content.Server._WG.WithinReach;
using Content.Server.Storage.EntitySystems;
using Content.Shared._WG.WithinReach;
using Content.Shared.Item;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.WithinReach;

/// <summary>What the Within Reach window lists, and what the server lets a player do with it.</summary>
[TestOf(typeof(SharedWGWithinReachSystem))]
public sealed class WGWithinReachTest : WGReachTestBase
{
    /// <summary>The client sorts every item as the server does, once it has asked, and by what the filters say.</summary>
    [Test]
    public async Task KindsAreTheSameOnBothSides()
    {
        var server = Server.System<Content.Server._WG.WithinReach.WGItemKindSystem>();
        var client = Client.System<Content.Client._WG.WithinReach.WGItemKindSystem>();
        await Client.WaitPost(() => client.Ask());
        await RunTicks(30);

        var known = new Dictionary<string, WGItemKinds>();
        await Server.WaitAssertion(() =>
        {
            foreach (var prototype in ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (!prototype.Abstract && prototype.HasComp<ItemComponent>(Factory))
                    known[prototype.ID] = server.KindsOf(prototype);
            }

            Assert.Multiple(() =>
            {
                Assert.That(known["Wrench"], Is.EqualTo(WGItemKinds.Tools));
                Assert.That(known["Brutepack"] & WGItemKinds.Medical, Is.Not.EqualTo(WGItemKinds.None));
                Assert.That(known["Medkit"] & WGItemKinds.Medical, Is.Not.EqualTo(WGItemKinds.None));
                Assert.That(known["Dropper"] & WGItemKinds.Medical, Is.EqualTo(WGItemKinds.None));
                Assert.That(known["Paper"] & WGItemKinds.Other, Is.Not.EqualTo(WGItemKinds.None));
                Assert.That(known["FoodBreadPlain"], Is.EqualTo(WGItemKinds.Food));
                Assert.That(known["ClothingUniformJumpsuitColorGrey"], Is.EqualTo(WGItemKinds.Clothing));
            });
        });

        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var wrong = known.Where(entry => prototypes.TryIndex<EntityPrototype>(entry.Key, out var prototype) && client.KindsOf(prototype) != entry.Value)
                .Select(entry => entry.Key)
                .ToList();
            Assert.That(wrong, Is.Empty);
        });
    }

    /// <summary>A closed crate is listed without what it holds. Its Open button opens it, and then the things lie in it.</summary>
    [Test]
    public async Task ClosedCrateShowsNothing()
    {
        var crate = await Spawn("CrateGenericSteel", 1f);
        var item = await Spawn(Item, 1f);
        await Server.WaitAssertion(() => Assert.That(Server.System<EntityStorageSystem>().Insert(item, crate)));
        await RunTicks(10);

        await Client.WaitAssertion(() =>
        {
            CReach.Refresh(CPlayer, null);
            Assert.That(CReach.Things, Is.Empty);
            Assert.That(CReach.Places.Single().Id, Is.EqualTo(new WGReachPlaceId(WGReachPlaceKind.Closed, ToClient(crate))));
        });

        await Ask(WGReachAction.Hand, new[] { item });
        Assert.That(Hands.ActiveHandEntity, Is.Null, "Something was taken out of a closed crate.");

        await Ask(WGReachAction.Open, Enumerable.Empty<EntityUid>(), crate);
        await Client.WaitAssertion(() =>
        {
            CReach.Refresh(CPlayer, null);
            Assert.That(CReach.Things.Single().Place, Is.EqualTo(new WGReachPlaceId(WGReachPlaceKind.Crate, ToClient(crate))));
        });

        await Ask(WGReachAction.Hand, new[] { item });
        Assert.That(Hands.ActiveHandEntity, Is.EqualTo(item));
    }

    /// <summary>Nothing out of reach, behind a wall or in somebody's pocket can be had, nor does the window list it.</summary>
    [Test]
    public async Task ServerRefusesWhatIsOutOfReach()
    {
        var far = await Spawn(Item, 3f);
        var behind = await Spawn(Item, -1.8f);
        await Server.WaitPost(() => Transform.SetCoordinates(SPlayer, At(-0.4f)));
        await RunTicks(5);
        await Server.WaitAssertion(() => Assert.That(SReach.CanTake(SPlayer, behind), "It is in reach before there is a wall."));

        await Spawn("WallSolid", -1f);
        var other = await Spawn("MobHuman", 0f, 0.8f);
        var pocketed = await Wear(Item, "pocket1", other);
        await RunTicks(10);

        foreach (var (item, why) in new[] { (far, "far away"), (behind, "behind a wall"), (pocketed, "in a pocket") })
        {
            await Server.WaitAssertion(() => Assert.That(SReach.CanTake(SPlayer, item), Is.False, why));
            await Ask(WGReachAction.Hand, new[] { item });
            Assert.That(Hands.ActiveHandEntity, Is.Null, why);
        }

        await Client.WaitAssertion(() =>
        {
            CReach.Refresh(CPlayer, null);
            Assert.That(CReach.Things, Is.Empty);
        });
    }

    /// <summary>Take These moves ten at a time, with a wait for each ten, and ends with a full bag.</summary>
    [Test]
    public async Task TakeTheseFillsTheBag()
    {
        var bag = await Wear(Bag, "back");
        var items = await SpawnMany(Item, BagSize + 4, 0.5f);

        await Ask(WGReachAction.Store, items, bag);
        Assert.That(Stored(bag), Is.Zero, "There was no wait.");

        await RunSeconds(0.7f);
        Assert.That(Stored(bag), Is.EqualTo(StorageComponent.AreaPickupLimit));

        await RunSeconds(2f);
        Assert.Multiple(() =>
        {
            Assert.That(Stored(bag), Is.EqualTo(BagSize));
            Assert.That(SEntMan.HasComponent<WGReachRunComponent>(SPlayer), Is.False, "The run goes on with a full bag.");
        });
    }

    /// <summary>Walking away stops the run. What it had not come to stays where it is.</summary>
    [Test]
    public async Task MovingAwayStopsTheRun()
    {
        var bag = await Wear(Bag, "back");
        var items = await SpawnMany(Item, 12, 0.5f);

        await Ask(WGReachAction.Store, items, bag);
        Assert.That(SEntMan.HasComponent<WGReachRunComponent>(SPlayer), "The run didn't start.");

        await Server.WaitPost(() => Transform.SetCoordinates(SPlayer, At(-0.6f)));
        await RunSeconds(2f);
        Assert.Multiple(() =>
        {
            Assert.That(Stored(bag), Is.Zero);
            Assert.That(SEntMan.HasComponent<WGReachRunComponent>(SPlayer), Is.False);
        });
    }

    /// <summary>Put Away sends what is in the bag to a rack.</summary>
    [Test]
    public async Task PutAwayIntoARack()
    {
        var bag = await Wear(Bag, "back");
        var rack = await Spawn("Rack", 1f);
        var items = await SpawnMany(Item, 12, 0f);
        await Server.WaitPost(() =>
        {
            foreach (var item in items)
            {
                Assert.That(Server.System<StorageSystem>().Insert(bag, item, out _, playSound: false));
            }
        });
        await RunTicks(5);

        await Ask(WGReachAction.Place, items, rack);
        await RunSeconds(3f);
        Assert.That(Stored(bag), Is.Zero);

        await Client.WaitAssertion(() =>
        {
            CReach.Refresh(CPlayer, null);
            var place = new WGReachPlaceId(WGReachPlaceKind.Surface, ToClient(rack));
            Assert.That(CReach.Things.Count(thing => thing.Place == place), Is.EqualTo(items.Count));
        });
    }

    /// <summary>A tool belt takes the tools out of a pile and nothing else.</summary>
    [Test]
    public async Task BeltTakesWhatBelongsInIt()
    {
        var belt = await Wear("ClothingBeltUtility", "belt");
        var wrench = await Spawn("Wrench", 0.5f);
        var crowbar = await Spawn("Crowbar", 0.5f, 0.2f);
        var other = await Spawn(Item, 0.5f, -0.2f);
        await RunTicks(5);

        await Ask(WGReachAction.Fill, new[] { other, wrench, crowbar }, belt);
        await RunSeconds(3f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<StorageComponent>(belt).Container.ContainedEntities,
            Is.EquivalentTo(new[] { wrench, crowbar })));
    }
}
