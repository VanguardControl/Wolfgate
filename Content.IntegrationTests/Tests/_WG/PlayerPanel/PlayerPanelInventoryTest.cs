#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Client._WG.PlayerPanel.Sections;
using Content.Client._WG.UserInterface.Controls;
using Content.IntegrationTests.Pair;
using Content.Server._WG.PlayerPanel;
using Content.Server._WG.PlayerPanel.Inventory;
using Content.Server.Administration.Managers;
using Content.Server.Silicons.Borgs;
using Content.Shared._WG.CyborgModules;
using Content.Shared._WG.PlayerPanel;
using Content.Shared._WG.PlayerPanel.Inventory;
using Content.Shared.Administration;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Shared;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Serialization;

namespace Content.IntegrationTests.Tests._WG.PlayerPanel;

/// <summary>
/// The Player Panel's Inventory tab: staff move, give, take and delete what somebody carries from any distance and at any
/// depth, the game's own rules still say what fits and what comes off, and only what the viewer opened is sent.
/// </summary>
[TestFixture]
[TestOf(typeof(WGCarriedSystem))]
public sealed class PlayerPanelInventoryTest
{
    private const string Human = "MobHuman";
    private const string Jumpsuit = "ClothingUniformJumpsuitColorGrey";
    private const string Helmet = "ClothingHeadHelmetBasic";
    private const string Shoes = "ClothingShoesColorBlack";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestCarriedLarge
  parent: BaseStorageItem
  name: large test bag
  components:
  - type: Item
    size: Huge
  - type: Clothing
    slots: [ back ]
    sprite: Clothing/Back/Backpacks/backpack.rsi
  - type: Sprite
    sprite: Clothing/Back/Backpacks/backpack.rsi
    state: icon
  - type: Storage
    maxItemSize: Huge
    grid:
    - 0,0,19,19

- type: entity
  id: WGTestCarriedMiddle
  parent: BaseStorageItem
  name: middle test bag
  components:
  - type: Item
    size: Normal
  - type: Storage
    maxItemSize: Normal
    grid:
    - 0,0,9,9

- type: entity
  id: WGTestCarriedSmall
  parent: BaseStorageItem
  name: small test bag
  components:
  - type: Item
    size: Small
  - type: Storage
    maxItemSize: Small
    grid:
    - 0,0,1,1

- type: entity
  id: WGTestCarriedCoin
  parent: BaseItem
  name: test coin
  components:
  - type: Item
    size: Tiny

- type: entity
  id: WGTestCarriedStuckHat
  parent: ClothingHeadHelmetBasic
  name: stuck test hat
  components:
  - type: UnremovableClothing

- type: entity
  id: WGTestCarriedVoxHat
  parent: ClothingHeadHelmetBasic
  name: vox test hat
  components:
  - type: WGSpeciesWear
    species: [ Vox ]

- type: entity
  id: WGTestCarriedBig
  parent: BaseItem
  name: big test thing
  components:
  - type: Item
    size: Huge
  - type: MultiHandedItem

- type: startingGear
  id: WGTestCarriedGear
  equipment:
    head: WGTestCarriedVoxHat
    jumpsuit: ClothingUniformJumpsuitColorBlack
    pocket1: WGTestCarriedMiddle
";

    /// <summary>Everybody a test needs: a viewer who is a ghost on another map, and a player in a body.</summary>
    private sealed class Scene(TestPair pair, ICommonSession viewer, ICommonSession player, EntityUid ghost, EntityUid body)
    {
        public readonly ICommonSession Viewer = viewer;
        public readonly ICommonSession Player = player;
        public readonly EntityUid Ghost = ghost;
        public readonly EntityUid Body = body;
        public readonly WGPlayerPanelSystem Panels = pair.Server.System<WGPlayerPanelSystem>();
        public readonly InventorySystem Inventory = pair.Server.System<InventorySystem>();
        public readonly SharedContainerSystem Containers = pair.Server.System<SharedContainerSystem>();
        public readonly SharedHandsSystem Hands = pair.Server.System<SharedHandsSystem>();
        public readonly SharedStorageSystem Storage = pair.Server.System<SharedStorageSystem>();
        public readonly IEntityManager EntMan = pair.Server.EntMan;

        public WGPlayerPanelResult Run(string action, WGPlayerPanelArgs? args = null)
        {
            return Panels.Run(Viewer, Player.UserId, null, WGCarriedIds.Section, action, args, true).GetAwaiter().GetResult();
        }

        public WGPlayerPanelResult Move(EntityUid item, WGCarriedKind kind, string id = "", EntityUid? into = null)
        {
            return Run(WGCarriedIds.Move, new WGCarriedMoveArgs(EntMan.GetNetEntity(item), new WGCarriedPlace(kind, id, EntMan.GetNetEntity(into) ?? default)));
        }

        public WGPlayerPanelResult Give(string prototype, WGCarriedKind kind, string id = "", EntityUid? into = null)
        {
            return Run(WGCarriedIds.Give, new WGCarriedGiveArgs(prototype, new WGCarriedPlace(kind, id, EntMan.GetNetEntity(into) ?? default)));
        }

