#nullable enable
using System.Numerics;
using Content.Server._WG.Contracts;
using Content.Server._WG.Drydock;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>
/// Repair credit goes on one card per ship, is found by the drydock like a voucher, and doesn't stand in the way of a
/// voucher for a whole repair.
/// </summary>
[TestFixture]
[TestOf(typeof(WGDrydockSystem))]
public sealed class RepairCreditTest
{
    [Test]
    public async Task CreditAddsUpOnOneCard()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var drydock = em.System<WGDrydockSystem>();
            var ship = map.Grid.Owner;
            var other = em.System<SharedMapSystem>().CreateGridEntity(map.MapId).Owner;
            var mob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship, new Vector2(0.5f, 0.5f)));

            var card = drydock.GiveCredit(mob, ship, 60000);
            Assert.That(drydock.FindRepairVoucher(mob, ship), Is.EqualTo(card), "The drydock should find a held credit card.");
            Assert.That(drydock.FindRepairVoucher(mob, other), Is.Null, "Credit is good for one ship only.");
            Assert.That(drydock.HasVoucher(ship), Is.False, "Credit must not cost the ship a voucher for a whole repair.");

            Assert.That(drydock.GiveCredit(mob, ship, 15000), Is.EqualTo(card), "More credit goes on the same card.");
            Assert.That(em.GetComponent<WGDrydockRepairVoucherComponent>(card).Value, Is.EqualTo(75000));
            Assert.That(drydock.GiveCredit(mob, other, 1000), Is.Not.EqualTo(card), "Another ship's credit gets its own card.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A stripped part sells for at most half of what rebuilding it is charged at, so credit has to stay under twice the cash.</summary>
    [Test]
    public void CreditNeverBeatsCash()
    {
        Assert.That(WGContractSystem.RepairRate, Is.GreaterThan(1f).And.LessThan(2f));
    }
}
