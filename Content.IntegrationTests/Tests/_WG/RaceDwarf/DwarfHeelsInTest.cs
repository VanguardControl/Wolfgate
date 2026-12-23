#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceDwarf;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.RaceDwarf;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Repairable;
using Content.Shared.Stunnable;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameObjects;
using static Content.IntegrationTests.Tests._WG.RaceDwarf.DwarfTestFloor;

namespace Content.IntegrationTests.Tests._WG.RaceDwarf;

/// <summary>One job is seen through hits and shoves. A stun ends it, giving up costs a wait, and a door is no such job.</summary>
[TestFixture]
[TestOf(typeof(WGHeelsInSystem))]
public sealed class DwarfHeelsInTest : WolfmedGameTest
{
    private EntityUid _dwarf;
    private EntityUid _wall;
    private EntityUid _wrench;

    private WGHeelsInSystem Heels => SEntMan.System<WGHeelsInSystem>();
    private SharedDoAfterSystem DoAfters => SEntMan.System<SharedDoAfterSystem>();
    private bool Rooted => SEntMan.HasComponent<WGRootedComponent>(_dwarf);

    [Test]
    public async Task HitsAndShovesDontBreakTheJob()
    {
        await SetUpJob();
        await Server.WaitAssertion(() => Heels.Toggle(Ent()));
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Rooted, Is.False, "it was rooted before there was a job.");
            Assert.That(StartRepair(_wall), Is.True);
        });
        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Rooted, Is.True);
            Assert.That(Ent().Comp.NextUse, Is.GreaterThan(SGameTiming.CurTime + TimeSpan.FromSeconds(110)));
            Hurt();
            var shove = new DisarmedEvent(_dwarf, _wall, 0.1f);
            SEntMan.EventBus.RaiseLocalEvent(_dwarf, ref shove);
            Assert.That(shove.Handled, Is.True);
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(_dwarf, _wrench), Is.True, "the shove took the tool away.");
            Assert.That(Running(), Is.EqualTo(1), "the hit broke the job.");
        });
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.Zero);
            Assert.That(Rooted, Is.False, "it stayed rooted after the job.");
            Heels.Toggle(Ent());
            Assert.That(SEntMan.HasComponent<WGHeelsInActiveComponent>(_dwarf), Is.False, "there was no wait.");

            // Without its heels in, a hit breaks the job as it always did.
            Assert.That(StartRepair(_wall), Is.True);
            Hurt();
            Assert.That(Running(), Is.Zero);
        });
    }

    [Test]
    public async Task AStunEndsIt()
    {
        await SetUpJob();
        await DigIn();
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedStunSystem>().TryParalyze(_dwarf, TimeSpan.FromSeconds(2), true), Is.True));
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.Zero, "a stunned dwarf kept working.");
            Assert.That(Rooted, Is.False);
            Assert.That(Ent().Comp.NextUse, Is.GreaterThan(SGameTiming.CurTime), "being stopped gave the use back.");
        });
    }

    [Test]
    public async Task GivingUpCosts()
    {
        await SetUpJob();
        await DigIn();
        await Server.WaitAssertion(() =>
        {
            Heels.Toggle(Ent());
            Assert.That(Running(), Is.Zero, "giving up didn't stop the job.");
            Assert.That(Rooted, Is.False);
            Assert.That((Ent().Comp.NoJobsUntil - SGameTiming.CurTime).TotalSeconds, Is.EqualTo(20).Within(0.1));
            Assert.That(StartRepair(_wall), Is.True);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Running(), Is.Zero, "it went straight on to another job.");
            Ent().Comp.NoJobsUntil = SGameTiming.CurTime;
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(StartRepair(_wall), Is.True));
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(Running(), Is.EqualTo(1)));
    }
    [Test]
    public async Task DoorsPeopleAndGunsAreNoJob()
    {
        var map = await SetUpJob();
        await Server.WaitAssertion(() =>
        {
            var jobs = SEntMan.System<WGHeelsInJobsSystem>();
            Assert.That(jobs.IsJob(Repair(_wall)), Is.True);
            Assert.That(jobs.IsJob(Repair(SEntMan.SpawnAtPosition("Airlock", At(map, -2)))), Is.False);
            Assert.That(jobs.IsJob(Repair(SEntMan.SpawnAtPosition("MobHuman", At(map, 0, 1)))), Is.False);
            Assert.That(jobs.IsJob(Repair(SEntMan.SpawnAtPosition("WeaponPistolMk58", At(map, 0, -1)))), Is.False);
            var other = new DoAfterArgs(SEntMan, _dwarf, 5f, new CableCuttingFinishedEvent(), _dwarf, _wall);
            Assert.That(jobs.IsJob(other), Is.False, "a kind of job nobody listed counted.");
        });
    }

    private async Task DigIn()
    {
        await Server.WaitAssertion(() =>
        {
            Heels.Toggle(Ent());
            Assert.That(StartRepair(_wall), Is.True);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(Rooted, Is.True));
    }

    private async Task<TestMapData> SetUpJob()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -3, 3);
            _dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0));
            _wall = SEntMan.SpawnAtPosition("WallSolid", At(map, 1));
            _wrench = SEntMan.SpawnAtPosition("Wrench", At(map, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(_dwarf, _wrench), Is.True);
        });
        await RunTicksSync(2);
        return map;
    }

    private DoAfterArgs Repair(EntityUid target)
    {
        return new DoAfterArgs(SEntMan, _dwarf, 5f, new RepairFinishedEvent(), target, target, _wrench)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
        };
    }

    private bool StartRepair(EntityUid target)
    {
        return DoAfters.TryStartDoAfter(Repair(target));
    }

    private int Running()
    {
        return SEntMan.GetComponent<DoAfterComponent>(_dwarf).DoAfters.Values.Count(job => !job.Cancelled && !job.Completed);
    }

    private void Hurt()
    {
        var blunt = new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>("Blunt"), 15);
        SEntMan.System<DamageableSystem>().TryChangeDamage(_dwarf, blunt, true, targetPart: TargetBodyPart.LeftArm);
    }

    private Entity<WGHeelsInComponent> Ent()
    {
        return (_dwarf, SEntMan.GetComponent<WGHeelsInComponent>(_dwarf));
    }
}