        public WGPlayerPanelResult On(string action, EntityUid item) => Run(action, new WGCarriedItemArgs(EntMan.GetNetEntity(item)));

        public WGCarriedData Read(WGCarriedLook? look = null)
        {
            var request = Panels.Request(Viewer, Player.UserId)!;
            request.Look = look;
            return (WGCarriedData) Panels.Section(WGCarriedIds.Section)!.GetData(request, null)!;
        }

        public EntityUid Wear(string prototype, string slot)
        {
            Assert.That(Inventory.SpawnItemInSlot(Body, slot, prototype, true, true), $"Precondition: {prototype} is worn.");
            return Worn(slot)!.Value;
        }

        public EntityUid? Worn(string slot) => Inventory.TryGetSlotEntity(Body, slot, out var item) ? item : null;

        public EntityUid Put(string prototype, EntityUid bag)
        {
            var item = EntMan.SpawnNextToOrDrop(prototype, Body);
            Assert.That(Storage.Insert(bag, item, out _, playSound: false, stackAutomatically: false), $"Precondition: {prototype} is in the bag.");
            return item;
        }

        public EntityUid? HolderOf(EntityUid item) => Containers.TryGetContainingContainer((item, null, null), out var container) ? container.Owner : null;

        public string Hand(int index) => EntMan.GetComponent<HandsComponent>(Body).SortedHands[index];

        public EntityUid? Held(string hand) => EntMan.GetComponent<HandsComponent>(Body).Hands[hand].HeldEntity;
    }

