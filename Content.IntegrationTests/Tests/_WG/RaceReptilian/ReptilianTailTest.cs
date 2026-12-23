#nullable enable
using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceReptilian;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server.Body.Systems;
using Content.Shared._WG.RaceReptilian;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RaceReptilian;

/// <summary>Dropping the tail breaks one pull, never cuffs, costs blood and the hands-free pull, and grows back.</summary>
[TestFixture]
[TestOf(typeof(WGDropTailSystem))]
public sealed class ReptilianTailTest : WolfmedGameTest
{
    private const string Tail = "LizardTailSmooth";
    private const string NagaTail = "ReptilianTailNaga";

    private static readonly Color TailColour = Color.FromHex("#3366cc");

    private WGDropTailSystem Tails => SEntMan.System<WGDropTailSystem>();

    [Test]
    public async Task DroppedTailBreaksTheGrabAndGrowsBack()
    {
        var map = await CreateTestMap();
        EntityUid lizard = default;

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 2);
            lizard = Lizard(map, Tail);
            SEntMan.GetComponent<WGDropTailComponent>(lizard).RegrowTime = TimeSpan.FromSeconds(3);
            Assert.That(Tails.TryDrop(Ent(lizard)), Is.False, "a lizard nobody holds dropped its tail.");

            // On the floor and awake, where walking out of the pull doesn't work.
            SEntMan.System<WolfmedConsciousnessSystem>().SetExternalPressure(lizard, "wolfmed-test", 0.71f);
            Grab(map, lizard);

            var blood = SEntMan.System<BloodstreamSystem>();
            var before = blood.GetBloodLevelPercentage(lizard);
            Assert.That(Tails.TryDrop(Ent(lizard)), Is.True, "a held lizard couldn't drop its tail.");

            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(lizard);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<PullableComponent>(lizard).BeingPulled, Is.False, "the grab held.");
                Assert.That(blood.GetBloodLevelPercentage(lizard), Is.LessThan(before), "it cost no blood.");
                Assert.That(Tails.HasTail(lizard), Is.False);
                Assert.That(humanoid.PermanentlyHidden, Does.Contain(HumanoidVisualLayers.Tail), "the tail is still drawn.");
                Assert.That(humanoid.MarkingSet.Markings[MarkingCategories.Tail].Select(t => t.MarkingId), Is.EqualTo(new[] { Tail }),
                    "the tail left the character's markings.");
                Assert.That(SEntMan.GetComponent<PullerComponent>(lizard).NeedsHands, Is.True, "it still pulls without a tail or a hand.");
                Assert.That(Tails.TryDrop(Ent(lizard)), Is.False, "it dropped a second tail.");
            });

            var tints = SEntMan.EntityQuery<WGSkinTintComponent>().ToList();
            Assert.That(tints, Has.Count.EqualTo(1), "no tail was left on the floor.");
            Assert.That(tints[0].Color, Is.EqualTo(TailColour), "the tail on the floor isn't the lizard's colour.");
        });

        await RunSeconds(6);

        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(Tails.HasTail(lizard), Is.True, "the tail never grew back.");
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(lizard).PermanentlyHidden,
                Does.Not.Contain(HumanoidVisualLayers.Tail), "the tail grew back unseen.");
            Assert.That(SEntMan.GetComponent<PullerComponent>(lizard).NeedsHands, Is.False, "the tail doesn't pull any more.");
        }));
    }

    [Test]
    public async Task CuffsAndStunsBeatTheTail()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 2);
            var cuffed = Lizard(map, Tail);
            var officer = Grab(map, cuffed);
            var cuffs = SEntMan.SpawnAttachedTo("Handcuffs", map.GridCoords);
            Assert.That(SEntMan.System<SharedCuffableSystem>().TryAddNewCuffs(cuffed, officer, cuffs), Is.True);
            Assert.That(SEntMan.System<PullingSystem>().TryStartPull(officer, cuffed), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(Tails.TryDrop(Ent(cuffed)), Is.False, "a cuffed lizard slipped its grab.");
                Assert.That(SEntMan.GetComponent<PullableComponent>(cuffed).BeingPulled, Is.True);
                Assert.That(SEntMan.GetComponent<CuffableComponent>(cuffed).CuffedHandCount, Is.GreaterThan(0), "the cuffs came off.");
                Assert.That(Tails.HasTail(cuffed), Is.True, "the tail was spent for nothing.");
            });

            var stunned = Lizard(map, Tail);
            Grab(map, stunned);
            SEntMan.EnsureComponent<StunnedComponent>(stunned);
            Assert.That(Tails.TryDrop(Ent(stunned)), Is.False, "a stunned lizard dropped its tail.");
        });
    }

    [TestCase("")]
    [TestCase(NagaTail)]
    public async Task NoTailToSpare(string tail)
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 2);
            var lizard = Lizard(map, tail);
            Grab(map, lizard);

            Assert.Multiple(() =>
            {
                Assert.That(Tails.TryDrop(Ent(lizard)), Is.False);
                Assert.That(SEntMan.GetComponent<PullableComponent>(lizard).BeingPulled, Is.True);
                Assert.That(SEntMan.HasComponent<WGTailGoneComponent>(lizard), Is.False);
            });
        });
    }

    /// <summary>A lizard with only the given tail, or none for an empty id.</summary>
    private EntityUid Lizard(TestMapData map, string tail)
    {
        var lizard = SEntMan.SpawnAttachedTo("MobReptilian", map.GridCoords);
        var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(lizard);
        humanoid.MarkingSet.RemoveCategory(MarkingCategories.Tail);
        if (tail.Length > 0)
            SEntMan.System<SharedHumanoidAppearanceSystem>().AddMarking(lizard, tail, TailColour, forced: true);

        return lizard;
    }

    /// <summary>Someone beside the lizard takes hold of it.</summary>
    private EntityUid Grab(TestMapData map, EntityUid lizard)
    {
        var holder = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(1f, 0f)));
        Assert.That(SEntMan.System<PullingSystem>().TryStartPull(holder, lizard), Is.True, "Precondition: the pull did not start.");
        return holder;
    }

    private Entity<WGDropTailComponent> Ent(EntityUid lizard)
    {
        return (lizard, SEntMan.GetComponent<WGDropTailComponent>(lizard));
    }
}
