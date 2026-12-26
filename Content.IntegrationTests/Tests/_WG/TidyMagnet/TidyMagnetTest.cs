using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._WG.TidyMagnet;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Disposal.Components;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.TidyMagnet;

/// <summary>Tests tidy magnets: what they take and leave, where they put it, and that a broken hold loses nothing.</summary>
[TestFixture]
public sealed class TidyMagnetTest
{
    private const string Clothes = "ClothingUniformJumpsuitColorGrey";
    private const string Trash = "TrashBananaPeel";

    private static readonly Vector2 ShipPos = new(300f, 0f);

    /// <summary>The tile in front of a machine that nobody turned, for one standing at 5, 5.</summary>
    private static readonly Vector2i Front = new(5, 4);

    /// <summary>A floor with a powered station magnet at 5, 5 that waits a second instead of a minute.</summary>
    private static (EntityUid Grid, Entity<WGTidyMagnetComponent> Magnet) Station(TestPair pair, MapId map)
    {
        var grid = DrydockTest.CreateShip(pair, map, ShipPos);
        DrydockTest.SetFloor(pair, grid, 12);
        return (grid, Machine(pair, grid, "WGTidyMagnet"));
    }

    /// <summary>A 12 by 12 hull whose middle 4 by 4 tiles are walled in, with a powered ship magnet at 5, 5 inside.</summary>
    private static (EntityUid Grid, Entity<WGTidyMagnetComponent> Magnet) Ship(TestPair pair, MapId map)
    {
        var grid = DrydockTest.CreateShip(pair, map, ShipPos);
        DrydockTest.SetFloor(pair, grid, 12);
        for (var x = 3; x <= 8; x++)
        {
            for (var y = 3; y <= 8; y++)
            {
                if (x is 3 or 8 || y is 3 or 8)
                    DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(x, y));
            }
        }

