#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Construction;
using Content.Server._WG.RaceVox.NestKit;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.Cargo.Systems;
using Content.Shared._Mono.VendingMachine;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

#pragma warning disable RA0002 // reads whether machines run

namespace Content.IntegrationTests.Tests._WG.RaceVox;

/// <summary>A nest unpacks only in a small sealed room, runs only while its alarm hangs, and never earns money.</summary>
[TestFixture]
[TestOf(typeof(WGNestKitSystem))]
public sealed class NestKitTest
{
    private const string Kit = "WGNestKitFlatpack";

    [Test]
    public async Task ItRunsOnlyWhileItsAlarmHangs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.AirDeck(pair);
        EntityUid pack = default, wall = default, alarm = default;

        await server.WaitAssertion(() =>
        {
            wall = Room(entMan, map);
            pack = Unpack(entMan, map);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(pack), Is.True, "the kit didn't unpack in a sealed room");
            var canister = Find(entMan, "NitrogenCanister").Single();
            Assert.That(entMan.GetComponent<TransformComponent>(canister).Anchored, Is.True);
            Assert.That(Running(entMan), Is.False, "it changes the air with no alarm to say so");

            var user = VoxTestKit.Place(entMan, map, "MobHuman", 5, 1);
            var packed = Find(entMan, "WGNestAlarmPack").Single();
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, packed), Is.True);
            Assert.That(entMan.System<WGNestKitSystem>().TryHang((packed, entMan.GetComponent<WGNestAlarmPackComponent>(packed)), user, wall), Is.True);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            alarm = Find(entMan, "WGNestAirAlarm").Single();
            Assert.That(entMan.GetComponent<DeviceListComponent>(alarm).Devices, Has.Count.EqualTo(2), "it isn't linked to the vent and the scrubber");
            Assert.That(Running(entMan), Is.True);
            entMan.DeleteEntity(alarm);
            Assert.That(Running(entMan), Is.False, "the nest runs on without its alarm");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheAlarmTellsPeopleAboutTheAir()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.AirDeck(pair);

        await server.WaitAssertion(() =>
        {
            var nests = entMan.System<WGNestKitSystem>();
            var vent = VoxTestKit.Place(entMan, map, "WGNestVent", 2, 2);
            var alarm = VoxTestKit.Place(entMan, map, "WGNestAirAlarm", 3, 2);
            Entity<WGNestAlarmComponent> ent = (alarm, entMan.GetComponent<WGNestAlarmComponent>(alarm));
            Assert.That(nests.ReadAir(ent), Is.EqualTo("wg-nest-alarm-nothing"));

            entMan.System<Content.Server.DeviceNetwork.Systems.DeviceListSystem>().UpdateDeviceList(alarm, new[] { vent });
            Assert.That(nests.ReadAir(ent), Is.EqualTo("wg-nest-alarm-oxygen"));
            VoxTestKit.SetAir(entMan, map, 5f, 95f);
            Assert.That(nests.ReadAir(ent), Is.EqualTo("wg-nest-alarm-nobody"));
            VoxTestKit.SetAir(entMan, map, 0f, 100f);
            Assert.That(nests.ReadAir(ent), Is.EqualTo("wg-nest-alarm-vox-air"));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnOpenRoomIsRefused()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.AirDeck(pair);
        EntityUid pack = default;

        await server.WaitAssertion(() =>
        {
            entMan.DeleteEntity(Room(entMan, map));
            pack = Unpack(entMan, map);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(pack), Is.False, "it unpacked in a room with a hole in it");
            Assert.That(Find(entMan, "NitrogenCanister"), Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NothingInItEarnsMoney()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.AirDeck(pair);

        await server.WaitAssertion(() =>
        {
            var pricing = entMan.System<PricingSystem>();
            var price = pricing.GetEstimatedVendPrice(server.ResolveDependency<IPrototypeManager>().Index<EntityPrototype>(Kit));
            Assert.That(price, Is.EqualTo(15000));

            var bought = VoxTestKit.Place(entMan, map, Kit, 1, 1);
            entMan.AddComponent<VendingMachinePurchaseComponent>(bought).OriginalPurchasePrice = price;
            Assert.That(pricing.GetPrice(bought), Is.LessThan(price));
            Assert.That(entMan.System<WGFlatpackResaleSystem>().ResalePrice(bought), Is.LessThan(price));

            // Whole, and taken apart as far as it goes, with every sheet at its full worth.
            var parts = new Dictionary<string, int>
            {
                { "GasPort", 2 }, { "NitrogenCanister", 1 }, { "StorageCanister", 1 }, { "WGNestVent", 1 }, { "WGNestScrubber", 1 },
                { "WGNestAlarmPack", 1 }, { "WGNestAirAlarm", 1 }, { "AirAlarmElectronics", 1 }, { "SheetSteel10", 1 }, { "SheetPlasteel10", 1 },
                { "CableApcStack10", 1 },
            };
            var worth = 0.0;
            foreach (var (part, count) in parts)
            {
                worth += pricing.GetPrice(VoxTestKit.Place(entMan, map, part, 3, 3)) * count;
            }

            Assert.That(worth, Is.LessThan(price / 4), "the parts are worth too much of the kit's price");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Walls round a room of five tiles by three, from (1,1) to (5,3). Returns the wall beside (5,1).</summary>
    private static EntityUid Room(IEntityManager entMan, TestMapData map)
    {
        EntityUid beside = default;
        for (var x = 0; x <= 6; x++)
        {
            for (var y = 0; y <= 4; y++)
            {
                if (x is > 0 and < 6 && y is > 0 and < 4)
                    continue;

                var wall = VoxTestKit.Place(entMan, map, "WallSolid", x, y);
                if (x == 6 && y == 1)
                    beside = wall;
            }
        }

        return beside;
    }

    private static EntityUid Unpack(IEntityManager entMan, TestMapData map)
    {
        var pack = VoxTestKit.Place(entMan, map, Kit, 1, 1);
        var user = VoxTestKit.Place(entMan, map, "MobHuman", 3, 1);
        var wrench = VoxTestKit.Place(entMan, map, "Wrench", 3, 1);
        entMan.EventBus.RaiseLocalEvent(pack, new InteractUsingEvent(user, wrench, pack, new EntityCoordinates(map.Grid.Owner, 1.5f, 1.5f)));
        return pack;
    }

    private static bool Running(IEntityManager entMan)
    {
        var vent = entMan.GetComponent<GasVentPumpComponent>(Find(entMan, "WGNestVent").Single()).Enabled;
        var scrubber = entMan.GetComponent<GasVentScrubberComponent>(Find(entMan, "WGNestScrubber").Single()).Enabled;
        Assert.That(vent, Is.EqualTo(scrubber), "one of the two runs without the other");
        return vent;
    }

    private static List<EntityUid> Find(IEntityManager entMan, string prototype)
    {
        var found = new List<EntityUid>();
        var query = entMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == prototype)
                found.Add(uid);
        }

        return found;
    }
}
