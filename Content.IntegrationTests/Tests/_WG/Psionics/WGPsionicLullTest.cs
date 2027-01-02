using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Hush;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Mind;
using Content.Shared.StatusEffect;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Lull: nobody sleeps who hasn't said yes, a surgeon doesn't wake them, and being hurt or wanting to does.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicLullSystem))]
public sealed class WGPsionicLullTest
{
    [Test]
    public async Task LullTakesAYesAndOnlyASurgeonDoesntWakeThem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var ask = server.System<WGPsionicAskSystem>();
        var lull = server.System<WGPsionicLullSystem>();
        var damage = server.System<DamageableSystem>();
        EntityUid mob = default, friend = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, 1300f), map.MapId));
            friend = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(502f, 1300f), map.MapId));
            var minds = server.System<SharedMindSystem>();
            var session = server.PlayerMan.Sessions.First();
            var mind = minds.CreateMind(session.UserId, "Tester");
            minds.TransferTo(mind, friend, mind: mind.Comp);
            minds.SetUserId(mind, session.UserId, mind.Comp);
            server.PlayerMan.SetAttachedEntity(session, friend);

            var ent = psionics.MakePsion(mob, 1, "WGPsionicHush").Value;
            psionics.SetHolds(ent, 2);
            Assert.That(psionics.TryCast(ent, "WGPsionicLull", friend, null), "somebody with a player couldn't be asked.");
            Assert.That(entMan.HasComponent<SleepingComponent>(friend), Is.False, "they slept before they had answered.");
            Assert.That(ask.Answer(friend, true));
            Assert.That(entMan.HasComponent<SleepingComponent>(friend), "they said yes and stayed awake.");
            Assert.That(entMan.HasComponent<ForcedSleepingComponent>(friend), "it wasn't deep enough to operate on.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(1));

            // A step of surgery and what it does come in the same tick.
            var step = new SurgeryDoAfterEvent("WGSurgeryStopBleeding", "WGSurgeryStepSutureBleeding");
            Assert.That(server.System<SharedDoAfterSystem>()
                .TryStartDoAfter(new DoAfterArgs(entMan, mob, System.TimeSpan.Zero, step, friend, friend)));
            damage.TryChangeDamage(friend, WolfmedScenario.Spec("Slash", 12), true);
            Assert.That(entMan.HasComponent<SleepingComponent>(friend), "the surgeon woke them.");
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            // A long operation: the time runs out, and the next step still finds them under.
            var status = server.System<StatusEffectsSystem>();
            status.TrySetTime(friend, "ForcedSleep", System.TimeSpan.FromSeconds(5));
            var step = new SurgeryDoAfterEvent("WGSurgeryStopBleeding", "WGSurgeryStepSutureBleeding");
            Assert.That(server.System<SharedDoAfterSystem>()
                .TryStartDoAfter(new DoAfterArgs(entMan, mob, System.TimeSpan.Zero, step, friend, friend)));
            Assert.That(status.TryGetTime(friend, "ForcedSleep", out var left));
            Assert.That((left.Value.Item2 - server.Timing.CurTime).TotalSeconds, Is.GreaterThan(60), "they would have woken on the table.");

            damage.TryChangeDamage(friend, WolfmedScenario.Spec("Bloodloss", 12), true);
            Assert.That(entMan.HasComponent<SleepingComponent>(friend), "losing blood woke them.");
            damage.TryChangeDamage(friend, WolfmedScenario.Spec("Blunt", 1), true);
            Assert.That(entMan.HasComponent<SleepingComponent>(friend), "a knock woke them.");
        });

        // Whatever lands in the same tick as a step is the surgeon's doing.
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            damage.TryChangeDamage(friend, WolfmedScenario.Spec("Blunt", 12), true);
            Assert.That(entMan.HasComponent<SleepingComponent>(friend), Is.False, "they slept through being hurt.");
            Assert.That(entMan.HasComponent<ForcedSleepingComponent>(friend), Is.False);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicLulledComponent>(friend), Is.False);
            Assert.That(lull.Lull(friend, System.TimeSpan.FromMinutes(5)));
            entMan.EventBus.RaiseLocalEvent(friend, new WakeActionEvent { Performer = friend });
            Assert.That(entMan.HasComponent<SleepingComponent>(friend), Is.False, "they couldn't change their mind.");
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(lull.Lull(friend, System.TimeSpan.FromSeconds(1)));
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ForcedSleepingComponent>(friend), Is.False, "it held them under past its time.");
            Assert.That(entMan.HasComponent<SleepingComponent>(friend), "it woke them the moment it ended.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(friend);
        });

        await pair.CleanReturnAsync();
    }
}