    private static async Task WithScene(Func<TestPair, Scene, Task> test, string prototype = Human)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var admins = server.ResolveDependency<IAdminManager>();
        var minds = server.System<SharedMindSystem>();
        var here = await pair.CreateTestMap();
        var there = await pair.CreateTestMap();
        var viewer = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var player = await server.AddDummySession("WGCarries");
        EntityUid ghost = default, body = default;
        await server.WaitPost(() =>
        {
            if (admins.IsAdmin(viewer, includeDeAdmin: true))
                admins.ReAdmin(viewer);
            else
                admins.PromoteHost(viewer);

            ghost = server.EntMan.SpawnAttachedTo("AdminObserver", there.GridCoords);
            server.PlayerMan.SetAttachedEntity(viewer, ghost);
            body = server.EntMan.SpawnAttachedTo(prototype, here.GridCoords);
            minds.TransferTo(minds.GetOrCreateMind(player.UserId), body);
        });
        await pair.RunTicksSync(5);
        await test(pair, new Scene(pair, viewer, player, ghost, body));
        await server.WaitPost(() =>
        {
            foreach (var panel in server.System<WGPlayerPanelSystem>().Panels.ToList())
            {
                panel.Close();
            }
        });
        await server.RemoveDummySession(player);
        await pair.CleanReturnAsync();
    }

    private static Task WithScene(Action<Scene> test, string prototype = Human)
    {
        return WithScene((pair, scene) => pair.Server.WaitAssertion(() => test(scene)), prototype);
    }

    [Test]
    public async Task ThingsMoveAtAnyDepthFromAnyDistance()
    {
        await WithScene(scene =>
        {
            scene.Wear(Jumpsuit, "jumpsuit");
            var large = scene.Wear("WGTestCarriedLarge", "back");
            var middle = scene.Put("WGTestCarriedMiddle", large);
            var small = scene.Put("WGTestCarriedSmall", middle);
            var coin = scene.Put("WGTestCarriedCoin", small);

            // Out of the third bag into a pocket, a hand, another bag, the floor, and back in.
            Check(scene.Move(coin, WGCarriedKind.Slot, "pocket1"));
            Assert.That(scene.Worn("pocket1"), Is.EqualTo(coin));
            Check(scene.Move(coin, WGCarriedKind.Hand, scene.Hand(0)));
            Assert.That(scene.Held(scene.Hand(0)), Is.EqualTo(coin));
            Assert.That(scene.Worn("pocket1"), Is.Null);
            Check(scene.Move(coin, WGCarriedKind.Inside, into: large));
            Assert.That(scene.HolderOf(coin), Is.EqualTo(large));
            Check(scene.Move(coin, WGCarriedKind.Floor));
            Assert.That(scene.HolderOf(coin), Is.Null);
            Check(scene.Move(coin, WGCarriedKind.Inside, into: small));
            Assert.That(scene.HolderOf(coin), Is.EqualTo(small));

            // A bag with its contents.
            Check(scene.Move(small, WGCarriedKind.Slot, "pocket2"));
            Assert.That(scene.HolderOf(coin), Is.EqualTo(small));
            Assert.That(scene.Worn("pocket2"), Is.EqualTo(small));

            // To the viewer, who is a ghost on another map.
            Check(scene.On(WGCarriedIds.Take, coin));
            Assert.That(scene.EntMan.GetComponent<TransformComponent>(coin).MapID, Is.EqualTo(scene.EntMan.GetComponent<TransformComponent>(scene.Ghost).MapID));

            // It isn't theirs any more, so nothing more can be done with it here.
            Assert.That(scene.On(WGCarriedIds.Delete, coin).Done, Is.False);
            Assert.That(scene.EntMan.EntityExists(coin), Is.True);
        });
    }

    [Test]
    public async Task WhatTheGameRefusesIsRefusedWithAReason()
    {
        await WithScene(scene =>
        {
            var jumpsuit = scene.Wear(Jumpsuit, "jumpsuit");
            var large = scene.Wear("WGTestCarriedLarge", "back");
            var small = scene.Put("WGTestCarriedSmall", large);
            var helmet = scene.Put(Helmet, large);
            var middle = scene.Put("WGTestCarriedMiddle", large);

            foreach (var refused in new[]
                     {
                         scene.Move(helmet, WGCarriedKind.Slot, "shoes"),
                         scene.Move(large, WGCarriedKind.Slot, "pocket1"),
                         scene.Move(middle, WGCarriedKind.Inside, into: small),
                         scene.Move(large, WGCarriedKind.Inside, into: small),
                         scene.Move(large, WGCarriedKind.Inside, into: large),
                         scene.Move(helmet, WGCarriedKind.Slot, "nosuchslot"),
                         scene.Move(helmet, WGCarriedKind.Hand, "nosuchhand"),
                         scene.Move(helmet, WGCarriedKind.Module),
                         scene.Move(scene.Body, WGCarriedKind.Floor),
                         scene.Give(Helmet, WGCarriedKind.Slot, "shoes"),
                         scene.Give(Human, WGCarriedKind.Floor),
                         scene.Give("NoSuchPrototype", WGCarriedKind.Floor),
                     })
            {
                Assert.That(refused.Done, Is.False, refused.Text);
                Assert.That(refused.Text, Is.Not.Empty.And.Not.Contain("wg-player-panel"));
            }

            Assert.That(scene.HolderOf(helmet), Is.EqualTo(large));
            Assert.That(scene.HolderOf(small), Is.EqualTo(large));
            Assert.That(scene.Worn("back"), Is.EqualTo(large));
            Assert.That(scene.Worn("shoes"), Is.Null, "A thing that didn't fit isn't left behind either.");

            // Pockets hang on the jumpsuit.
            Check(scene.Move(jumpsuit, WGCarriedKind.Floor));
            Assert.That(scene.Give("WGTestCarriedCoin", WGCarriedKind.Slot, "pocket1").Done, Is.False);

            // An organ is in the body, but nothing they carry.
            var organ = scene.EntMan.AllEntities<Content.Shared.Body.Organ.OrganComponent>().First(found => found.Comp.Body == scene.Body).Owner;
            Assert.That(scene.Move(organ, WGCarriedKind.Floor).Done, Is.False);
            Assert.That(scene.On(WGCarriedIds.Delete, organ).Done, Is.False);
            Assert.That(scene.On(WGCarriedIds.ForceOff, organ).Done, Is.False);
        });
    }

    [Test]
    public async Task ThingsChangePlacesAndWhatHangsOnThemFollows()
    {
        await WithScene(scene =>
        {
            var jumpsuit = scene.Wear(Jumpsuit, "jumpsuit");
            var large = scene.Wear("WGTestCarriedLarge", "back");
            var other = scene.Put("ClothingUniformJumpsuitColorBlack", large);
            var coin = scene.Wear("WGTestCarriedCoin", "pocket1");

            // The other jumpsuit in place of the worn one: the pocket keeps its coin, and the worn one goes into the bag.
            Check(scene.Move(other, WGCarriedKind.Slot, "jumpsuit"));
            Assert.That(scene.Worn("jumpsuit"), Is.EqualTo(other));
            Assert.That(scene.HolderOf(jumpsuit), Is.EqualTo(large));
            Assert.That(scene.Worn("pocket1"), Is.EqualTo(coin));

            // Hand to hand.
            Check(scene.Give("WGTestCarriedCoin", WGCarriedKind.Hand, scene.Hand(0)));
            Check(scene.Give("WGTestCarriedSmall", WGCarriedKind.Hand, scene.Hand(1)));
            var left = scene.Held(scene.Hand(0))!.Value;
            var right = scene.Held(scene.Hand(1))!.Value;
            Check(scene.Move(left, WGCarriedKind.Hand, scene.Hand(1)));
            Assert.That(scene.Held(scene.Hand(1)), Is.EqualTo(left));
            Assert.That(scene.Held(scene.Hand(0)), Is.EqualTo(right));

            // Taken off, the jumpsuit leaves nothing in slots that need it.
            var result = scene.Move(other, WGCarriedKind.Floor);
            Check(result);
            Assert.That(scene.Worn("pocket1"), Is.Null);
            Assert.That(scene.HolderOf(coin), Is.Null);

            // Something new in a full slot puts the old one on the floor.
            Check(scene.Give(Shoes, WGCarriedKind.Slot, "shoes"));
            var old = scene.Worn("shoes")!.Value;
            Check(scene.Give(Shoes, WGCarriedKind.Slot, "shoes"));
            Assert.That(scene.Worn("shoes"), Is.Not.Null.And.Not.EqualTo(old));
            Assert.That(scene.HolderOf(old), Is.Null);
        });
    }

    [Test]
    public async Task WhatIsStuckSaysSoAndComesOffByForce()
    {
        await WithScene(scene =>
        {
            var hat = scene.Wear("WGTestCarriedStuckHat", "head");
            var shown = scene.Read().Spots.Single(spot => spot.Place == new WGCarriedPlace(WGCarriedKind.Slot, "head")).Item!;
            Assert.That(shown.Held, Is.Not.Null.And.Not.Empty);
            Assert.That(shown.Never, Is.False);

            var refused = scene.Move(hat, WGCarriedKind.Floor);
            Assert.That(refused.Done, Is.False);
            Assert.That(refused.Text, Does.Contain(shown.Held!));
            Assert.That(scene.On(WGCarriedIds.Take, hat).Done, Is.False);
            Assert.That(scene.Give(Helmet, WGCarriedKind.Slot, "head").Done, Is.False);
            Assert.That(scene.Run(WGCarriedIds.Dress, new WGPlayerPanelTextArgs("PassengerGear")).Done, Is.False, "An outfit doesn't tear it off.");
            Assert.That(scene.Worn("head"), Is.EqualTo(hat));

            var unread = scene.Panels.Run(scene.Viewer, scene.Player.UserId, null, WGCarriedIds.Section, WGCarriedIds.ForceOff,
                new WGCarriedItemArgs(scene.EntMan.GetNetEntity(hat))).GetAwaiter().GetResult();
            Assert.That(unread.Done, Is.False, "The warning has to be confirmed.");
            Check(scene.On(WGCarriedIds.ForceOff, hat));
            Assert.That(scene.Worn("head"), Is.Null);

            // A hardsuit's helmet goes with its suit.
            var suit = scene.Wear("ClothingOuterHardsuitEngineering", "outerClothing");
            var parts = scene.Read(new WGCarriedLook { Open = { new WGCarriedOpened(scene.EntMan.GetNetEntity(suit), 40) } }).Open.Single().Items;
            Assert.That(parts, Is.Not.Empty);
            Assert.That(parts.All(part => part is { Held: not null, Never: true }), Is.True);
            Check(scene.Move(suit, WGCarriedKind.Floor));
        });
    }

    [Test]
    public async Task DeletingSparesPlayers()
    {
        await WithScene(scene =>
        {
            var large = scene.Wear("WGTestCarriedLarge", "back");
            var middle = scene.Put("WGTestCarriedMiddle", large);
            var coin = scene.Put("WGTestCarriedCoin", middle);
            var mouse = scene.Put("WGTestCarriedCoin", middle);
            var minds = scene.EntMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(null, "Somebody Small"), mouse);

            Assert.That(scene.On(WGCarriedIds.Delete, large).Done, Is.False, "Somebody is in the bag in the bag.");
            Assert.That(scene.EntMan.EntityExists(large), Is.True);
            Check(scene.On(WGCarriedIds.Delete, coin));
            Assert.That(scene.EntMan.EntityExists(coin), Is.False);

            Check(scene.Move(mouse, WGCarriedKind.Floor));
            Check(scene.On(WGCarriedIds.Delete, large));
            Assert.That(scene.EntMan.EntityExists(middle), Is.False);
            Assert.That(scene.EntMan.EntityExists(mouse), Is.True);
        });
    }

    /// <summary>However deep somebody is, what they are in isn't deleted.</summary>
    [Test]
    public async Task DeletingLooksAllTheWayDown()
    {
        await WithScene(scene =>
        {
            var outer = scene.Put("WGTestCarriedCoin", scene.Wear("WGTestCarriedLarge", "back"));
            var inner = outer;
            for (var i = 0; i < 40; i++)
            {
                var next = scene.EntMan.SpawnNextToOrDrop("WGTestCarriedCoin", scene.Body);
                Assert.That(scene.Containers.Insert(next, scene.Containers.EnsureContainer<Container>(inner, "test_nest")), "Precondition: one more layer.");
                inner = next;
            }

            var minds = scene.EntMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(null, "Somebody Deep");
            minds.TransferTo(mind, inner);
            Assert.That(scene.On(WGCarriedIds.Delete, outer).Done, Is.False);
            Assert.That(scene.EntMan.EntityExists(inner), Is.True);

            minds.TransferTo(mind, null);
            Check(scene.On(WGCarriedIds.Delete, outer));
            Assert.That(scene.EntMan.EntityExists(inner), Is.False);
        });
    }

    [Test]
    public async Task BigThingsNeedBothHands()
    {
        await WithScene(scene =>
        {
            scene.Wear("WGTestCarriedLarge", "back");
            Check(scene.Give("WGTestCarriedCoin", WGCarriedKind.Hand, scene.Hand(1)));
            Assert.That(scene.Give("WGTestCarriedBig", WGCarriedKind.Hand, scene.Hand(0)).Done, Is.False, "The other hand holds something else.");
            Check(scene.On(WGCarriedIds.Delete, scene.Held(scene.Hand(1))!.Value));

            // One big thing in place of another: both hands are free by then, and both are taken again.
            Check(scene.Give("WGTestCarriedBig", WGCarriedKind.Hand, scene.Hand(0)));
            var first = scene.Held(scene.Hand(0))!.Value;
            Assert.That(scene.Held(scene.Hand(1)), Is.Not.Null, "Precondition: it takes both.");
            Check(scene.Give("WGTestCarriedBig", WGCarriedKind.Hand, scene.Hand(0)));
            var second = scene.Held(scene.Hand(0))!.Value;
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(scene.Held(scene.Hand(1)), Is.Not.Null.And.Not.EqualTo(first));
            Assert.That(scene.HolderOf(first), Is.Null);

            // A viewer with one hand free finds it beside them, and with both free holds it.
            var hand = scene.EntMan.GetComponent<HandsComponent>(scene.Ghost).SortedHands[0];
            var pen = scene.EntMan.SpawnNextToOrDrop("WGTestCarriedCoin", scene.Ghost);
            Assert.That(scene.Hands.TryPickup(scene.Ghost, pen, hand, checkActionBlocker: false), "Precondition: one hand is full.");
            Check(scene.On(WGCarriedIds.Take, second));
            Assert.That(scene.HolderOf(second), Is.Null);
            Assert.That(scene.EntMan.GetComponent<TransformComponent>(second).MapID, Is.EqualTo(scene.EntMan.GetComponent<TransformComponent>(scene.Ghost).MapID));
            scene.EntMan.DeleteEntity(pen);
            Check(scene.Give("WGTestCarriedBig", WGCarriedKind.Hand, scene.Hand(0)));
            var third = scene.Held(scene.Hand(0))!.Value;
            Check(scene.On(WGCarriedIds.Take, third));
            Assert.That(scene.HolderOf(third), Is.EqualTo(scene.Ghost));
        });
    }

    [Test]
    public async Task AnOutfitPutsOnWhatFits()
    {
        await WithScene(scene =>
        {
            var result = scene.Run(WGCarriedIds.Dress, new WGPlayerPanelTextArgs("WGTestCarriedGear"));
            Check(result);
            Assert.That(result.Text, Does.Contain("vox test hat"));
            Assert.That(scene.Worn("head"), Is.Null);
            Assert.That(scene.Worn("jumpsuit"), Is.Not.Null);
            Assert.That(scene.Worn("pocket1"), Is.Not.Null, "Too big for a pocket, but the outfit means it.");
        });
    }

    [Test]
    public async Task OutfitsKeepTheirOwnThingsInABag()
    {
        await WithScene(scene =>
        {
            var jumpsuit = scene.Wear(Jumpsuit, "jumpsuit");
            var pda = scene.Wear("PassengerPDA", "id");
            var large = scene.Wear("WGTestCarriedLarge", "back");
            scene.Wear(Shoes, "shoes");
            Check(scene.Give("Crowbar", WGCarriedKind.Hand, scene.Hand(0)));
            var crowbar = scene.Held(scene.Hand(0))!.Value;
            var own = new[] { jumpsuit, pda, large, crowbar };
            Check(scene.Run(WGCarriedIds.SaveOutfit));
            Assert.That(scene.Read().Outfit!.Pieces, Is.EqualTo(3), "Jumpsuit, bag and shoes; the ID would be a blank one.");
            Assert.That(scene.Run(WGCarriedIds.WearOutfit).Done, Is.False, "They wear it.");

            Check(scene.Run(WGCarriedIds.Strip));
            var bag = scene.HolderOf(jumpsuit);
            Assert.That(bag, Is.Not.Null);
            Assert.That(scene.EntMan.GetComponent<MetaDataComponent>(bag!.Value).EntityPrototype!.ID, Is.EqualTo(WGCarriedSystem.Bag.Id));
            Assert.That(own.Select(scene.HolderOf), Is.All.EqualTo(bag));
            Assert.That(scene.HolderOf(bag.Value), Is.Null, "It stands at their feet.");
            Assert.That(scene.Read().Spots.Where(spot => spot.Item != null), Is.Empty);
            Assert.That(scene.Run(WGCarriedIds.Strip).Done, Is.False, "There is nothing more, and no empty bag for it.");

            // The bag beside them is theirs to look into, and to put things back from.
            var floor = scene.Read(new WGCarriedLook { Floor = 40, Open = { new WGCarriedOpened(scene.EntMan.GetNetEntity(bag.Value), 40) } });
            Assert.That(floor.Floor!.Items.Select(item => item.Uid), Does.Contain(scene.EntMan.GetNetEntity(bag.Value)));
            Assert.That(floor.Open.Single().Total, Is.EqualTo(5));
            Check(scene.Move(crowbar, WGCarriedKind.Hand, scene.Hand(1)));

            Check(scene.Run(WGCarriedIds.WearOutfit));
            Assert.That(scene.Worn("jumpsuit"), Is.Not.Null.And.Not.EqualTo(jumpsuit), "A copy.");
            Assert.That(scene.Worn("shoes"), Is.Not.Null);
            Assert.That(scene.Worn("id"), Is.Null);

            var copy = scene.Worn("jumpsuit")!.Value;
            Check(scene.Run(WGCarriedIds.Dress, new WGPlayerPanelTextArgs("PassengerGear")));
            Assert.That(scene.Worn("jumpsuit"), Is.Not.EqualTo(copy));
            Assert.That(scene.EntMan.GetComponent<MetaDataComponent>(scene.HolderOf(copy)!.Value).EntityPrototype!.ID, Is.EqualTo(WGCarriedSystem.Bag.Id));
            Assert.That(scene.Run(WGCarriedIds.Dress, new WGPlayerPanelTextArgs("NoSuchGear")).Done, Is.False);
            Assert.That(scene.Worn("jumpsuit"), Is.Not.Null, "An outfit there isn't leaves them as they are.");
        });
    }

    [Test]
    public async Task ACyborgHasModulesAndACell()
    {
        await WithScene(scene =>
        {
            var borgs = scene.EntMan.System<BorgSystem>();
            var chassis = scene.EntMan.GetComponent<BorgChassisComponent>(scene.Body);
            borgs.SetMaxModules((scene.Body, chassis), 2);
            borgs.SetModuleWhitelist((scene.Body, chassis), null);
            foreach (var old in chassis.ModuleContainer.ContainedEntities.ToList())
            {
                scene.EntMan.DeleteEntity(old);
            }

            Check(scene.Give("BorgModuleTool", WGCarriedKind.Module));
            Assert.That(scene.Give("BorgModuleTool", WGCarriedKind.Module).Done, Is.False, "It has one like it.");
            Assert.That(scene.Give("Crowbar", WGCarriedKind.Module).Done, Is.False);
            Check(scene.Give("BorgModuleCable", WGCarriedKind.Module));
            Assert.That(chassis.ModuleCount, Is.EqualTo(2));

            var data = scene.Read();
            Assert.That(data.Cyborg, Is.True);
            Assert.That(data.Spots.Count(spot => spot.Place.Kind == WGCarriedKind.Module), Is.EqualTo(2));
            Assert.That(data.Spots.Count(spot => spot.Place.Kind == WGCarriedKind.Brain), Is.EqualTo(1));

            // One its character owns stays owned when staff take it out.
            var module = chassis.ModuleContainer.ContainedEntities[0];
            scene.EntMan.EnsureComponent<WGCyborgModulePaidComponent>(module).User = scene.Player.UserId;
            Check(scene.Move(module, WGCarriedKind.Floor));
            Assert.That(chassis.ModuleCount, Is.EqualTo(1));
            Assert.That(scene.EntMan.HasComponent<WGCyborgModulePaidComponent>(module), Is.False);

            // The panel is shut, which staff don't have to open.
            Check(scene.Give("PowerCellMedium", WGCarriedKind.Cell));
            Check(scene.Run(WGCarriedIds.Charge));
            Assert.That(scene.Read().Charge, Is.EqualTo(100));
        }, "BorgChassisGeneric");
    }

    /// <summary>
    /// Somebody with about 150 things in their bags. Closed, the bags are only counted; an opened one sends as many rows as
    /// were asked for; and the client doesn't get the things themselves either.
    /// </summary>
    [Test]
    public async Task OnlyWhatIsOpenIsSent()
    {
        await WithScene(async (pair, scene) =>
        {
            var server = pair.Server;
            var serializer = server.ResolveDependency<IRobustSerializer>();
            EntityUid large = default, middle = default, worn = default;
            var inside = new List<NetEntity>();
            // Test servers send every client everything unless told otherwise.
            var pvs = server.CfgMan.GetCVar(CVars.NetPVS);
            await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, true));
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() =>
            {
                worn = scene.Wear(Jumpsuit, "jumpsuit");
                large = scene.Wear("WGTestCarriedLarge", "back");
                for (var i = 0; i < 100; i++)
                {
                    inside.Add(scene.EntMan.GetNetEntity(scene.Put("WGTestCarriedCoin", large)));
                }

                middle = scene.Put("WGTestCarriedMiddle", large);
                for (var i = 0; i < 48; i++)
                {
                    inside.Add(scene.EntMan.GetNetEntity(scene.Put("WGTestCarriedCoin", middle)));
                }

                scene.EntMan.System<MetaDataSystem>().SetEntityName(scene.EntMan.GetEntity(inside[^1]), "Lucky Coin");

                var bag = scene.EntMan.GetNetEntity(large);
                var deeper = scene.EntMan.GetNetEntity(middle);
                var closed = scene.Read();
                Assert.That(closed.Open, Is.Empty);
                Assert.That(closed.Spots.Single(spot => spot.Place.Id == "back").Item!.Inside, Is.EqualTo(101));

                var open = scene.Read(new WGCarriedLook { Open = { new WGCarriedOpened(bag, WGCarriedLook.RowStep) } });
                Assert.That(open.Open.Single().Items, Has.Count.EqualTo(WGCarriedLook.RowStep));
                Assert.That(open.Open.Single().Total, Is.EqualTo(101));

                var all = scene.Read(new WGCarriedLook { Open = { new WGCarriedOpened(bag, 1000), new WGCarriedOpened(deeper, 1000) } });
                Assert.That(all.Open.Sum(branch => branch.Items.Count), Is.EqualTo(149));

                var found = scene.Read(new WGCarriedLook { Search = "lucky" });
                Assert.That(found.HitsTotal, Is.EqualTo(1));
                Assert.That(found.Hits.Single().Path, Is.EqualTo("large test bag > middle test bag"));
                var many = scene.Read(new WGCarriedLook { Search = "test coin" });
                Assert.That(many.Hits, Has.Count.EqualTo(WGCarriedLook.MaxHits));
                Assert.That(many.HitsTotal, Is.EqualTo(147));

                // What somebody else carries, or a list that is no list, opens nothing.
                Assert.That(scene.Read(new WGCarriedLook { Open = { new WGCarriedOpened(scene.EntMan.GetNetEntity(scene.Ghost), 40) } }).Open, Is.Empty);
                Assert.That(scene.Read(new WGCarriedLook { Open = null!, Search = null! }).Open, Is.Empty);

                var sizes = new[] { ("closed", closed), ("one bag open, 40 rows", open), ("everything open, 149 rows", all), ("50 hits", many) }
                    .Select(entry => (entry.Item1, Size(serializer, entry.Item2))).ToList();
                foreach (var (what, size) in sizes)
                {
                    TestContext.Out.WriteLine($"Inventory tab, {what}: {size} bytes");
                }

                Assert.That(sizes[0].Item2, Is.LessThan(4096), "Closed bags cost next to nothing.");
                Assert.That(sizes[1].Item2, Is.LessThan(8192));
                Assert.That(sizes[2].Item2, Is.LessThan(20480));
            });

            await server.WaitPost(() => scene.Panels.Open(scene.Viewer, scene.Player.UserId, tab: WGCarriedIds.Section));
            await WaitFor(pair, () => pair.Client.EntMan.TryGetEntity(scene.EntMan.GetNetEntity(large), out _), "The client never got what the picture shows.");
            await pair.RunTicksSync(30);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(pair.Client.EntMan.TryGetEntity(scene.EntMan.GetNetEntity(worn), out _), Is.True);
                var sent = inside.Count(item => pair.Client.EntMan.TryGetEntity(item, out _));
                TestContext.Out.WriteLine($"Things in the bags sent as entities: {sent} of {inside.Count}");
                Assert.That(sent, Is.Zero, "The header's picture needs none of what is in the bags.");
            });
            await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, pvs));
        });
    }

    /// <summary>The window: a bag opens in place, only rows in view are made, a drop reaches the server, and the picked thing says what can be done.</summary>
    [Test]
    public async Task TheWindowOpensBagsAndMovesThings()
    {
        await WithScene(async (pair, scene) =>
        {
            var server = pair.Server;
            var client = pair.Client;
            var ui = client.ResolveDependency<IUserInterfaceManager>();
            EntityUid large = default, coin = default;
            await server.WaitAssertion(() =>
            {
                scene.Wear(Jumpsuit, "jumpsuit");
                large = scene.Wear("WGTestCarriedLarge", "back");
                coin = scene.Put("WGTestCarriedCoin", large);
                for (var i = 0; i < 99; i++)
                {
                    scene.Put("WGTestCarriedCoin", large);
                }

                scene.Panels.Open(scene.Viewer, scene.Player.UserId, tab: WGCarriedIds.Section);
            });

            WGInventoryControl? tab = null;
            await WaitFor(pair, () => (tab = ui.WindowRoot.Children.OfType<WGPlayerPanelWindow>().SelectMany(Inside).OfType<WGInventoryControl>().FirstOrDefault()) != null
                                      && tab.List.Rows.Any(row => row.Item != null), "The tab never showed the bag.");
            var bag = scene.EntMan.GetNetEntity(large);
            await client.WaitAssertion(() =>
            {
                Assert.That(tab!.List.Rows, Has.Count.EqualTo(2), "The bag, and the floor.");
                Assert.That(tab.Tiles.Any(tile => tile.Tile.Spot is { Item: not null, Place.Id: "jumpsuit" }), Is.True);
                tab.List.Press(tab.List.Rows[0], true);
            });
            await WaitFor(pair, () => tab!.List.Rows.Count(row => row.Depth == 1) == WGCarriedLook.RowStep + 1, "The bag never opened.");
            await client.WaitAssertion(() =>
            {
                Assert.That(tab!.List.Made, Is.LessThan(30), "Only the rows in view are controls.");
                Assert.That(tab.List.Rows.Single(row => row.More != null).Title, Does.Contain("60"));

                // Picked, a thing offers what fits it.
                tab.List.Press(tab.List.Rows.First(row => row.Item?.Uid == scene.EntMan.GetNetEntity(coin)), false);
                Assert.That(tab.Picked.NameText, Is.EqualTo("test coin"));
                Assert.That(tab.Picked.Offered.Count(), Is.EqualTo(4), "To the floor, to the viewer, Inspect and Delete.");
                tab.DropOn(scene.EntMan.GetNetEntity(coin), new Content.Client._WG.PlayerPanel.Inventory.WGCarriedDrop(new WGCarriedPlace(WGCarriedKind.Slot, "pocket1")));
            });
            await WaitFor(pair, () => tab!.Tiles.Any(tile => tile.Tile.Spot is { Place.Id: "pocket1", Item: { } item } && item.Uid == scene.EntMan.GetNetEntity(coin)), "The coin never got into the pocket.");
            await server.WaitAssertion(() => Assert.That(scene.Worn("pocket1"), Is.EqualTo(coin)));

            // Another look at the same bag: searching, and closing it.
            await client.WaitPost(() => tab!.Search("pocket"));
            await WaitFor(pair, () => tab!.List.Rows.Count == 1 && tab.List.Rows[0].Item == null, "Nothing is called that.");
            await client.WaitPost(() => tab!.Search("test coin"));
            await WaitFor(pair, () => tab!.List.Rows.Count == WGCarriedLook.MaxHits + 1, "The search never found the coins.");
            await client.WaitPost(() => tab!.Search(string.Empty));
            await WaitFor(pair, () => tab!.List.Rows.Any(row => row.Item?.Uid == bag && row.IsOpen), "The bag is open as it was.");

            // Delete is pressed once on the picked pocket, and then something else is in there.
            var window = ui.WindowRoot.Children.OfType<WGPlayerPanelWindow>().Single();
            var sent = 0;
            WGWarnButton delete = null!;
            await client.WaitPost(() =>
            {
                window.OnMessage += message => sent += message is WGPlayerPanelActionMessage ? 1 : 0;
                var pocket = tab!.Tiles.Single(tile => tile.Place.Id == "pocket1").Tile.Spot!;
                tab.Pick(pocket.Place, pocket.Item!.Uid);
                delete = tab.Picked.Offered.OfType<WGWarnButton>().Single();
            });
            await pair.RunTicksSync(5);
            await Press(delete);
            await client.WaitAssertion(() =>
            {
                Assert.That(delete.IsArmed, Is.True, "Precondition: the first press asks.");
                tab!.SetData(Pocket("Crowbar", 4001));
                Assert.That(delete.IsArmed, Is.False, "The press was meant for the coin.");
            });
            await Press(delete);
            Assert.That(sent, Is.Zero, "Nothing was deleted.");
            await client.WaitAssertion(() =>
            {
                Assert.That(delete.IsArmed, Is.True);
                var empty = Pocket(null, 0);
                tab!.SetData(empty);
                Assert.That(delete.IsArmed, Is.False, "Nor for an empty pocket.");

                // The server lists so many and no more.
                var full = Pocket(null, 0);
                full.Spots.Add(new WGCarriedSpot(new WGCarriedPlace(WGCarriedKind.Slot, "back"), "Back", string.Empty, default, default,
                    new WGCarriedItem(bag, null, "WGTestCarriedLarge", 1, WGCarriedLook.MaxRows + 1, true, null, false)));
                var rows = Enumerable.Range(0, WGCarriedLook.MaxRows).Select(i => new WGCarriedItem(new NetEntity(500000 + i), null, "Crowbar", 1, 0, false, null, false)).ToList();
                full.Open.Add(new WGCarriedBranch(bag, rows, WGCarriedLook.MaxRows + 1));
                tab.SetData(full);
                Assert.That(tab.List.Rows.Any(row => row.More != null), Is.False);
                full.Open[0] = new WGCarriedBranch(bag, rows.Take(40).ToList(), WGCarriedLook.MaxRows + 1);
                tab.SetData(full);
                Assert.That(tab.List.Rows.Count(row => row.More != null), Is.EqualTo(1));
            });
            return;

            static WGCarriedData Pocket(string? prototype, int uid)
            {
                var data = new WGCarriedData();
                data.Spots.Add(new WGCarriedSpot(new WGCarriedPlace(WGCarriedKind.Slot, "pocket1"), "Left Pocket", string.Empty, default, default,
                    prototype == null ? null : new WGCarriedItem(new NetEntity(uid), null, prototype, 1, 0, false, null, false)));
                return data;
            }

            async Task Press(Control button)
            {
                foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
                {
                    var middle = button.PixelSize / 2;
                    var place = new ScreenCoordinates(button.GlobalPixelPosition + middle, button.Window?.Id ?? default);
                    await client.DoGuiEvent(button, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, place, default, middle / button.UIScale, middle));
                }
            }
        });
    }

    private static void Check(WGPlayerPanelResult result)
    {
        Assert.That(result.Done, Is.True, result.Text);
    }

    private static int Size(IRobustSerializer serializer, WGCarriedData data)
    {
        using var stream = new MemoryStream();
        serializer.Serialize(stream, data);
        return (int) stream.Length;
    }

    private static IEnumerable<Control> Inside(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var deeper in Inside(child))
            {
                yield return deeper;
            }
        }
    }

    private static async Task WaitFor(TestPair pair, Func<bool> done, string message)
    {
        var met = false;
        for (var i = 0; i < 300 && !met; i++)
        {
            await pair.RunTicksSync(2);
            await Task.Delay(5);
            await pair.Client.WaitPost(() => met = done());
        }

        Assert.That(met, message);
    }
}