        var magnet = Machine(pair, grid, "WGHullTidyMagnet");
        magnet.Comp.Settings.Enabled = true;
        magnet.Comp.Settings.StillSeconds = 1;
        return (grid, magnet);
    }

    private static Entity<WGTidyMagnetComponent> Machine(TestPair pair, EntityUid grid, string proto, Vector2i? tile = null)
    {
        var em = pair.Server.EntMan;
        var uid = DrydockTest.SpawnAnchored(pair, grid, proto, tile ?? new Vector2i(5, 5));
        em.GetComponent<ApcPowerReceiverComponent>(uid).NeedsPower = false;
        var magnet = em.GetComponent<WGTidyMagnetComponent>(uid);
        magnet.Settings.LyingSeconds = 1;
        magnet.Settings.Wait = 0.25f;
        magnet.ScanInterval = TimeSpan.FromSeconds(0.5);
        return (uid, magnet);
    }

    private static EntityUid Drop(TestPair pair, EntityUid grid, string proto, float x, float y)
    {
        return pair.Server.EntMan.SpawnAttachedTo(proto, new EntityCoordinates(grid, x, y));
    }

    private static Vector2i TileOf(TestPair pair, EntityUid item)
    {
        return pair.Server.EntMan.GetComponent<TransformComponent>(item).LocalPosition.Floored();
    }

    private static bool IsAt(TestPair pair, EntityUid grid, EntityUid item, Vector2i tile)
    {
        var em = pair.Server.EntMan;
        return em.EntityExists(item) && em.GetComponent<TransformComponent>(item).ParentUid == grid && TileOf(pair, item) == tile;
    }

    /// <summary>Runs long enough for every item in these tests to be seen, waited for and moved.</summary>
    private static Task Settle(TestPair pair)
    {
        return pair.Server.WaitRunTicks(300);
    }

    [Test]
    public async Task BringsLooseItemsToTheTileInFront()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default, far = default, tabled = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.Reach = 4f;
            item = Drop(pair, grid, Clothes, 7.5f, 7.5f);
            far = Drop(pair, grid, Clothes, 11.5f, 11.5f);
            DrydockTest.SpawnAnchored(pair, grid, "Rack", new Vector2i(3, 6));
            tabled = Drop(pair, grid, Clothes, 3.5f, 6.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(IsAt(pair, grid, item, Front), Is.True, "An item on the floor should be brought to the target.");
            Assert.That(TileOf(pair, far), Is.EqualTo(new Vector2i(11, 11)), "An item out of reach should stay.");
            Assert.That(TileOf(pair, tabled), Is.EqualTo(new Vector2i(3, 6)), "An item on a rack should stay.");
            Assert.That(pair.Server.EntMan.HasComponent<WGOreMagnetPulledComponent>(item), Is.False,
                "A delivered item should no longer be held.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LeavesWhatItMustNotTake()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var kept = new List<(EntityUid Uid, Vector2i Tile, string Why)>();
        EntityUid grid = default, held = default, holder = default, paper = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, var magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.Kinds = WGTidyKinds.All & ~WGTidyKinds.Papers;
            void Keep(string proto, int x, int y, string why)
            {
                kept.Add((Drop(pair, grid, proto, x + 0.5f, y + 0.5f), new Vector2i(x, y), why));
            }

            Keep("NukeDisk", 2, 2, "the nuclear disk");
            Keep("OrganHumanHeart", 8, 2, "an organ");
            Keep("LeftArmHuman", 8, 8, "a body part");
            Keep("PersonalAI", 2, 5, "something a ghost can take over");

            // Something protected inside something harmless protects both.
            var containers = pair.Server.System<SharedContainerSystem>();
            var bag = Drop(pair, grid, Clothes, 5.5f, 8.5f);
            var disk = em.SpawnAttachedTo("NukeDisk", em.GetComponent<TransformComponent>(bag).Coordinates);
            Assert.That(containers.Insert(disk, containers.EnsureContainer<Container>(bag, "test")), Is.True);
            kept.Add((bag, new Vector2i(5, 8), "clothes with the nuclear disk inside"));

            paper = Drop(pair, grid, "Paper", 8.5f, 5.5f);
            kept.Add((paper, new Vector2i(8, 5), "a kind it is set to leave"));
            // Trash as well as paper, and trash is on.
            Keep("PaperScrap", 3, 7, "something that is also a kind it is set to leave");

            holder = em.SpawnAttachedTo(null, new EntityCoordinates(grid, 6.5f, 7.5f));
            held = em.SpawnAttachedTo(Clothes, new EntityCoordinates(grid, 6.5f, 7.5f));
            Assert.That(containers.Insert(held, containers.EnsureContainer<Container>(holder, "held")), Is.True);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            foreach (var (uid, tile, why) in kept)
            {
                Assert.That(IsAt(pair, grid, uid, tile), Is.True, $"The magnet should leave {why}.");
            }

            Assert.That(em.GetComponent<TransformComponent>(held).ParentUid, Is.EqualTo(holder),
                "The magnet should not take an item out of whatever holds it.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Each kind holds what its label says, with the items whose components would mislead.</summary>
    [Test]
    public async Task KindsMatchTheirLabels()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var system = pair.Server.System<WGTidyMagnetSystem>();
            var expected = new Dictionary<string, WGTidyKinds>
            {
                { "Paper", WGTidyKinds.Papers },
                { "PaperScrap", WGTidyKinds.Papers | WGTidyKinds.Trash },
                { Clothes, WGTidyKinds.Clothing },
                { "ClothingBackpack", WGTidyKinds.Clothing },
                { "Cigarette", WGTidyKinds.Trash },
                { "WeaponPistolMk58", WGTidyKinds.Weapons },
                { "WeaponSubMachineGunDrozd", WGTidyKinds.Weapons },
                { "GrenadeFlashBang", WGTidyKinds.Weapons },
                { "EnergySword", WGTidyKinds.Weapons },
                { "CombatKnife", WGTidyKinds.Weapons },
                { "Crowbar", WGTidyKinds.Tools },
                { "Welder", WGTidyKinds.Tools },
                { "Hemostat", WGTidyKinds.Tools },
                { "FoodMeat", WGTidyKinds.Food },
                { "FoodBreadPlain", WGTidyKinds.Food },
                { "DrinkGinBottleFull", WGTidyKinds.Food },
                { "SheetSteel1", WGTidyKinds.Materials },
                { "CableApcStack1", WGTidyKinds.Materials },
                { "SpaceCash100", WGTidyKinds.Other },
                { "PassengerPDA", WGTidyKinds.Other },
                { "OxygenTank", WGTidyKinds.Other },
                { "Lighter", WGTidyKinds.Other },
            };
            Assert.Multiple(() =>
            {
                foreach (var (proto, kinds) in expected)
                {
                    var item = em.SpawnAtPosition(proto, map.GridCoords);
                    Assert.That(system.KindsOf(item), Is.EqualTo(kinds), $"{proto} is filed wrongly.");
                    em.DeleteEntity(item);
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SwitchingAKindOffStopsAnItemAlreadyHeld()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Station(pair, map.MapId);
            magnet.Comp.PullTimeBase = 2f;
            item = Drop(pair, grid, "Paper", 7.5f, 7.5f);
        });
        await DrydockTest.RunUntil(pair, 300, 1, () => em.HasComponent<WGOreMagnetPulledComponent>(item));

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGOreMagnetPulledComponent>(item), Is.True, "The magnet should hold the paper first.");
            magnet.Comp.Settings.Kinds &= ~WGTidyKinds.Papers;
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(IsAt(pair, grid, item, new Vector2i(7, 7)), Is.True, "The paper should be let go where it lay.");
            Assert.That(em.HasComponent<WGOreMagnetPulledComponent>(item), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SomebodyBesideAnItemKeepsItThere()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        EntityUid grid = default, near = default, away = default, person = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, _) = Station(pair, map.MapId);
            near = Drop(pair, grid, Clothes, 8.5f, 8.5f);
            away = Drop(pair, grid, Clothes, 2.5f, 3.5f);
            person = Drop(pair, grid, "MobHuman", 9.5f, 8.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(TileOf(pair, near), Is.EqualTo(new Vector2i(8, 8)), "An item beside a person should stay.");
            Assert.That(IsAt(pair, grid, away, Front), Is.True, "An item away from everybody should be taken.");
            pair.Server.EntMan.DeleteEntity(person);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() => Assert.That(IsAt(pair, grid, near, Front), Is.True,
            "Once the person left and the time passed, the item should be taken."));
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task WallsStopItUnlessItIsSetToWorkThroughThem(bool through)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, var magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.ThroughWalls = through;
            for (var x = 0; x < 12; x++)
            {
                DrydockTest.SpawnAnchored(pair, grid, "WallSolid", new Vector2i(x, 2));
            }

            // The unit looks out over the tile in front of it, so a wall across that side hides what is past it.
            item = Drop(pair, grid, Clothes, 5.5f, 0.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() => Assert.That(IsAt(pair, grid, item, Front), Is.EqualTo(through)));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RectangleKeepsToItsSides()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        EntityUid grid = default, inside = default, outside = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, var magnet) = Station(pair, map.MapId);
            var settings = magnet.Comp.Settings;
            settings.Rectangle = true;
            settings.ThroughWalls = true;
            (settings.West, settings.East, settings.South, settings.North) = (0, 4, 0, 1);
            inside = Drop(pair, grid, Clothes, 9.5f, 6.5f);
            outside = Drop(pair, grid, Clothes, 4.5f, 6.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(IsAt(pair, grid, inside, Front), Is.True, "An item in the rectangle should be taken.");
            Assert.That(TileOf(pair, outside), Is.EqualTo(new Vector2i(4, 6)), "An item beside the rectangle should stay.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StopsWhenTheTargetIsFullOrGone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var system = pair.Server.System<WGTidyMagnetSystem>();
        EntityUid grid = default, rack = default, item = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Station(pair, map.MapId);
            magnet.Comp.Settings.PileLimit = 1;
            rack = DrydockTest.SpawnAnchored(pair, grid, "Rack", new Vector2i(5, 2));
            Drop(pair, grid, Clothes, 5.5f, 2.5f);
            item = Drop(pair, grid, Clothes, 7.5f, 7.5f);
            system.SetTarget(magnet, rack, null);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.TargetFull));
            Assert.That(TileOf(pair, item), Is.EqualTo(new Vector2i(7, 7)), "With the rack full, the item should stay.");
            magnet.Comp.Settings.PileLimit = 5;
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(IsAt(pair, grid, item, new Vector2i(5, 2)), Is.True, "With room again, the item should reach the rack.");
            em.DeleteEntity(rack);
            item = Drop(pair, grid, Clothes, 7.5f, 7.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.TargetGone));
            Assert.That(TileOf(pair, item), Is.EqualTo(new Vector2i(7, 7)), "With the rack gone, the item should stay.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DisposalUnitGetsTrashButNoCardsOrFullBags()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid unit = default, trash = default, card = default, bag = default;
        await pair.Server.WaitAssertion(() =>
        {
            var (grid, magnet) = Station(pair, map.MapId);
            unit = DrydockTest.SpawnAnchored(pair, grid, "DisposalUnit", new Vector2i(5, 2));
            // It would flush what it gets and take it out of sight.
            em.GetComponent<DisposalUnitComponent>(unit).AutomaticEngage = false;
            pair.Server.System<WGTidyMagnetSystem>().SetTarget(magnet, unit, null);
            trash = Drop(pair, grid, Trash, 7.5f, 7.5f);
            card = Drop(pair, grid, "PassengerIDCard", 3.5f, 7.5f);
            bag = Drop(pair, grid, Clothes, 8.5f, 4.5f);
            var containers = pair.Server.System<SharedContainerSystem>();
            var inside = em.SpawnAttachedTo(Trash, em.GetComponent<TransformComponent>(bag).Coordinates);
            Assert.That(containers.Insert(inside, containers.EnsureContainer<Container>(bag, "test")), Is.True);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var container = em.GetComponent<DisposalUnitComponent>(unit).Container;
            Assert.That(container.Contains(trash), Is.True, "Trash should go into the disposal unit.");
            Assert.That(TileOf(pair, card), Is.EqualTo(new Vector2i(3, 7)), "An ID card should stay.");
            Assert.That(TileOf(pair, bag), Is.EqualTo(new Vector2i(8, 4)), "Something with something inside should stay.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PowerLossHalfwayLeavesTheItemWhereItLay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Station(pair, map.MapId);
            magnet.Comp.PullTimeBase = 5f;
            item = Drop(pair, grid, Clothes, 7.5f, 7.5f);
        });
        await DrydockTest.RunUntil(pair, 300, 1, () => em.HasComponent<WGOreMagnetPulledComponent>(item));

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGOreMagnetPulledComponent>(item), Is.True, "The magnet should hold the item first.");
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.Working));
            pair.Server.System<PowerReceiverSystem>().SetPowerDisabled(magnet, true);
        });
        await pair.Server.WaitRunTicks(60);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGOreMagnetPulledComponent>(item), Is.False, "Without power the magnet should let go.");
            Assert.That(IsAt(pair, grid, item, new Vector2i(7, 7)), Is.True, "The item should still lie where it was.");
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.NoPower));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipMagnetClearsOnlyTheOutside()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default, onHull = default, adrift = default, inside = default, far = default;
        EntityUid other = default, othersItem = default, beside = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, _) = Ship(pair, map.MapId);
            onHull = Drop(pair, grid, Clothes, 1.5f, 1.5f);
            inside = Drop(pair, grid, Clothes, 6.5f, 6.5f);
            adrift = em.Spawn(Clothes, new MapCoordinates(ShipPos + new Vector2(-2f, 6f), map.MapId));
            far = em.Spawn(Clothes, new MapCoordinates(ShipPos + new Vector2(-9f, 6f), map.MapId));

            other = DrydockTest.CreateShip(pair, map.MapId, ShipPos + new Vector2(16f, 0f));
            DrydockTest.SetFloor(pair, other, 5);
            othersItem = Drop(pair, other, Clothes, 0.5f, 0.5f);
            beside = em.Spawn(Clothes, new MapCoordinates(ShipPos + new Vector2(14f, 2f), map.MapId));
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(IsAt(pair, grid, onHull, Front), Is.True, "An item on the hull should be collected.");
            Assert.That(IsAt(pair, grid, adrift, Front), Is.True, "An item adrift beside the hull should be collected.");
            Assert.That(TileOf(pair, inside), Is.EqualTo(new Vector2i(6, 6)), "An item inside the ship should stay.");
            Assert.That(em.GetComponent<TransformComponent>(far).ParentUid, Is.Not.EqualTo(grid), "An item out past the margin should stay.");
            Assert.That(em.GetComponent<TransformComponent>(othersItem).ParentUid, Is.EqualTo(other), "Another ship's item should stay.");
            Assert.That(em.GetComponent<TransformComponent>(beside).ParentUid, Is.Not.EqualTo(grid),
                "An item adrift beside another ship should stay.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipMagnetLeavesABreachedRoomAlone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() => (grid, magnet) = Ship(pair, map.MapId));
        await pair.Server.WaitRunTicks(60);

        await pair.Server.WaitAssertion(() =>
        {
            var hull = em.GetComponent<WGHullTidyMagnetComponent>(magnet);
            Assert.That(hull.Inside, Does.Contain(new Vector2i(6, 6)), "The room should have been seen whole.");
            hull.OutsideAge = TimeSpan.Zero;
            hull.NextOutside = TimeSpan.Zero;
            var mapSystem = pair.Server.System<SharedMapSystem>();
            var gridComp = em.GetComponent<MapGridComponent>(grid);
            var walls = new List<EntityUid>();
            mapSystem.GetAnchoredEntities((grid, gridComp), new Vector2i(8, 6), walls);
            foreach (var wall in walls)
            {
                em.DeleteEntity(wall);
            }

            item = Drop(pair, grid, Clothes, 6.5f, 6.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() => Assert.That(TileOf(pair, item), Is.EqualTo(new Vector2i(6, 6)),
            "An item in a room that was breached should stay."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipMagnetWaitsForPeopleOutsideAndForTheShipToStop()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default, item = default, person = default;
        Entity<WGTidyMagnetComponent> magnet = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, magnet) = Ship(pair, map.MapId);
            item = Drop(pair, grid, Clothes, 1.5f, 1.5f);
            person = Drop(pair, grid, "MobHuman", 1.5f, 4.5f);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(TileOf(pair, item), Is.EqualTo(new Vector2i(1, 1)), "An item near a person outside should stay.");
            em.DeleteEntity(person);
            pair.Server.System<SharedPhysicsSystem>().SetLinearVelocity(grid, new Vector2(20f, 0f));
        });
        await pair.Server.WaitRunTicks(30);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(magnet.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.ShipMoving));
            pair.Server.System<SharedPhysicsSystem>().SetLinearVelocity(grid, Vector2.Zero);
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() => Assert.That(IsAt(pair, grid, item, Front), Is.True,
            "Once the person is gone and the ship stands still, the item should be collected."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TwoMagnetsShareOneRackAndBothStopWhenItIsFull()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var rackTile = new Vector2i(5, 2);
        var items = new List<EntityUid>();
        EntityUid grid = default;
        Entity<WGTidyMagnetComponent> first = default, second = default;
        await pair.Server.WaitAssertion(() =>
        {
            (grid, first) = Station(pair, map.MapId);
            second = Machine(pair, grid, "WGTidyMagnet", new Vector2i(6, 5));
            var rack = DrydockTest.SpawnAnchored(pair, grid, "Rack", rackTile);
            foreach (var magnet in new[] { first, second })
            {
                magnet.Comp.Settings.PileLimit = 3;
                pair.Server.System<WGTidyMagnetSystem>().SetTarget(magnet, rack, null);
            }

            // Both areas hold all of these, so the two also compete for the same items.
            for (var i = 0; i < 5; i++)
            {
                items.Add(Drop(pair, grid, Clothes, 3.5f + i, 7.5f));
            }
        });
        await Settle(pair);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(items.Count(item => IsAt(pair, grid, item, rackTile)), Is.EqualTo(3), "The rack should be filled to its limit.");
            Assert.That(items.Count(item => IsAt(pair, grid, item, TileOf(pair, item)) && TileOf(pair, item).Y == 7), Is.EqualTo(2),
                "The items without room should stay where they lay.");
            Assert.That(items.Any(em.HasComponent<WGOreMagnetPulledComponent>), Is.False, "Neither magnet should still hold anything.");
            Assert.That(first.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.TargetFull));
            Assert.That(second.Comp.Status, Is.EqualTo(WGTidyMagnetStatus.TargetFull));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The magnets by Caelestinus' cryotubes reach every dressing room and leave the gun shop next door alone.</summary>
    [Test]
    public async Task CaelestinusMagnetsCoverTheDressingRoomsAndNotTheShop()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        MapId mapId = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadMap(
                new ResPath("/Maps/_Mono/Outpost/caelestinus_central.yml"), out var loaded, out _), Is.True);
            mapId = loaded!.Value.Comp.MapId;
            server.System<SharedMapSystem>().InitializeMap(mapId);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var areas = new List<Box2i>();
            var magnets = em.AllEntityQueryEnumerator<WGTidyMagnetComponent, TransformComponent>();
            while (magnets.MoveNext(out var uid, out var magnet, out var xform))
            {
                if (xform.MapID != mapId)
                    continue;

                Assert.That(em.EntityExists(magnet.Target), Is.True, $"{em.ToPrettyString(uid)} has no target.");
                var target = em.GetComponent<TransformComponent>(magnet.Target!.Value);
                Assert.That(em.GetComponent<MetaDataComponent>(magnet.Target.Value).EntityPrototype?.ID, Is.EqualTo("Rack"));
                Assert.That(target.ParentUid, Is.EqualTo(xform.ParentUid));
                Assert.That((target.LocalPosition - xform.LocalPosition).Length(), Is.LessThan(magnet.TargetRange));
                Assert.That(em.GetComponent<ApcPowerReceiverComponent>(uid).Provider, Is.Not.Null,
                    $"{em.ToPrettyString(uid)} is out of reach of power.");

                var settings = magnet.Settings;
                Assert.That(settings.Rectangle, Is.True);
                var tile = xform.LocalPosition.Floored();
                areas.Add(new Box2i(tile.X - settings.West, tile.Y - settings.South, tile.X + settings.East, tile.Y + settings.North));
            }

            Assert.That(areas, Has.Count.EqualTo(2));

            // Both corners are tiles of the area, unlike in Box2i.Contains.
            bool Covered(Vector2i tile) => areas.Any(a =>
                tile.X >= a.Left && tile.X <= a.Right && tile.Y >= a.Bottom && tile.Y <= a.Top);

            var rooms = 0;
            var shop = 0;
            var all = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (all.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapID != mapId)
                    continue;

                var tile = xform.LocalPosition.Floored();
                switch (meta.EntityPrototype?.ID)
                {
                    case "SpawnPointLatejoin":
                        rooms++;
                        Assert.That(Covered(tile), Is.True, $"The dressing room at {tile} is not covered.");
                        break;
                    case "NonLethalVendingMachine" or "LessLethalVendingMachine" or "VendingMachineAmmoPOIMercenary" or "GunSafe":
                        shop++;
                        Assert.That(Covered(tile), Is.False, $"The shop at {tile} is in a magnet's area.");
                        break;
                }
            }

            Assert.That(rooms, Is.EqualTo(5));
            Assert.That(shop, Is.GreaterThan(0));
            server.System<SharedMapSystem>().DeleteMap(mapId);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public void SettingsAreHeldToTheirLimits()
    {
        var wild = new WGTidyMagnetSettings { Reach = 900f, West = -4, North = 500, LyingSeconds = 0, Wait = -1f, PileLimit = 9999 };
        var held = wild.Clamped(12f);
        Assert.That(held, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(held!.Reach, Is.EqualTo(12f));
            Assert.That(held.West, Is.EqualTo(0));
            Assert.That(held.North, Is.EqualTo(12));
            Assert.That(held.LyingSeconds, Is.EqualTo(10));
            Assert.That(held.Wait, Is.EqualTo(1f));
            Assert.That(held.PileLimit, Is.EqualTo(60));
            Assert.That(new WGTidyMagnetSettings { Reach = float.NaN }.Clamped(12f), Is.Null);
        });
    }
}
