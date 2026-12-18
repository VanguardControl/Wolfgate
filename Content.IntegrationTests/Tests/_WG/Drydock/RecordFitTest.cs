#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.ShipRepair;
using Content.Server._WG.Drydock;
using Content.Server.Shuttles.Components;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.Drydock;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>
/// A drydock records a ship's current fit for a price: added parts are rebuilt once, and a damaged ship is refused
/// (report 2202).
/// </summary>
[TestFixture]
[TestOf(typeof(WGDrydockSystem))]
public sealed class RecordFitTest
{
    private const string Added = "Thruster";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly Vector2i WallTile = new(1, 1);
    private static readonly Vector2i AddedTile = new(3, 3);

    [Test]
    public async Task AddedPartIsRecordedPaidForAndRebuiltOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid ship = map.Grid;
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            SetUpShip(pair, ship);
            var payer = DrydockTest.CreatePayer(pair, map.MapId);
            var (console, comp) = SpawnConsole(pair, map.MapId);
            var part = DrydockTest.SpawnAnchored(pair, ship, Added, AddedTile);
            var before = Balance(em, payer);
            var price = drydock.RepairFee(ship, comp) + drydock.CoverPrice(comp, server.ProtoMan.Index<EntityPrototype>(Added))!.Value;

            Assert.That(drydock.TryRecordFit(console, comp, ship, payer), Is.False, "The first press only quotes.");
            Assert.That(Balance(em, payer), Is.EqualTo(before), "A quote charged the player.");
            Assert.That(drydock.TryRecordFit(console, comp, ship, payer), Is.True, "The second press should record the fit.");
            Assert.That(before - Balance(em, payer), Is.EqualTo(price), "The charge is the fee and the part's cover price.");

            em.DeleteEntity(part);
            var rebuild = Missing(drydock, ship, comp);
            Assert.That(rebuild.Select(i => i.Prototype!.Value.Id), Is.EqualTo(new[] { Added }), "The added part should be on the record.");
            drydock.ApplyItem(ship, rebuild[0]);

            var rebuilt = EntityUid.Invalid;
            var thrusters = em.EntityQueryEnumerator<ThrusterComponent, TransformComponent>();
            while (thrusters.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == ship)
                    rebuilt = uid;
            }

            Assert.That(rebuilt, Is.Not.EqualTo(EntityUid.Invalid), "The part was not rebuilt.");
            em.DeleteEntity(rebuilt);
            Assert.That(Missing(drydock, ship, comp), Is.Empty, "One payment covered a second rebuild.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A stock part lost and rebuilt by hand keeps the cover the ship was sold with, and isn't charged for.</summary>
    [Test]
    public async Task HandRebuiltStockPartKeepsItsCover()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid ship = map.Grid;
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var wall = SetUpShip(pair, ship);
            var payer = DrydockTest.CreatePayer(pair, map.MapId);
            var (console, comp) = SpawnConsole(pair, map.MapId);

            em.DeleteEntity(wall);
            DrydockTest.SpawnAnchored(pair, ship, "WallSolid", WallTile);
            DrydockTest.SpawnAnchored(pair, ship, Added, AddedTile);
            var before = Balance(em, payer);
            var price = drydock.RepairFee(ship, comp) + drydock.CoverPrice(comp, server.ProtoMan.Index<EntityPrototype>(Added))!.Value;

            drydock.TryRecordFit(console, comp, ship, payer);
            Assert.That(drydock.TryRecordFit(console, comp, ship, payer), Is.True, "The second press should record the fit.");
            Assert.That(before - Balance(em, payer), Is.EqualTo(price), "The rebuilt wall was charged for.");

            var data = em.GetComponent<ShipRepairDataComponent>(ship);
            var walls = data.Chunks.Values.SelectMany(c => c.Entities.Values)
                .Where(e => data.EntityPalette[e.ProtoIndex].Id == "WallSolid").ToArray();
            Assert.That(walls, Has.Length.EqualTo(1));
            Assert.That(walls[0].WgOnce, Is.False, "The rebuilt wall is down to one more rebuild.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DamagedShipAndUnpriceablePartsAreRefused()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid ship = map.Grid;
        var drydock = server.System<WGDrydockSystem>();

        await server.WaitAssertion(() =>
        {
            var wall = SetUpShip(pair, ship);
            var payer = DrydockTest.CreatePayer(pair, map.MapId);
            var (console, comp) = SpawnConsole(pair, map.MapId);
            DrydockTest.SpawnAnchored(pair, ship, Added, AddedTile);
            var before = Balance(em, payer);

            var damage = new DamageSpecifier(server.ProtoMan.Index(Blunt), 20);
            server.System<DamageableSystem>().TryChangeDamage(wall, damage, ignoreResistances: true);
            for (var press = 0; press < 2; press++)
                Assert.That(drydock.TryRecordFit(console, comp, ship, payer), Is.False, "A damaged ship was recorded.");

            Assert.That(Balance(em, payer), Is.EqualTo(before), "A refusal charged the player.");
            Assert.Multiple(() =>
            {
                Assert.That(drydock.CoverPrice(comp, server.ProtoMan.Index<EntityPrototype>("VendingMachineCola")), Is.Null, "A vending machine comes back stocked.");
                Assert.That(drydock.CoverPrice(comp, server.ProtoMan.Index<EntityPrototype>("NuclearReactorNormal")), Is.Null, "A reactor has no price to cover it by.");
                Assert.That(drydock.CoverPrice(comp, server.ProtoMan.Index<EntityPrototype>("MachineOreMagnet")), Is.GreaterThan(10000), "An ore magnet is worth its flatpack.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Lays a floor with one wall and records it as the ship was bought; the wall.</summary>
    private static EntityUid SetUpShip(TestPair pair, EntityUid ship)
    {
        DrydockTest.SetFloor(pair, ship, 5);
        var wall = DrydockTest.SpawnAnchored(pair, ship, "WallSolid", WallTile);
        pair.Server.System<ShipRepairSystem>().GenerateRepairData(ship);
        return wall;
    }

    private static (EntityUid Console, WGDrydockConsoleComponent Comp) SpawnConsole(TestPair pair, MapId map)
    {
        var em = pair.Server.EntMan;
        var console = em.SpawnEntity("WGComputerDrydock", new MapCoordinates(new Vector2(40f, 0f), map));
        return (console, em.GetComponent<WGDrydockConsoleComponent>(console));
    }

    private static int Balance(IEntityManager em, EntityUid payer)
    {
        return em.GetComponent<BankAccountComponent>(payer).Balance;
    }

    private static WGDrydockWorkItem[] Missing(WGDrydockSystem drydock, EntityUid ship, WGDrydockConsoleComponent comp)
    {
        return drydock.BuildRepairItems(ship, comp).Where(i => i.Kind == WGDrydockWorkKind.Entity).ToArray();
    }
}
