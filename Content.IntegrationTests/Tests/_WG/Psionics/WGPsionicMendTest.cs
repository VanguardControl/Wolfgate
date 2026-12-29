#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Focus;
using Content.Server._WG.Psionics.Mend;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Medical.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Psionics;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.MedicalScanner;
using Content.Shared.Nutrition.Components;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Mend's first five powers: what each of them does for a body, and what it leaves to a doctor.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicMendSystem))]
public sealed class WGPsionicMendTest : WolfmedGameTest
{
    private const string Mend = "WGPsionicMend";

    /// <summary>A reading stays on whoever is read, and stops with its window.</summary>
    [Test]
    public async Task SoundingReadsABodyWithNothingInHand()
    {
        var map = await CreateTestMap();
        Entity<WGPsionComponent> psion = default;
        EntityUid patient = default;

        await Server.WaitAssertion(() =>
        {
            psion = Psion(map, 1);
            patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(Cast(psion, "WGPsionicSounding", patient));
            Assert.That(SEntMan.System<UserInterfaceSystem>().IsUiOpen(psion.Owner, HealthAnalyzerUiKey.Key, psion.Owner), "no window opened.");
        });

        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<HealthAnalyzerComponent>(psion).ScannedEntity, Is.EqualTo(patient), "the reading ended by itself.");
            Assert.That(Cast(psion, "WGPsionicSounding", psion), "a psion can't read their own body.");
            Assert.That(SEntMan.GetComponent<HealthAnalyzerComponent>(psion).ScannedEntity, Is.EqualTo(psion.Owner));
            SEntMan.System<UserInterfaceSystem>().CloseUi(psion.Owner, HealthAnalyzerUiKey.Key, psion.Owner);
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<HealthAnalyzerComponent>(psion), Is.False, "the reading outlived its window."));
    }

    /// <summary>The worst bleed is held, inside and out, or the one they aim at. It is a bleed again once they let go.</summary>
    [Test]
    public async Task StaunchHoldsOnePartUntilItIsLetGo()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var bleeding = SEntMan.System<WoundBleedingSystem>();
            var wounds = SEntMan.System<WoundSystem>();
            var life = SEntMan.System<WolfmedLifeSystem>();
            var psion = Psion(map, 1);
            var patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var arm = Part(patient, BodyPartType.Arm, BodyPartSymmetry.Left);
            var leg = Part(patient, BodyPartType.Leg, BodyPartSymmetry.Right);

            Assert.That(Cast(psion, "WGPsionicStaunch", patient), Is.False, "there was nothing to hold.");
            Assert.That(psion.Comp.Holds, Is.EqualTo(Full(psion)), "a refused Staunch cost Focus.");

            wounds.CreateOrMergeWound(arm, "SlashWound", 40);
            wounds.CreateOrMergeWound(arm, "InternalBleedingWound", 20);
            wounds.CreateOrMergeWound(leg, "SlashWound", 15);
            Assert.That(bleeding.GetPartRate(leg), Is.GreaterThan(0f), "the leg isn't bleeding.");
            Assert.That(life.GetInternalBleedRate(patient), Is.GreaterThan(0f), "the arm isn't bleeding inside.");

            Assert.That(Cast(psion, "WGPsionicStaunch", patient));
            Assert.That(bleeding.GetPartRate(arm), Is.Zero, "the worst bleed wasn't held.");
            Assert.That(life.GetInternalBleedRate(patient), Is.Zero, "it still bleeds inside.");
            Assert.That(bleeding.GetPartRate(leg), Is.GreaterThan(0f), "one hold stopped every bleed.");

            SEntMan.System<WGPsionicFocusSystem>().End(psion);
            Assert.That(bleeding.GetPartRate(arm), Is.GreaterThan(0f), "letting go didn't let it bleed.");
            Assert.That(SEntMan.HasComponent<WGPsionicStaunchedComponent>(patient), Is.False);

            SEntMan.EnsureComponent<TargetingComponent>(psion).Target = TargetBodyPart.RightLeg;
            Assert.That(Cast(psion, "WGPsionicStaunch", patient));
            Assert.That(bleeding.GetPartRate(leg), Is.Zero, "the part they aimed at wasn't held.");
            Assert.That(bleeding.GetPartRate(arm), Is.GreaterThan(0f));

            // The doctor gets to it while it is held.
            foreach (var wound in wounds.GetWounds(leg).ToArray())
            {
                bleeding.SetTreatment(wound.Owner, BleedingTreatment.Sutured);
            }

            SEntMan.System<WGPsionicFocusSystem>().End(psion);
            Assert.That(bleeding.GetPartRate(leg), Is.Zero, "what was sutured under the hold bled again.");
        });
    }

    /// <summary>Pain goes a long way off and comes back. It isn't stacked, and there has to be some.</summary>
    [Test]
    public async Task EaseMovesPainAwayForAWhile()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var pain = SEntMan.System<PainSystem>();
            var psion = Psion(map, 3);
            var patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(Cast(psion, "WGPsionicEase", patient), Is.False, "nothing hurt.");

            foreach (var side in new[] { BodyPartSymmetry.Left, BodyPartSymmetry.Right })
            {
                SEntMan.System<WoundSystem>().CreateOrMergeWound(Part(patient, BodyPartType.Arm, side), "SlashWound", 60);
                pain.SetPain(Part(patient, BodyPartType.Arm, side), 60);
            }

            var before = pain.GetPain(patient);
            Assert.That(before, Is.GreaterThan(FixedPoint2.New(50)));
            Assert.That(Cast(psion, "WGPsionicEase", patient));
            Assert.That((before - pain.GetPain(patient)).Float(), Is.EqualTo(45f).Within(1f), "it took off another amount.");
            Assert.That(Cast(psion, "WGPsionicEase", patient));
            Assert.That((before - pain.GetPain(patient)).Float(), Is.EqualTo(45f).Within(1f), "a second one stacked on the first.");
            pain.DecayPainSuppression(patient, 45f);
            Assert.That((before - pain.GetPain(patient)).Float(), Is.LessThan(30f), "none of it came back.");
        });
    }

    /// <summary>Two bodies short of blood: the hurried one makes it several times as fast, and gets hungry for it.</summary>
    [Test]
    public async Task QuickenHurriesABodyAndFeedsOnIt()
    {
        var map = await CreateTestMap();
        EntityUid quick = default, slow = default;
        FixedPoint2 cut = default;
        float food = 0f, water = 0f;

        await Server.WaitAssertion(() =>
        {
            var psion = Psion(map, 3);
            quick = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            slow = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            foreach (var body in new[] { quick, slow })
            {
                SEntMan.System<BloodstreamSystem>().TryModifyBloodLevel(body, -60, SEntMan.GetComponent<BloodstreamComponent>(body));
                SEntMan.System<WoundSystem>().CreateOrMergeWound(Part(body, BodyPartType.Arm, BodyPartSymmetry.Left), "BluntWound", 8);
            }

            cut = Severity(slow);
            food = SEntMan.GetComponent<HungerComponent>(quick).LastAuthoritativeHungerValue;
            water = SEntMan.GetComponent<ThirstComponent>(quick).CurrentThirst;
            Assert.That(Cast(psion, "WGPsionicQuicken", quick));
        });

        var start = 0f;
        await Server.WaitPost(() => start = Blood(slow));
        await RunSeconds(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Blood(slow), Is.GreaterThan(start), "a body makes no blood by itself.");
            Assert.That((Blood(quick) - start) / (Blood(slow) - start), Is.GreaterThan(2.5f), "it made hardly any more blood.");
            Assert.That(Severity(quick), Is.LessThan(Severity(slow)), "the bruise closed no faster.");
            Assert.That(Severity(quick), Is.GreaterThan(cut * 0.5f), "it closed far too fast.");
            Assert.That(SEntMan.GetComponent<HungerComponent>(quick).LastAuthoritativeHungerValue, Is.LessThan(food - 3f), "it cost no food.");
            Assert.That(SEntMan.GetComponent<ThirstComponent>(quick).CurrentThirst, Is.LessThan(water - 3f), "it cost no water.");
            SEntMan.GetComponent<WGPsionicQuickenedComponent>(quick).Until = TimeSpan.Zero;
        });

        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<WGPsionicQuickenedComponent>(quick), Is.False, "it never ended."));
    }

    /// <summary>Knit waits for the doctor, takes the part they aim at, and hurts the psion where it hurt them.</summary>
    [Test]
    public async Task KnitClosesWhatADoctorHasDressed()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var pain = SEntMan.System<PainSystem>();
            var psion = Psion(map, 6);
            var patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var arm = Part(patient, BodyPartType.Arm, BodyPartSymmetry.Left);
            var leg = Part(patient, BodyPartType.Leg, BodyPartSymmetry.Left);
            Assert.That(Cast(psion, "WGPsionicKnit", patient), Is.False, "there was nothing to close.");

            var cut = wounds.CreateOrMergeWound(arm, "SlashWound", 30)!.Value;
            var other = wounds.CreateOrMergeWound(leg, "SlashWound", 20)!.Value;
            Assert.That(Cast(psion, "WGPsionicKnit", patient), Is.False, "it did the doctor's work for them.");
            Assert.That(psion.Comp.Holds, Is.EqualTo(Full(psion)), "a refused Knit cost Focus.");

            foreach (var wound in new[] { cut, other })
            {
                Assert.That(SEntMan.System<WoundBleedingSystem>().SetTreatment(wound, BleedingTreatment.Sutured));
            }

            SEntMan.EnsureComponent<TargetingComponent>(psion).Target = TargetBodyPart.LeftLeg;
            Assert.That(Cast(psion, "WGPsionicKnit", patient));
            Assert.That(IsOpen(leg, other), Is.False, "the cut they aimed at didn't close.");
            Assert.That(IsOpen(arm, cut), "one Knit closed two wounds.");
            // Half of it, as much as a leg feels anything.
            Assert.That(pain.GetPain(Part(psion, BodyPartType.Leg, BodyPartSymmetry.Left)).Float(), Is.EqualTo(10f).Within(2f),
                "the psion felt none of it, or all of it.");
            Assert.That(wounds.GetWounds(Part(psion, BodyPartType.Leg, BodyPartSymmetry.Left)), Is.Empty, "the psion took the wound itself.");

            // A bone the doctor has set.
            psion = Psion(map, 6);
            var broken = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var fractures = SEntMan.System<WoundFractureSystem>();
            var shin = Part(broken, BodyPartType.Leg, BodyPartSymmetry.Right);
            var bone = fractures.Break(shin, FractureGrade.Simple)!.Value;
            Assert.That(Cast(psion, "WGPsionicKnit", broken), Is.False, "it knitted a bone nobody had set.");
            Assert.That(fractures.TryReduce(bone));
            Assert.That(Cast(psion, "WGPsionicKnit", broken));
            Assert.That(fractures.GetFracture(shin)?.Comp2.Treatment ?? FractureTreatment.Mended, Is.EqualTo(FractureTreatment.Mended));
        });
    }

    /// <summary>Gauze, a bruise pack and ointment each count as somebody having seen to it, until it is hurt again.</summary>
    [Test]
    public async Task KnitTakesWhateverAMedicPutOnIt()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mend = SEntMan.System<WGPsionicMendSystem>();
            var routing = SEntMan.System<WoundDamageRoutingSystem>();
            var healing = SEntMan.System<WoundHealingSystem>();
            var psion = Psion(map, 6);
            foreach (var (type, item) in new[] { ("Slash", "Gauze"), ("Blunt", "Brutepack"), ("Heat", "Ointment") })
            {
                var patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                var arm = Part(patient, BodyPartType.Arm, BodyPartSymmetry.Left);
                var used = SEntMan.SpawnAttachedTo(item, map.GridCoords);
                // Under ten, or a bruise takes the joint with it.
                var hurt = new DamageSpecifier { DamageDict = { [type] = 9 } };

                foreach (var again in new[] { false, true })
                {
                    Assert.That(routing.TryApplyPartDamage(patient, arm, hurt, null, ignoreResistances: true));
                    Assert.That(mend.Knit(psion, patient, out var why), Is.False, $"{type}, {again}: it did the medic's work for them.");
                    Assert.That(why, Does.Contain("left arm"), "it didn't say what has to be dressed.");
                    Assert.That(healing.TryApplyHealing(patient, arm, (used, SEntMan.GetComponent<HealingComponent>(used)), null, out _, out _));
                }

                var wound = SEntMan.System<WoundSystem>().GetWounds(arm).Single();
                Assert.That(mend.Knit(psion, patient, out var refusal), $"{type}: {refusal}");
                Assert.That(IsOpen(arm, wound), Is.False, $"{type}: it stayed open.");
            }
        });
    }

    /// <summary>None of it is for a machine: that is Null's work.</summary>
    [Test]
    public async Task MendLeavesMachinesAlone()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var psion = Psion(map, 6);
            var ipc = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            foreach (var power in new[] { "WGPsionicSounding", "WGPsionicStaunch", "WGPsionicEase", "WGPsionicQuicken", "WGPsionicKnit" })
            {
                Assert.That(Cast(psion, power, ipc), Is.False, $"{power} worked on a machine.");
            }

            Assert.That(psion.Comp.Holds, Is.EqualTo(Full(psion)));
        });
    }

    private Entity<WGPsionComponent> Psion(TestMapData map, int rank)
    {
        var psionics = SEntMan.System<WGPsionicsSystem>();
        var psion = psionics.MakePsion(SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords), rank, Mend)!.Value;
        psionics.SetHolds(psion, Full(psion));
        return psion;
    }

    private static int Full(WGPsionComponent psion) => WGPsionicHolds.Capacity(psion.PrimaryDepth);

    private bool Cast(Entity<WGPsionComponent> psion, string power, EntityUid target) =>
        SEntMan.System<WGPsionicsSystem>().TryCast(psion, power, target, null);

    private EntityUid Part(EntityUid body, BodyPartType type, BodyPartSymmetry side) =>
        SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, type, symmetry: side).First().Id;

    private float Blood(EntityUid body) => SEntMan.System<BloodstreamSystem>().GetBloodLevelPercentage(body);

    private FixedPoint2 Severity(EntityUid body) =>
        SEntMan.System<WoundSystem>().GetWounds(Part(body, BodyPartType.Arm, BodyPartSymmetry.Left)).Single().Comp.Severity;

    private bool IsOpen(EntityUid part, EntityUid wound) =>
        SEntMan.System<WoundSystem>().GetWounds(part).Any(found => found.Owner == wound && found.Comp.State != WoundState.Closed);
}
