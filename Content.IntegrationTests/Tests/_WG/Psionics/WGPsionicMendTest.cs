#nullable enable
using System.Collections.Generic;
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
using Robust.Shared.Localization;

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

    /// <summary>The same for everybody: a body with no blood of its own to make, one with no liver, one with no wounds to close.</summary>
    [Test]
    public async Task QuickenMendsABodyThatNeverHealsByItself()
    {
        var map = await CreateTestMap();
        EntityUid quick = default, slow = default, beast = default;
        float food = 0f, water = 0f, start = 0f;

        await Server.WaitAssertion(() =>
        {
            var psion = Psion(map, 3);
            var damage = SEntMan.System<DamageableSystem>();
            quick = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            slow = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            beast = SEntMan.SpawnAttachedTo("MobMouse", map.GridCoords);
            foreach (var body in new[] { quick, slow })
            {
                var blood = SEntMan.GetComponent<BloodstreamComponent>(body);
#pragma warning disable RA0002 // A body that makes no blood of its own.
                blood.BloodRefreshAmount = 0;
#pragma warning restore RA0002
                SEntMan.System<BloodstreamSystem>().TryModifyBloodLevel(body, -60, blood);
                SEntMan.System<WoundSystem>().CreateOrMergeWound(Part(body, BodyPartType.Arm, BodyPartSymmetry.Left), "BluntWound", 8);
                damage.TryChangeDamage(body, new DamageSpecifier { DamageDict = { ["Poison"] = 20 } }, true);
                foreach (var (organ, comp) in SEntMan.System<SharedBodySystem>().GetBodyOrgans(body).ToArray())
                {
                    if (comp.SlotId == "liver")
                        SEntMan.DeleteEntity(organ);
                }
            }

            damage.TryChangeDamage(beast, new DamageSpecifier { DamageDict = { ["Blunt"] = 6 } }, true);
            food = SEntMan.GetComponent<HungerComponent>(quick).LastAuthoritativeHungerValue;
            water = SEntMan.GetComponent<ThirstComponent>(quick).CurrentThirst;
            start = Blood(slow);
            Assert.That(Cast(psion, "WGPsionicQuicken", quick));
            SEntMan.System<WGPsionicsSystem>().SetHolds(psion, Full(psion));
            Assert.That(Cast(psion, "WGPsionicQuicken", beast));
        });

        await RunSeconds(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Blood(slow), Is.EqualTo(start).Within(0.01f), "the other one makes blood after all.");
            var most = SEntMan.GetComponent<BloodstreamComponent>(quick).BloodMaxVolume;
            Assert.That((Blood(quick) - start) * most.Float(), Is.EqualTo(20f).Within(6f), "it isn't a unit a second.");
            Assert.That((Severity(slow) - Severity(quick)).Float(), Is.EqualTo(5f).Within(1.5f), "the bruise didn't close at its own pace.");
            Assert.That(Hurt(slow, "Poison") - Hurt(quick, "Poison"), Is.EqualTo(5f).Within(1.5f), "a body without a liver kept its poison.");
            Assert.That(Hurt(beast, "Blunt"), Is.EqualTo(1f).Within(1.2f), "nothing without wounds mends.");
            Assert.That(SEntMan.GetComponent<HungerComponent>(quick).LastAuthoritativeHungerValue, Is.LessThan(food - 3f), "it cost no food.");
            Assert.That(SEntMan.GetComponent<ThirstComponent>(quick).CurrentThirst, Is.LessThan(water - 3f), "it cost no water.");
            SEntMan.GetComponent<WGPsionicQuickenedComponent>(quick).Until = TimeSpan.Zero;
        });

        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<WGPsionicQuickenedComponent>(quick), Is.False, "it never ended."));
    }

    /// <summary>Transference needs no doctor, takes the part they aim at or the worst there is, and leaves half of it on the psion.</summary>
    [Test]
    public async Task TransferenceTakesHalfOfAWound()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var psion = Psion(map, 6);
            var patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var arm = Part(patient, BodyPartType.Arm, BodyPartSymmetry.Left);
            var leg = Part(patient, BodyPartType.Leg, BodyPartSymmetry.Left);
            Assert.That(Cast(psion, "WGPsionicTransference", patient), Is.False, "there was nothing to take.");
            Assert.That(psion.Comp.Holds, Is.EqualTo(Full(psion)), "a refused Transference cost Focus.");

            var cut = wounds.CreateOrMergeWound(arm, "SlashWound", 30)!.Value;
            var other = wounds.CreateOrMergeWound(leg, "SlashWound", 20)!.Value;
            SEntMan.EnsureComponent<TargetingComponent>(psion).Target = TargetBodyPart.LeftLeg;
            Assert.That(Cast(psion, "WGPsionicTransference", patient));
            Assert.That(IsOpen(leg, other), Is.False, "the cut they aimed at didn't close.");
            Assert.That(IsOpen(arm, cut), "one Transference closed two wounds.");
            var taken = wounds.GetWounds(Part(psion, BodyPartType.Leg, BodyPartSymmetry.Left)).Single();
            Assert.That(taken.Comp.Prototype.Id, Is.EqualTo("SlashWound"));
            Assert.That(taken.Comp.Severity.Float(), Is.EqualTo(10f).Within(0.5f), "the psion took none of it, or all of it.");
            Assert.That(wounds.GetWounds(Part(psion, BodyPartType.Arm, BodyPartSymmetry.Left)), Is.Empty);

            // A broken bone, whether or not anybody has set it, comes over one grade less badly.
            psion = Psion(map, 6);
            var broken = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var fractures = SEntMan.System<WoundFractureSystem>();
            var shin = Part(broken, BodyPartType.Leg, BodyPartSymmetry.Right);
            Assert.That(fractures.Break(shin, FractureGrade.Displaced), Is.Not.Null);
            Assert.That(Cast(psion, "WGPsionicTransference", broken));
            Assert.That(fractures.GetFracture(shin)?.Comp2.Treatment ?? FractureTreatment.Mended, Is.EqualTo(FractureTreatment.Mended));
            Assert.That(fractures.GetFracture(Part(psion, BodyPartType.Leg, BodyPartSymmetry.Right))?.Comp2.Grade, Is.EqualTo(FractureGrade.Simple),
                "the bone didn't come over, or came over whole.");
        });
    }

    /// <summary>Nobody takes an artery while it pumps. Staunch holds it, and then it can be taken like the rest.</summary>
    [Test]
    public async Task AnArteryIsHeldShutBeforeItIsTaken()
    {
        var map = await CreateTestMap();
        Entity<WGPsionComponent> psion = default;
        EntityUid patient = default, arm = default, cut = default;
        await Server.WaitAssertion(() =>
        {
            psion = Psion(map, 6);
            patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            arm = Part(patient, BodyPartType.Arm, BodyPartSymmetry.Left);
            cut = SEntMan.System<WoundSystem>().CreateOrMergeWound(arm, "WGWolfmedArterialBleedWound", 20)!.Value;
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Cast(psion, "WGPsionicTransference", patient), Is.False, "a pumping artery closed.");
            Assert.That(SEntMan.System<WGPsionicMendSystem>().Transfer(psion, patient, 0.5f, 20f, out var why), Is.False);
            Assert.That(why, Is.EqualTo(Server.ResolveDependency<ILocalizationManager>().GetString("wg-psionics-transference-pumping")));
            SEntMan.EnsureComponent<TargetingComponent>(psion).Target = TargetBodyPart.LeftArm;
            Assert.That(Cast(psion, "WGPsionicStaunch", patient));
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<WGPsionicsSystem>().SetHolds(psion, Full(psion));
            Assert.That(Cast(psion, "WGPsionicTransference", patient), "Staunch held it and it still couldn't be taken.");
            Assert.That(!SEntMan.EntityExists(cut) || !IsOpen(arm, cut), "it didn't close.");
        });
    }

    /// <summary>None of it is for a machine: those belong to the Null discipline.</summary>
    [Test]
    public async Task MendLeavesMachinesAlone()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var psion = Psion(map, 6);
            var ipc = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            foreach (var power in new[] { "WGPsionicSounding", "WGPsionicStaunch", "WGPsionicEase", "WGPsionicQuicken", "WGPsionicTransference" })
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

    private float Hurt(EntityUid body, string type) =>
        SEntMan.GetComponent<DamageableComponent>(body).Damage.DamageDict.GetValueOrDefault(type).Float();

    private EntityUid Part(EntityUid body, BodyPartType type, BodyPartSymmetry side) =>
        SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, type, symmetry: side).First().Id;

    private float Blood(EntityUid body) => SEntMan.System<BloodstreamSystem>().GetBloodLevelPercentage(body);

    private FixedPoint2 Severity(EntityUid body) =>
        SEntMan.System<WoundSystem>().GetWounds(Part(body, BodyPartType.Arm, BodyPartSymmetry.Left)).Single().Comp.Severity;

    private bool IsOpen(EntityUid part, EntityUid wound) =>
        SEntMan.System<WoundSystem>().GetWounds(part).Any(found => found.Owner == wound && found.Comp.State != WoundState.Closed);
}
