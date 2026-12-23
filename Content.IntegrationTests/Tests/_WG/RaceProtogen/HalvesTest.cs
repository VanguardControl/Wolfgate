#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceProtogen.Halves;
using Content.Server.Cargo.Systems;
using Content.Server.Emp;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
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
    public async Task AnEmpShortsTheLimbsOut()
    {
        var map = await CreateTestMap();
        EntityUid leg = default;

        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            leg = Limb(body, BodyPartType.Leg);
            var where = SEntMan.System<SharedTransformSystem>().GetMapCoordinates(body);
            SEntMan.System<EmpSystem>().EmpPulse(where, 1f, 100f, TimeSpan.FromSeconds(3));
            Assert.That(SEntMan.GetComponent<CyberneticsComponent>(leg).Disabled, Is.True);
        });

        await RunSeconds(5);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<CyberneticsComponent>(leg).Disabled, Is.False, "the leg never came back."));
    }

    /// <summary>A lost hand bleeds, and it goes back on even with genes that refuse cyberware.</summary>
    [Test]
    public async Task ALostHandBleedsAndGoesBackOn()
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
        var damage = new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>(type), FixedPoint2.New(amount));
        Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(body, arm, damage, ignoreResistances: true), Is.True);
        return arm;
    }

    private EntityUid Limb(EntityUid body, BodyPartType type)
    {
        return SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, type, symmetry: BodyPartSymmetry.Left).Single().Id;
    }
}
