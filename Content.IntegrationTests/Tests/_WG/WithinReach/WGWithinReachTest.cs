#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.WithinReach;
using Content.Server._WG.WithinReach;
using Content.Server.Silicons.Borgs;
using Content.Server.Storage.EntitySystems;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._WG.WithinReach;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Silicons.Borgs.Components;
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

    /// <summary>
    /// A thing at the player's feet can be had. One out of reach, behind a wall, in somebody's pocket, in a bag that isn't
    /// open or in a locked one can't, nor does the window list it.
    /// </summary>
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

        // The same request, for something that is there to be taken.
        var near = await Spawn(Item, 0f);
        await RunTicks(10);
        await Ask(WGReachAction.Hand, new[] { near });
        Assert.That(Hands.ActiveHandEntity, Is.EqualTo(near), "Nothing can be taken this way.");
        await Delete(near);

        var shut = await Spawn(Bag, 0f);
        var inShut = await Spawn(Item, 0f);
        await Stow(inShut, shut);
        var locked = await Wear("WGReachTestLockedBag", "back");
        var inLocked = await Spawn(Item, 0f);
        await Stow(inLocked, locked);

        foreach (var (item, why) in new[]
                 {
                     (far, "far away"), (behind, "behind a wall"), (pocketed, "in a pocket"), (inShut, "in a bag that is shut"),
                     (inLocked, "in a locked bag"),
                 })
        {
            await Server.WaitAssertion(() => Assert.That(SReach.CanTake(SPlayer, item), Is.False, why));
            await Ask(WGReachAction.Hand, new[] { item });
            Assert.That(Hands.ActiveHandEntity, Is.Null, why);
        }

        await Client.WaitAssertion(() =>
        {
            CReach.Refresh(CPlayer, null);
            Assert.That(CReach.Things.Select(thing => thing.Uid), Is.EqualTo(new[] { ToClient(shut) }));
        });
    }

    /// <summary>
    /// What only this client knows makes no row of its own: a poisoned drink, a pen that is a bomb and a bag with something
    /// in it are listed as their likes are, and no filter finds them out.
    /// </summary>
    [Test]
    public async Task RowsGiveNothingAway()
    {
        var kinds = Client.System<Content.Client._WG.WithinReach.WGItemKindSystem>();
        for (var i = 0; i < 30 && !kinds.Known; i++)
        {
            await Client.WaitPost(() => kinds.Ask());
            await RunTicks(10);
        }

        Assert.That(kinds.Known, "The client never learned the kinds.");

        var flask = await Spawn("WGReachTestFlask", 0.3f);
        var poisoned = await Spawn("WGReachTestFlaskPoisoned", 0.3f);
        var pen = await Spawn("Pen", 0.4f);
        var bomb = await Spawn("PenExploding", 0.4f);
        var empty = await Spawn(Bag, 0.5f);
        var full = await Spawn(Bag, 0.5f);
        await Stow(await Spawn("Crowbar", 0f), full);
        var wrench = await Spawn("Wrench", 0.3f);
        await RunTicks(10);

        await Client.WaitAssertion(() =>
        {
            CReach.Refresh(CPlayer, null);
            Assert.Multiple(() =>
            {
                Assert.That(Of(poisoned).Key, Is.EqualTo(Of(flask).Key), "The poison shows.");
                Assert.That(Of(bomb).Key, Is.EqualTo(Of(pen).Key), "The bomb has a row of its own.");
                Assert.That(Of(bomb).Kinds, Is.EqualTo(Of(pen).Kinds), "A filter finds the bomb.");
                Assert.That(Of(full).Key, Is.EqualTo(Of(empty).Key), "The bag tells that something is in it.");
                Assert.That(Of(wrench).Kinds, Is.EqualTo(WGItemKinds.Tools));
                Assert.That(Of(wrench).Key, Is.Not.EqualTo(Of(pen).Key));
            });
        });

        WGReachThing Of(EntityUid uid) => CReach.Things.Single(thing => thing.Uid == ToClient(uid));
    }

    /// <summary>A cyborg takes, and so also stores, only what one of its gripper hands is made for.</summary>
    [Test]
    public async Task CyborgTakesWhatItsGrippersTake()
    {
        var borg = await Spawn("BorgChassisEngineer", 0f, 0.3f);
        var cell = await Spawn("PowerCellSmall", 0f);
        var other = await Spawn(Item, 0f);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var borgs = Server.System<BorgSystem>();
            var module = SEntMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities
                .Single(uid => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "WGBorgModuleGripper");
            borgs.InstallAllModules(borg);
            borgs.UnselectModule(borg);
            borgs.SelectModule(borg, module);

            var hands = Server.System<HandPlaceholderSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(hands.WgAnyHandTakes(borg, cell), "No gripper takes a power cell.");
                Assert.That(hands.WgAnyHandTakes(borg, other), Is.False, "A gripper takes anything.");
                Assert.That(SReach.CanTake(borg, cell), "The cyborg can't take what its gripper is made for.");
                Assert.That(SReach.CanTake(borg, other), Is.False, "The cyborg takes what no gripper of it does.");
            });
        });
    }

    /// <summary>A run ends with the wait it is in when the bag is gone, and doesn't go on without one.</summary>
    [Test]
    public async Task LosingTheBagEndsTheRun()
    {
        var bag = await Wear(Bag, "back");
        var items = await SpawnMany(Item, 14, 0.5f);

        await Ask(WGReachAction.Store, items, bag);
        Assert.That(SEntMan.HasComponent<WGReachRunComponent>(SPlayer), "The run didn't start.");

        await Server.WaitAssertion(() =>
            Assert.That(Server.System<InventorySystem>().TryUnequip(SPlayer, "back", silent: true, force: true)));
        await RunSeconds(0.9f);
        Assert.Multiple(() =>
        {
            Assert.That(Stored(bag), Is.Zero);
            Assert.That(SEntMan.HasComponent<WGReachRunComponent>(SPlayer), Is.False, "The run goes on without the bag.");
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
        await RunSeconds(2f);
        Assert.That(Stored(bag), Is.Zero);

        await Client.WaitAssertion(() =>
        {
            CReach.Refresh(CPlayer, null);
            var place = new WGReachPlaceId(WGReachPlaceKind.Surface, ToClient(rack));
            Assert.That(CReach.Things.Count(thing => thing.Place == place), Is.EqualTo(items.Count));
        });
    }

    /// <summary>Two crates of one name keep their numbers when the window shuts and opens again elsewhere.</summary>
    [Test]
    public async Task CratesKeepTheirNumbers()
    {
        await Spawn("CrateGenericSteel", 1f);
        await Spawn("CrateGenericSteel", -1f);
        await Server.WaitPost(() => Transform.SetCoordinates(SPlayer, At(0.2f)));
        await RunTicks(5);

        var before = new Dictionary<EntityUid, int>();
        await Client.WaitAssertion(() =>
        {
            CReach.Refresh(CPlayer, null);
            foreach (var place in CReach.Places)
            {
                before[place.Id.Owner] = place.Number;
            }

            Assert.That(before.Values, Is.EquivalentTo(new[] { 1, 2 }));
            CReach.Forget();
        });

        await Server.WaitPost(() => Transform.SetCoordinates(SPlayer, At(-0.2f)));
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            CReach.Refresh(CPlayer, null);
            Assert.That(CReach.Places.ToDictionary(place => place.Id.Owner, place => place.Number), Is.EqualTo(before));
        });
    }

    /// <summary>A tool belt takes one of each kind of tool out of a pile, and none that it has already.</summary>
    [Test]
    public async Task BeltTakesWhatBelongsInIt()
    {
        var belt = await Wear("ClothingBeltUtility", "belt");
        var wrench = await Spawn("Wrench", 0.5f);
        var crowbar = await Spawn("Crowbar", 0.5f, 0.2f);
        var had = await Spawn("Wirecutter", 0f);
        await Stow(had, belt);
        var cutter = await Spawn("Wirecutter", 0.5f);
        var drivers = await SpawnMany("Screwdriver", 6, 0.4f);
        var other = await Spawn(Item, 0.5f, -0.2f);
        await RunTicks(5);

        await Ask(WGReachAction.Fill, drivers.Concat(new[] { cutter, other, wrench, crowbar }), belt);
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() =>
        {
            var inside = SEntMan.GetComponent<StorageComponent>(belt).Container.ContainedEntities;
            Assert.That(inside.Except(drivers), Is.EquivalentTo(new[] { had, wrench, crowbar }));
            Assert.That(inside.Intersect(drivers).Count(), Is.EqualTo(1), "One screwdriver will do.");
        });
    }
}
