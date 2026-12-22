using System;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._NF.Bank;
using Content.Server._WG.Drydock;
using Content.Server._WG.Proteans;
using Content.Server.Objectives.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Mind;
using Content.Shared.Objectives.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>A Protean never dies, so whatever wants it dead counts it killed once it collapses into its seed.</summary>
[TestFixture]
[TestOf(typeof(WGProteanSystem))]
public sealed class ProteanKilledTest
{
    private const string Protean = "MobWGProtean";

    /// <summary>A kill objective that needs its target dead, not just left behind by evac.</summary>
    private const string KillObjective = "KillRandomHeadObjective";

    private const int Reward = 15000;
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    /// <summary>A standing Protean is alive for a kill objective; a collapsed one is dead and completes it.</summary>
    [Test]
    public async Task CollapsedProteanCountsAsDead()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var minds = entities.System<SharedMindSystem>();
        var objectives = entities.System<SharedObjectivesSystem>();
        EntityUid mob = default, mind = default, objective = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnEntity(Protean, map.GridCoords);
            mind = minds.CreateMind(null, "Protean");
            minds.TransferTo(mind, mob);
            objective = entities.SpawnEntity(KillObjective, MapCoordinates.Nullspace);
            entities.System<TargetObjectiveSystem>().SetTarget(objective, mind);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var mindComp = entities.GetComponent<MindComponent>(mind);
            Assert.Multiple(() =>
            {
                Assert.That(minds.IsCharacterDeadIc(mindComp), Is.False, "a standing Protean should not count as dead");
                Assert.That(objectives.GetProgress(objective), Is.Zero, "killing a standing Protean is not done");
            });

            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob), "the Protean should collapse");
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob), "it should be dormant in its seed");
                Assert.That(minds.IsCharacterDeadIc(mindComp), "a collapsed Protean should count as dead");
                Assert.That(objectives.GetProgress(objective), Is.EqualTo(1f), "collapsing the target completes the kill");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A Protean shipbreaker beaten into its seed pays its warrant to the player who did it only once it has stayed
    /// down long enough. One that stands up first stays wanted, and the claim on it holds for the next collapse.
    /// </summary>
    [Test]
    public async Task StayingDownPaysShipbreakerWarrant()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var bank = server.System<BankSystem>();
        EntityUid hunter = default, breaker = default;
        var before = 0;

        await server.WaitAssertion(() =>
        {
            hunter = DrydockTest.CreatePayer(pair, map.MapId);
            breaker = entities.SpawnEntity(Protean, new MapCoordinates(2, 0, map.MapId));
            server.System<WGShipbreakerWarrantSystem>().Issue(breaker, "Alpha", Reward, "first", "office");
            Assert.That(bank.TryGetBalance(hunter, out before), "the hunter should have an account");

            var damage = new DamageSpecifier(server.ProtoMan.Index(Blunt), 100);
            server.System<DamageableSystem>().TryChangeDamage(breaker, damage, true, origin: hunter);
        });
        await pair.RunTicksSync(5);

        var collapse = entities.System<WGProteanCollapseSystem>();
        await server.WaitAssertion(() =>
        {
            AssertUnpaid("just after it collapsed");
            entities.GetComponent<WGShipbreakerWarrantComponent>(breaker).ProteanDownTime = TimeSpan.FromSeconds(3);
            Assert.That(collapse.Reform((breaker, entities.GetComponent<WGProteanDormantComponent>(breaker))), "it should stand up");
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            AssertUnpaid("after it stood up");
            Assert.That(collapse.TryCollapse(breaker), "it should collapse again, at nobody's hand");
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() => AssertUnpaid("before it has stayed down long enough"));
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(bank.TryGetBalance(hunter, out var after), "the hunter should still have an account");
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(breaker), "the breaker should still be down");
                Assert.That(after - before, Is.EqualTo(Reward), "the hunter should be paid the warrant");
                Assert.That(entities.HasComponent<WGShipbreakerWarrantComponent>(breaker), Is.False, "a paid warrant should be gone");
            });
        });

        await pair.CleanReturnAsync();

        void AssertUnpaid(string when)
        {
            Assert.That(bank.TryGetBalance(hunter, out var now), "the hunter should still have an account");
            Assert.Multiple(() =>
            {
                Assert.That(now, Is.EqualTo(before), $"nothing should be paid {when}");
                Assert.That(entities.HasComponent<WGShipbreakerWarrantComponent>(breaker), $"the warrant should stand {when}");
            });
        }
    }
}
