#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Storage.Controls;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._WG.Asf;
using Content.Shared._WG.Asf;
using Content.Shared._WG.JobCards;
using Content.Shared._WG.Lattice;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Asf;

/// <summary>Checks the Long Watch's field gadgets do what their descriptions say.</summary>
[TestFixture]
public sealed class AsfGadgetsTest
{
    private const string Ephemeris = "WGAsfEphemeris";
    private const string Vesper = "WGAsfVesper";
    private const string Clef = "WGAsfClef";
    private const string Eden = "WGAsfEden";

    /// <summary>An Ephemeris points to Lantern Post, swings to a lit Vesper when asked, and loses one that is picked up.</summary>
    [Test]
    public async Task EphemerisPointsHomeAndToVespers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var far = await pair.CreateTestMap();
        var hands = em.System<SharedHandsSystem>();
        var use = em.System<SharedInteractionSystem>();
        var post = new Vector2(3000f, 0f);
        EntityUid user = default, orrery = default, vesper = default, awayOrrery = default, awayVesper = default;

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 8, 3, gravity: true);
            NumobTestKit.Floor(pair, far, 8, 3, gravity: true);
            ContractFlowTest.Station(server, map, post, "WGAsfLantern");
            user = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 1, 1));
            orrery = em.SpawnAttachedTo(Ephemeris, NumobTestKit.Tile(map, 1, 1));
            vesper = em.SpawnAttachedTo(Vesper, NumobTestKit.Tile(map, 6, 1));
            awayOrrery = em.SpawnAttachedTo(Ephemeris, NumobTestKit.Tile(far, 1, 1));
            awayVesper = em.SpawnAttachedTo(Vesper, NumobTestKit.Tile(far, 6, 1));
            Assert.That(hands.TryPickupAnyHand(user, orrery, checkActionBlocker: false), Is.True);
        });

        WGBearingComponent Needle(EntityUid uid) => em.GetComponent<WGBearingComponent>(uid);
        Vector2 At(EntityUid uid) => em.System<SharedTransformSystem>().GetMapCoordinates(uid).Position;
        async Task Until(Func<bool> done, string what)
        {
            for (var i = 0; i < 20; i++)
            {
                var met = false;
                await server.WaitPost(() => met = done());
                if (met)
                    return;
                await pair.RunSeconds(0.25f);
            }

            Assert.Fail(what);
        }

        await Until(() => Needle(orrery).Target is { } t && Vector2.Distance(t.Position, post) < 10f, "It never pointed to Lantern Post.");
        Assert.That(Needle(awayOrrery).Target, Is.Null, "It pointed somewhere on a map with no post and no lit Vesper.");

        await server.WaitAssertion(() =>
        {
            var toggle = em.System<ItemToggleSystem>();
            Assert.That(toggle.TryActivate(vesper), Is.True);
            Assert.That(toggle.TryActivate(awayVesper), Is.True);
        });
        await Until(() => Needle(awayOrrery).Target is { } t && Vector2.Distance(t.Position, At(awayVesper)) < 1f,
            "Out of the post's reach, it never pointed to the lit Vesper.");
        await server.WaitAssertion(() =>
        {
            Assert.That(Vector2.Distance(Needle(orrery).Target!.Value.Position, post), Is.LessThan(10f), "Home comes first.");
            Assert.That(use.UseInHandInteraction(user, orrery), Is.True);
            Assert.That(Vector2.Distance(Needle(orrery).Target!.Value.Position, At(vesper)), Is.LessThan(1f), "Using it swings it to the Vesper.");
        });
        await pair.RunTicksSync(5);
        await pair.Client.WaitAssertion(() =>
        {
            var seen = pair.Client.EntMan.GetComponent<WGBearingComponent>(pair.ToClientUid(orrery));
            Assert.That(seen.Label?.Id, Is.EqualTo("wg-asf-ephemeris-vesper"), "The holder's client knows what it points to.");
        });

        // In a hand it guides nobody, so it can't follow whoever carries it.
        await server.WaitAssertion(() => Assert.That(hands.TryPickupAnyHand(user, vesper, checkActionBlocker: false), Is.True));
        await Until(() => Needle(orrery).Target is { } t && Vector2.Distance(t.Position, post) < 10f, "It still followed a carried Vesper.");

        await pair.CleanReturnAsync();
    }

    /// <summary>A struck Clef leans to the nearest find in reach, not to one its user carries, and rests again.</summary>
    [TestCase("ComplexXenoArtifactItem", 6, false, true)]
    [TestCase("AnomalyPyroclastic", 6, false, true)]
    [TestCase("ComplexXenoArtifactItem", 30, false, false)]
    [TestCase("ComplexXenoArtifactItem", 1, true, false)]
    public async Task ClefLeansToAFind(string id, int distance, bool carried, bool heard)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid clef = default;

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 34, 3, gravity: true);
            var hands = em.System<SharedHandsSystem>();
            var user = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 1, 1));
            clef = em.SpawnAttachedTo(Clef, NumobTestKit.Tile(map, 1, 1));
            Assert.That(hands.TryPickupAnyHand(user, clef, checkActionBlocker: false), Is.True);
            var find = em.SpawnAttachedTo(id, NumobTestKit.Tile(map, 1 + distance, 1));
            if (carried)
                Assert.That(hands.TryPickupAnyHand(user, find, checkActionBlocker: false), Is.True);

            Assert.That(em.System<SharedInteractionSystem>().UseInHandInteraction(user, clef), Is.True);
            var target = em.GetComponent<WGBearingComponent>(clef).Target;
            Assert.That(target != null, Is.EqualTo(heard));
            if (target is { } place)
                Assert.That(Vector2.Distance(place.Position, em.System<SharedTransformSystem>().GetMapCoordinates(find).Position), Is.LessThan(1f));
            // Gone before it pulses or sets itself off.
            em.DeleteEntity(find);
        });

        await pair.RunSeconds(7f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGBearingComponent>(clef).Target, Is.Null, "The hum fades.");
            Assert.That(em.GetComponent<WGClefComponent>(clef).Fades, Is.Null, "It can be struck again.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Eden takes a specimen and nothing else, and what is inside doesn't rot.</summary>
    [Test]
    public async Task EdenKeepsASpecimenFresh()
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var slots = em.System<ItemSlotsSystem>();
            var rotting = em.System<SharedRottingSystem>();
            foreach (var specimen in new[] { "OrganHumanHeart", "FoodBanana", "BananaSeeds", "FoodMeat" })
            {
                var bell = em.SpawnAttachedTo(Eden, map.GridCoords);
                Assert.That(slots.TryGetSlot(bell, "specimen", out var slot), Is.True);
                Assert.That(slots.CanInsert(bell, em.SpawnAttachedTo("Crowbar", map.GridCoords), null, slot!), Is.False, "It took a crowbar.");
                var item = em.SpawnAttachedTo(specimen, map.GridCoords);
                var rots = em.TryGetComponent<PerishableComponent>(item, out var perishable);
                Assert.That(rots, Is.EqualTo(specimen == "FoodMeat"), $"Precondition: only the meat rots, not {specimen}.");
                if (rots)
                    Assert.That(rotting.IsRotProgressing(item, perishable), Is.True, "Precondition: it rots on the floor.");
                Assert.That(slots.TryInsert(bell, slot!, item, null), Is.True, $"It refused {specimen}.");
                Assert.That(rotting.IsRotProgressing(item, perishable), Is.False, "It rots inside the bell.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A First Snow parcel has room for one tiny present, and a storage of one slot can be opened.</summary>
    [Test]
    public async Task FirstSnowHoldsOneTinyPresent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid parcel = default;

        await pair.Server.WaitAssertion(() =>
        {
            var storage = em.System<SharedStorageSystem>();
            parcel = em.SpawnAttachedTo("WGAsfFirstSnow", map.GridCoords);
            Assert.That(storage.CanInsert(parcel, em.SpawnAttachedTo("Crowbar", map.GridCoords), out _), Is.False);
            Assert.That(storage.Insert(parcel, em.SpawnAttachedTo("Lighter", map.GridCoords), out _, playSound: false), Is.True);
            Assert.That(storage.CanInsert(parcel, em.SpawnAttachedTo("Lighter", map.GridCoords), out _), Is.False);
        });
        await pair.RunTicksSync(5);

        await pair.Client.WaitAssertion(() =>
        {
            var uid = pair.ToClientUid(parcel);
            var window = new StorageWindow();
            window.UpdateContainer((uid, pair.Client.EntMan.GetComponent<StorageComponent>(uid)));
            Assert.That(window.BuildItemPieces, Throws.Nothing);
            window.Orphan();
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The cards bring the gadgets of the job, and the Homeward pendant shelters as the lantern pendant does.</summary>
    [Test]
    public async Task CardsBringTheirGadgets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var prototypes = pair.Server.ProtoMan;
        var factory = pair.Server.EntMan.ComponentFactory;

        await pair.Server.WaitAssertion(() =>
        {
            foreach (var (card, gadget) in new[]
                     {
                         ("WGAsfWatchOfficer", Ephemeris), ("WGAsfSurveyor", Ephemeris), ("WGAsfFieldResearcher", Clef),
                         ("WGAsfFieldResearcher", "WGAsfCadence"), ("WGAsfMedic", "WGAsfCadence"), ("WGAsfHandler", "WGAsfCadence"),
                     })
            {
                var gear = prototypes.Index<StartingGearPrototype>(prototypes.Index<WGJobCardPrototype>(card).Gear!.Value.Id);
                Assert.That(gear.Storage.Values.SelectMany(items => items).Select(item => item.Id), Does.Contain(gadget), card);
            }

            float Shelter(string id)
            {
                Assert.That(prototypes.Index<EntityPrototype>(id).TryComp<WGLatticeCharmComponent>(out var charm, factory), Is.True);
                return charm!.Shelter;
            }

            Assert.That(Shelter("WGAsfHomewardPendant"), Is.EqualTo(Shelter("WGAsfLatticePendant")));
        });

        await pair.CleanReturnAsync();
    }
}
