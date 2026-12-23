#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.RaceChitinid.Moult;
using Content.Server.Abilities.Chitinid;
using Content.Server.Cargo.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceChitinid;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using static Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios.WolfmedScenario;

namespace Content.IntegrationTests.Tests._WG.RaceChitinid;

/// <summary>A moult mends the surface only, leaves the body soft for ten minutes, and leaves a shell nobody can take for a person.</summary>
[TestFixture]
[TestOf(typeof(WGMoultSystem))]
public sealed class MoultTest : ChitinidTestBase
{
    private WGMoultSystem Moults => SEntMan.System<WGMoultSystem>();
    private WoundSystem Wounds => SEntMan.System<WoundSystem>();

    [Test]
    public async Task MendsBruisesAndCutsOnly()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 2);
            var ant = Place(Chitinid, map, 0);
            var parts = SEntMan.System<SharedBodySystem>().GetBodyChildren(ant).ToList();
            var torso = parts.First(part => part.Component.PartType == BodyPartType.Torso).Id;
            var arm = parts.First(part => part.Component.PartType == BodyPartType.Arm).Id;
            var leg = parts.First(part => part.Component.PartType == BodyPartType.Leg).Id;

            // Too shallow to bleed.
            var bruise = Wounds.CreateOrMergeWound(torso, "BluntWound", 5)!.Value;
            var cut = Wounds.CreateOrMergeWound(arm, "SlashWound", 5)!.Value;
            var fracture = Wounds.CreateOrMergeWound(arm, "BoneFractureWound", 25)!.Value;
            var burn = Wounds.CreateOrMergeWound(torso, "BurnWound", 6)!.Value;
            var bleeder = Wounds.CreateOrMergeWound(leg, "SlashWound", 20)!.Value;
            Assert.That(SEntMan.GetComponent<WoundBleedingComponent>(bleeder).CurrentRate, Is.GreaterThan(0f), "Precondition: it doesn't bleed.");

            Moults.Moult(Ent(ant));
            Assert.Multiple(() =>
            {
                Assert.That(Severity(bruise), Is.Zero, "the bruise stayed.");
                Assert.That(Severity(cut), Is.Zero, "the cut stayed.");
                Assert.That(Severity(fracture), Is.EqualTo(25f).Within(0.01f), "it set a bone.");
                Assert.That(Severity(burn), Is.EqualTo(6f).Within(0.01f), "it healed a burn.");
                Assert.That(Severity(bleeder), Is.EqualTo(20f).Within(0.01f), "it closed a wound that bleeds.");
            });
        });
    }

    [Test]
    public async Task MendsNoMoreThanTwentyFive()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 2);
            var ant = Place(Chitinid, map, 0);
            // Seven on each of the ten parts, too little on any of them to bleed.
            foreach (var (part, _) in SEntMan.System<SharedBodySystem>().GetBodyChildren(ant).ToList())
            {
                Wounds.CreateOrMergeWound(part, "BluntWound", 7);
            }

            var before = Bruises(ant);
            Assert.That(before, Is.GreaterThan(40f), "Precondition: too few bruises.");
            Moults.Moult(Ent(ant));
            Assert.That(before - Bruises(ant), Is.EqualTo(25f).Within(0.01f));
        });
    }

    [Test]
    public async Task SoftUntilItHardens()
    {
        var map = await CreateTestMap();
        EntityUid ant = default;
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 2);
            ant = Place(Chitinid, map, 0);
            var damageable = SEntMan.GetComponent<DamageableComponent>(ant);
            var shell = damageable.DamageModifierSetId;
            Assert.That(Blow(ant), Is.EqualTo(9f).Within(0.02f));

            SEntMan.System<HungerSystem>().SetHunger(ant, 150f);
            Moults.Moult(Ent(ant));
            var hunger = SEntMan.System<HungerSystem>().GetHunger(SEntMan.GetComponent<HungerComponent>(ant));
            Assert.Multiple(() =>
            {
                Assert.That(Blow(ant), Is.EqualTo(11.5f).Within(0.02f), "the soft shell still protects.");
                Assert.That(damageable.DamageModifierSetId, Is.EqualTo(shell), "the damage set was swapped, and could be lost.");
                Assert.That(SEntMan.HasComponent<BlockInjectionComponent>(ant), Is.True, "the block was taken off, and could be lost.");
                Assert.That(hunger, Is.EqualTo(75f).Within(1f));
                Assert.That(Moults.TryStart(Ent(ant)), Is.False, "it moulted twice in a row.");
            });

            var soft = SEntMan.GetComponent<WGSoftShellComponent>(ant);
            Assert.That((soft.EndsAt - SGameTiming.CurTime).TotalMinutes, Is.EqualTo(10).Within(0.1));
            soft.EndsAt = SGameTiming.CurTime;
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGSoftShellComponent>(ant), Is.False, "the shell never hardened.");
            Assert.That(Blow(ant), Is.EqualTo(9f).Within(0.02f), "the shell came back different.");
        });
    }

    [Test]
    public async Task WaitsUntilUnhurtAndFed()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 6);
            var ant = Ent(Place(Chitinid, map, 0));
            var hunger = SEntMan.System<HungerSystem>();
            hunger.SetHunger(ant, 60f);
            Assert.That(Moults.TryStart(ant), Is.False, "it moulted on an empty stomach.");

            hunger.SetHunger(ant, 150f);
            Hurt(ant, "Heat", 3);
            Assert.That(Moults.TryStart(ant), Is.False, "it moulted right after being hurt.");

            ant.Comp.CalmAt = TimeSpan.Zero;
            Assert.That(Moults.TryStart(ant), Is.True);
            Assert.That(SEntMan.EntityQuery<WGEmptyShellComponent>(), Is.Empty, "it was out at once.");
        });
    }

    [Test]
    public async Task ShellIsAThing()
    {
        var map = await CreateTestMap();
        EntityUid ant = default, shell = default;
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 4);
            ant = Place(Chitinid, map, 0);
            Moults.Moult(Ent(ant));
            shell = Shell();
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<MobStateComponent>(shell), Is.False);
                Assert.That(SEntMan.HasComponent<MindContainerComponent>(shell), Is.False);
                Assert.That(SEntMan.HasComponent<HumanoidAppearanceComponent>(shell), Is.False);
                Assert.That(SEntMan.HasComponent<NpcFactionMemberComponent>(shell), Is.False);
                Assert.That(SEntMan.HasComponent<InventoryComponent>(shell), Is.False);
                Assert.That(SEntMan.HasComponent<ItemComponent>(shell), Is.False);
                Assert.That(SEntMan.System<PricingSystem>().GetPrice(shell), Is.Zero);
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(shell).EntityName, Does.Contain("empty"));
            });
        });
        await RunSeconds(1);

        // The one who climbed out still stands in it. Someone else's hand breaks it.
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(shell), Is.True, "it broke under the one who left it.");
            var other = Place("MobHuman", map, 1);
            SEntMan.EventBus.RaiseLocalEvent(shell, new InteractHandEvent(other, shell), true);
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(shell), Is.False, "it survived a touch."));
    }

    [Test]
    public async Task ShellBreaksAtAnyBlow()
    {
        var map = await CreateTestMap();
        EntityUid shell = default;
        await Server.WaitAssertion(() =>
        {
            LayDeck(map, 2);
            shell = Place("WGEmptyChitinidShell", map, 0);
            Hurt(shell, "Blunt", 2);
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(shell), Is.False, "it took a blow."));
    }

    /// <summary>What is left of ten points of Blunt once the body's own modifiers are done with it.</summary>
    private float Blow(EntityUid body)
    {
        var set = SProtoMan.Index(SEntMan.GetComponent<DamageableComponent>(body).DamageModifierSetId!.Value);
        var ev = new DamageModifyEvent(DamageSpecifier.ApplyModifierSet(Spec("Blunt", 10), set));
        SEntMan.EventBus.RaiseLocalEvent(body, ev);
        return ev.Damage.DamageDict["Blunt"].Float();
    }

    private float Bruises(EntityUid body)
    {
        var total = FixedPoint2.Zero;
        foreach (var (part, _) in SEntMan.System<SharedBodySystem>().GetBodyChildren(body))
        {
            foreach (var wound in Wounds.GetWounds(part))
            {
                if (wound.Comp.Prototype == "BluntWound")
                    total += wound.Comp.Severity;
            }
        }

        return total.Float();
    }

    private float Severity(EntityUid wound)
    {
        return SEntMan.TryGetComponent<WoundComponent>(wound, out var comp) ? comp.Severity.Float() : 0f;
    }

    private EntityUid Shell()
    {
        var shells = SEntMan.EntityQueryEnumerator<WGEmptyShellComponent>();
        Assert.That(shells.MoveNext(out var uid, out _), Is.True, "no shell was left.");
        return uid;
    }

    private Entity<WGMoultComponent> Ent(EntityUid uid)
    {
        return (uid, SEntMan.GetComponent<WGMoultComponent>(uid));
    }
}
