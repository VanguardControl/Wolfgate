#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Mend;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Mend;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Harbour: nobody near its psion dies while it is held, and whoever is owed a death has it afterwards.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicHarbourSystem))]
public sealed class WGPsionicHarbourTest : WolfmedGameTest
{
    [Test]
    public async Task NobodyDiesNearItUntilItCloses()
    {
        var map = await CreateTestMap();
        Entity<WGPsionComponent> psion = default;
        EntityUid friend = default, enemy = default, stranger = default, machine = default, starved = default, hurting = default;

        await Server.WaitAssertion(() =>
        {
            var psionics = SEntMan.System<WGPsionicsSystem>();
            psion = psionics.MakePsion(Spawn(map, "MobHuman", 0f), 6, "WGPsionicMend")!.Value;
            psionics.SetHolds(psion, 6);
            friend = Spawn(map, "MobHuman", 2f);
            enemy = Spawn(map, "MobXeno", 4f);
            starved = Spawn(map, "MobHuman", 3f);
            machine = Spawn(map, "MobIPC", -2f);
            stranger = Spawn(map, "MobHuman", 12f);
            hurting = Spawn(map, "MobHuman", -4f);
            Assert.That(psionics.TryCast(psion, "WGPsionicHarbour", null, null));
            Assert.That(psion.Comp.Holds, Is.Zero);
            Assert.That(SEntMan.HasComponent<WGPsionicHarbourComponent>(psion));
            Assert.That(SEntMan.HasComponent<WGPsionicHarbouredComponent>(machine), Is.False, "a machine was taken in.");
            Assert.That(SEntMan.HasComponent<WGPsionicHarbouredComponent>(stranger), Is.False, "it reached twelve tiles.");
            Assert.That(SEntMan.HasComponent<WGPsionicHarbouredComponent>(psion), Is.False, "the psion shelters in their own Harbour.");

            var life = SEntMan.System<WolfmedLifeSystem>();
            foreach (var body in new[] { friend, stranger })
            {
                life.Kill(body);
            }

            SEntMan.System<DamageableSystem>().TryChangeDamage(enemy, WolfmedScenario.Spec("Blunt", 2000), true);
            life.SetOxygenation(starved, 0f);
            Assert.That(State(stranger), Is.EqualTo(MobState.Dead), "nothing dies at all.");
            Assert.That(State(friend), Is.Not.EqualTo(MobState.Dead), "somebody died in a Harbour.");
            Assert.That(State(enemy), Is.Not.EqualTo(MobState.Dead), "it took sides.");

            // Enough pain to drop anybody, and none of it felt.
            SEntMan.System<DamageableSystem>().TryChangeDamage(hurting, WolfmedScenario.Spec("Heat", 150), true);

            SEntMan.System<BodySystem>().GibBody(friend);
            Assert.That(SEntMan.EntityExists(friend) && !SEntMan.IsQueuedForDeletion(friend), "it was blown to pieces.");
        });

        // The brain's clock stands still too.
        var brain = 0f;
        await Server.WaitPost(() => brain = SEntMan.System<WolfmedLifeSystem>().GetBrainActivity(starved));
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPsionicHarbourComponent>(psion), "it closed by itself.");
            Assert.That(SEntMan.System<WolfmedLifeSystem>().GetBrainActivity(starved), Is.EqualTo(brain).Within(0.001f), "the brain went on dying.");
            var senses = SEntMan.System<WolfmedConsciousnessSystem>();
            Assert.That(SEntMan.System<PainSystem>().GetRawPain(hurting).Float(), Is.GreaterThan(30f), "there was nothing to hold off.");
            Assert.That(senses.GetUncappedPain(hurting), Is.Zero, "it still hurts in there.");
            Assert.That(senses.IsFainted(hurting), Is.False, "the pain put them down.");
            SEntMan.System<SharedTransformSystem>().SetCoordinates(psion, map.GridCoords.Offset(new Vector2(0f, 3f)));
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPsionicHarbourComponent>(psion), Is.False, "they walked off and it stayed open.");
            Assert.That(SEntMan.HasComponent<WGPsionicHarbouredComponent>(friend), Is.False);
            Assert.That(State(enemy), Is.EqualTo(MobState.Dead), "it was owed a death and never had it.");
            Assert.That(SEntMan.System<WolfmedConsciousnessSystem>().GetUncappedPain(hurting), Is.GreaterThan(30f), "the pain never came back.");
            Assert.That(State(starved), Is.Not.EqualTo(MobState.Dead), "it closed on somebody who had time left.");
            SEntMan.System<WolfmedLifeSystem>().Kill(friend);
            Assert.That(State(friend), Is.EqualTo(MobState.Dead), "they can't die any more.");
        });
    }

    [Test]
    public async Task ItLastsHalfAMinuteAndEndsWhenItsPsionIsHurt()
    {
        var map = await CreateTestMap();
        Entity<WGPsionComponent> first = default, second = default;
        EntityUid between = default;

        await Server.WaitAssertion(() =>
        {
            var psionics = SEntMan.System<WGPsionicsSystem>();
            first = psionics.MakePsion(Spawn(map, "MobHuman", -3f), 6, "WGPsionicMend")!.Value;
            second = psionics.MakePsion(Spawn(map, "MobHuman", 3f), 6, "WGPsionicMend")!.Value;
            between = Spawn(map, "MobHuman", 0f);
            foreach (var psion in new[] { first, second })
            {
                psionics.SetHolds(psion, 6);
                Assert.That(psionics.TryCast(psion, "WGPsionicHarbour", null, null));
            }

            Assert.That(SEntMan.GetComponent<WGPsionicHarbouredComponent>(between).Psions, Has.Count.EqualTo(2));
            SEntMan.System<DamageableSystem>().TryChangeDamage(first, WolfmedScenario.Spec("Blunt", 15), true);
            Assert.That(SEntMan.HasComponent<WGPsionicHarbourComponent>(first), Is.False, "being hurt didn't close it.");
            Assert.That(SEntMan.GetComponent<WGPsionicHarbouredComponent>(between).Psions, Has.Count.EqualTo(1), "the other Harbour went with it.");
        });

        await RunSeconds(31);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPsionicHarbourComponent>(second), Is.False, "it lasted more than thirty seconds.");
            Assert.That(SEntMan.HasComponent<WGPsionicHarbouredComponent>(between), Is.False);
        });
    }

    private EntityUid Spawn(TestMapData map, string prototype, float x) =>
        SEntMan.SpawnAttachedTo(prototype, map.GridCoords.Offset(new Vector2(x, 0f)));

    private MobState State(EntityUid body) => SEntMan.GetComponent<Content.Shared.Mobs.Components.MobStateComponent>(body).CurrentState;
}
