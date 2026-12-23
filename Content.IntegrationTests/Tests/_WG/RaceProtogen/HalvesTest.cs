#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._Mono.Cleanup;
using Content.Server._Shitmed.Medical.Surgery;
using Content.Server._WG.Augments;
using Content.Server._WG.RaceProtogen.Halves;
using Content.Server.Cargo.Systems;
using Content.Server.Emp;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Standing;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceProtogen;

/// <summary>A Protogen's limbs are machines that need a mechanic, hurt as flesh does and short out in an EMP.</summary>
[TestFixture]
[TestOf(typeof(WGProtogenLimbSystem))]
public sealed class HalvesTest : WolfmedGameTest
{
    private static readonly HashSet<TreatmentCapability> Medicine = new() { TreatmentCapability.Biological };
    private static readonly HashSet<TreatmentCapability> Welder = new() { TreatmentCapability.Mechanical };
    private static readonly HashSet<TreatmentCapability> Cable = new() { TreatmentCapability.Electrical };

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task LimbsAreMachinesAndTheRestIsFlesh()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            var healing = SEntMan.System<WoundHealingSystem>();
            var pain = SEntMan.System<PainSystem>();
            var traits = SEntMan.System<WolfmedWoundTraitSystem>();
            Assert.Multiple(() =>
            {
                foreach (var (part, comp) in SEntMan.System<SharedBodySystem>().GetBodyChildren(body))
                {
                    var flesh = comp.PartType is BodyPartType.Head or BodyPartType.Torso;
                    var name = comp.PartType.ToString();
                    Assert.That(traits.IsMechanical(part), Is.EqualTo(!flesh), name);
                    Assert.That(healing.IsCompatiblePart(body, part, null, Medicine), Is.EqualTo(flesh), $"medicine on the {name}");
                    Assert.That(healing.IsCompatiblePart(body, part, null, Welder), Is.EqualTo(!flesh), $"a welder on the {name}");
                    Assert.That(healing.IsCompatiblePart(body, part, null, Cable), Is.EqualTo(!flesh), $"cable on the {name}");
                    Assert.That(SEntMan.HasComponent<CyberneticsComponent>(part), Is.EqualTo(!flesh), name);
                    Assert.That(pain.CanFeelPain(part), Is.True, $"the {name} feels nothing.");
                    if (!flesh)
                        Assert.That(SEntMan.System<PricingSystem>().GetPrice(part), Is.LessThan(5), $"a {name} is worth money.");
                }
            });
        });
    }

    /// <summary>The pain that stays after a hit is no less than a Human's in the same limb.</summary>
    [TestCase("Blunt", 12)]
    [TestCase("Blunt", 24)]
    [TestCase("Slash", 12)]
    [TestCase("Slash", 20)]
    [TestCase("Piercing", 12)]
    [TestCase("Heat", 12)]
    [TestCase("Heat", 30)]
    public async Task HurtsNoLessThanFlesh(string type, int amount)
    {
        var map = await CreateTestMap();
        EntityUid machine = default, flesh = default;

        await Server.WaitAssertion(() =>
        {
            machine = Hurt(map, "MobProtogen", type, amount);
            flesh = Hurt(map, "MobHuman", type, amount);
        });
        await Pair.RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            var feels = SEntMan.GetComponent<PainComponent>(machine).WoundPain.Float();
            Assert.That(feels, Is.GreaterThan(0f));
            Assert.That(feels, Is.GreaterThanOrEqualTo(SEntMan.GetComponent<PainComponent>(flesh).WoundPain.Float() - 0.2f));
        });
    }

    [Test]
    public async Task AnEmpTreatsItLikeAnyoneWithCyberneticLimbs()
    {
        var map = await CreateTestMap();
        EntityUid protogen = default, cyborg = default, held = default;

        await Server.WaitAssertion(() =>
        {
            protogen = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            cyborg = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var limbs = new Dictionary<WGAugmentPlace, WGAugmentChoice>
            {
                [WGAugmentSlot.LeftArm] = new("WGAugmentCyberLeftArm", null),
                [WGAugmentSlot.RightArm] = new("WGAugmentCyberRightArm", null),
                [WGAugmentSlot.LeftLeg] = new("WGAugmentCyberLeftLeg", null),
                [WGAugmentSlot.RightLeg] = new("WGAugmentCyberRightLeg", null),
            };
            SEntMan.System<SharedHumanoidAppearanceSystem>()
                .LoadProfile(cyborg, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithAugments(limbs));
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Machines(cyborg), Is.EqualTo(Machines(protogen)), "the two have different limbs to begin with.");
            held = SEntMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(protogen, held), Is.True);
            SEntMan.System<EmpSystem>().EmpPulse(map.GridCoords, 1f, 100f, TimeSpan.FromSeconds(3));
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(protogen, held), Is.False, "it kept hold of its things.");
            Assert.That(Fares(protogen), Is.EqualTo(Fares(cyborg)), "during the pulse.");
        });

        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Fares(protogen), Is.EqualTo(Fares(cyborg)), "after the pulse.");
            foreach (var leg in SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(protogen, BodyPartType.Leg))
            {
                Assert.That(leg.Component.Enabled, Is.True, "a leg is still switched off.");
                Assert.That(SEntMan.GetComponent<BodyPartFunctionalityComponent>(leg.Id).State,
                    Is.Not.EqualTo(BodyPartFunctionalityState.Disabled), "a leg still counts as lost.");
            }

            Assert.That(SEntMan.GetComponent<WolfmedConsciousnessComponent>(protogen).Cause, Is.Not.EqualTo(WolfmedCause.Legs),
                "its legs don't carry it.");
        });
    }

    /// <summary>How many of its parts are cyberware.</summary>
    private int Machines(EntityUid body)
    {
        return SEntMan.System<SharedBodySystem>().GetBodyChildren(body).Count(part => SEntMan.HasComponent<CyberneticsComponent>(part.Id));
    }

    /// <summary>What a body can still do: its hands, and for each limb whether it is shorted, switched on and working.</summary>
    private string Fares(EntityUid body)
    {
        var limbs = SEntMan.System<SharedBodySystem>().GetBodyChildren(body)
            .Where(part => SEntMan.HasComponent<CyberneticsComponent>(part.Id))
            .Select(part => $"{part.Component.Symmetry} {part.Component.PartType}: " +
                            $"{SEntMan.GetComponent<CyberneticsComponent>(part.Id).Disabled} {part.Component.Enabled} " +
                            $"{SEntMan.GetComponent<BodyPartFunctionalityComponent>(part.Id).State}")
            .OrderBy(line => line, StringComparer.Ordinal);
        return $"hands {SEntMan.GetComponent<HandsComponent>(body).Count}; {string.Join("; ", limbs)}";
    }

    /// <summary>No chemical slows a leak in a machine limb. The flesh still answers to it.</summary>
    [Test]
    public async Task ACoagulantLeavesTheLimbsLeaking()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            var wounds = SEntMan.System<WoundSystem>();
            var bleeding = SEntMan.System<WoundBleedingSystem>();
            var torso = SEntMan.System<SharedBodySystem>().GetRootPartOrNull(body)!.Value.Entity;
            var breach = wounds.CreateOrMergeWound(Limb(body, BodyPartType.Arm), "WGWolfmedBreachWound", 40)!.Value;
            var leak = SEntMan.GetComponent<WoundBleedingComponent>(breach).CurrentRate;
            Assert.That(leak, Is.GreaterThan(0f));

            Assert.That(bleeding.ApplyReagentBleeding(body, -50f), Is.False, "a coagulant found something to do.");
            var cut = wounds.CreateOrMergeWound(torso, "SlashWound", 40)!.Value;
            Assert.That(bleeding.ApplyReagentBleeding(body, -50f), Is.True);
            bleeding.SealBleeds(body, 50f);
            Assert.That(SEntMan.HasComponent<WoundBleedingComponent>(cut), Is.False, "the cut in the flesh still bleeds.");
            Assert.That(SEntMan.GetComponent<WoundBleedingComponent>(breach).CurrentRate, Is.EqualTo(leak));
        });
    }

    /// <summary>Pain follows the damage in a limb down, also when no wound changes.</summary>
    [Test]
    public async Task PainLeavesWithTheDamage()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var arm = Hurt(map, "MobProtogen", "Blunt", 15);
            var pain = SEntMan.GetComponent<PainComponent>(arm);
            var before = pain.WoundPain;
            Assert.That(before, Is.GreaterThan(FixedPoint2.Zero));

            SEntMan.System<DamageableSystem>().SetAllDamage(arm, SEntMan.GetComponent<DamageableComponent>(arm), 0);
            Assert.That(pain.WoundPain, Is.LessThan(before), "the pain outlived the damage.");
        });
    }

    /// <summary>Space cleanup sweeps up a lost limb, unless somebody had something fitted in it.</summary>
    [Test]
    public async Task ALostLimbIsNoCyberware()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var space = SEntMan.System<SpaceCleanupSystem>();
            var arm = SEntMan.SpawnAttachedTo("LeftArmProtogen", map.GridCoords);
            Assert.That(space.WGKept(arm), Is.False, "a plain Protogen arm drifts for ever.");
            SEntMan.EnsureComponent<WGAugmentPaidComponent>(arm);
            Assert.That(space.WGKept(arm), Is.True, "a paid-for implant is swept up.");
            Assert.That(space.WGKept(SEntMan.SpawnAttachedTo("WGAugmentLeftArm", map.GridCoords)), Is.True, "cyberware is swept up.");
        });
    }

    /// <summary>A hand torn off a machine arm goes back on by the real surgeries, one step after the other.</summary>
    [Test]
    public async Task ALostHandGoesBackOnBySurgery()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            var surgeon = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var tool = SEntMan.SpawnAttachedTo("OmnimedTool", map.GridCoords);
            var hands = SEntMan.System<SharedHandsSystem>();
            var bodies = SEntMan.System<SharedBodySystem>();
            var wounds = SEntMan.System<WoundSystem>();
            var arm = Limb(body, BodyPartType.Arm);
            var hand = Limb(body, BodyPartType.Hand);

            Assert.That(hands.TryPickupAnyHand(surgeon, tool, checkActionBlocker: false), Is.True);
            Assert.That(SEntMan.System<AmputationSystem>().TryAmputate(body, hand), Is.True);
            Assert.That(hands.TryPickupAnyHand(surgeon, hand, checkActionBlocker: false), Is.True);
            SEntMan.System<StandingStateSystem>().Down(body);

            Assert.That(Wounds(), Does.Contain("AmputationConsequenceWound"));
            Assert.That(SEntMan.System<SurgerySystem>().WolfmedSurgeryValid(body, arm, "SurgeryAttachLeftHand"), Is.False,
                "the hand went on over a torn stump.");
            Assert.That(Operate(surgeon, body, arm, "WGSurgeryHealAmputationConsequence"), Is.True, "the torn stump can't be treated.");
            Assert.That(Wounds(), Does.Not.Contain("AmputationConsequenceWound"));
            Assert.That(Operate(surgeon, body, arm, "SurgeryAttachLeftHand"), Is.True, "the hand can't be put back.");

            Assert.That(bodies.GetParentPartOrNull(hand), Is.EqualTo(arm));
            Assert.That(SEntMan.GetComponent<BodyPartComponent>(hand).Enabled, Is.True);
            Assert.That(SEntMan.GetComponent<HandsComponent>(body).Count, Is.EqualTo(2));
            Assert.That(Wounds(), Does.Not.Contain("DismembermentWound"), "the stump outlived the hand going back on.");

            List<string> Wounds() => wounds.GetWounds(arm).Select(wound => wound.Comp.Prototype.Id).ToList();
        });
    }

    /// <summary>Carries out a surgery as a surgeon would, step by step. Whether its last step got done.</summary>
    private bool Operate(EntityUid surgeon, EntityUid body, EntityUid part, EntProtoId surgery)
    {
        var surgeries = SEntMan.System<SurgerySystem>();
        var singleton = surgeries.GetSingleton(surgery)!.Value;
        for (var i = 0; i < 10 && surgeries.WolfmedSurgeryValid(body, part, surgery) && surgeries.GetNextStep(body, part, singleton) is { } next; i++)
        {
            var of = SEntMan.GetComponent<MetaDataComponent>(next.Surgery).EntityPrototype!.ID;
            if (!surgeries.WolfmedPerformStep(surgeon, body, part, of, next.Surgery.Comp.Steps[next.Step], true))
                return false;

            if (of == surgery.Id && next.Step == next.Surgery.Comp.Steps.Count - 1)
                return true;
        }

        return false;
    }

    /// <summary>A lost hand bleeds, and genes that refuse cyberware don't refuse it.</summary>
    [Test]
    public async Task ALostHandBleedsAndIsNoCyberware()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            var arm = Limb(body, BodyPartType.Arm);
            var hand = Limb(body, BodyPartType.Hand);
            Assert.That(SEntMan.System<AmputationSystem>().TryAmputate(body, hand), Is.True);
            Assert.That(SEntMan.System<WoundSystem>().GetWounds(arm).Select(wound => wound.Comp.Prototype.Id), Does.Contain("DismembermentWound"));

            SEntMan.EnsureComponent<WGBioStatusComponent>(body);
            Assert.That(SEntMan.System<SharedBodySystem>().AttachPart(arm, "left hand", hand), Is.True, "its own hand counts as cyberware.");
        });
    }

    /// <summary>A character that already has a plain cybernetic arm keeps it, and natural limbs take implants made for machines.</summary>
    [Test]
    public async Task SavedLimbChoicesStay()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = SEntMan.ComponentFactory;
            var none = Array.Empty<ProtoId<TraitPrototype>>();
            var arm = SProtoMan.EnumeratePrototypes<WGAugmentPrototype>()
                .First(augment => augment.Slot == WGAugmentSlot.LeftArm && augment.Kind == WGAugmentKind.Limb && augment.Price <= 0);
            var picked = new Dictionary<WGAugmentPlace, WGAugmentChoice>
            {
                [new WGAugmentPlace(WGAugmentSlot.LeftArm, 0)] = new(arm.ID, null),
            };
            Assert.That(WGAugmentRules.Validate("Protogen", picked, none, SProtoMan, factory), Has.Count.EqualTo(1));

            var natural = new Dictionary<WGAugmentPlace, WGAugmentChoice>();
            Assert.That(WGAugmentRules.Synthetic("Protogen", new WGAugmentPlace(WGAugmentSlot.LeftLeg, 0), natural,
                new Dictionary<WGAugmentSlot, ProtoId<TraitPrototype>>(), SProtoMan, factory), Is.True);
            Assert.That(WGAugmentRules.Synthetic("Protogen", new WGAugmentPlace(WGAugmentSlot.Chest, 0), natural,
                new Dictionary<WGAugmentSlot, ProtoId<TraitPrototype>>(), SProtoMan, factory), Is.False);
        });
    }

    private EntityUid Hurt(TestMapData map, string mob, string type, int amount)
    {
        var body = SEntMan.SpawnAttachedTo(mob, map.GridCoords);
        var arm = Limb(body, BodyPartType.Arm);
        // Whether something breaks is left to chance, so nothing does.
        SEntMan.GetComponent<WolfmedBodyPartComponent>(arm).FractureProfile = null;
        var damage = new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>(type), FixedPoint2.New(amount));
        Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(body, arm, damage, ignoreResistances: true), Is.True);
        return arm;
    }

    private EntityUid Limb(EntityUid body, BodyPartType type)
    {
        return SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, type, symmetry: BodyPartSymmetry.Left).Single().Id;
    }
}
