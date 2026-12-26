#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Medical;
using Content.Server.Power.EntitySystems;
using Content.Server._WG.Surgery;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Surgery;
using Content.Shared._WG.Wolfmed.Surgery;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Research.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Standing;
using Content.Shared.Verbs;
using Content.Server.Research.Systems;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Surgery;

/// <summary>
/// The state-driven surgery engine: anatomical state, state-gated availability and server-authoritative
/// execution of an operation.
/// </summary>
[TestFixture]
[TestOf(typeof(SurgicalOperationSystem))]
public sealed class SurgeryOperationTest : WolfmedGameTest
{
    public override PoolSettings PoolSettings => PsDisconnected;

    private SurgicalSiteSystem Sites => SEntMan.System<SurgicalSiteSystem>();
    private SurgicalOperationSystem Surgery => SEntMan.System<SurgicalOperationSystem>();
    private SharedBodySystem Body => SEntMan.System<SharedBodySystem>();
    private StandingStateSystem Standing => SEntMan.System<StandingStateSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    private async Task<(EntityUid Patient, EntityUid Torso)> SpawnPatient()
    {
        var map = await CreateTestMap();
        EntityUid patient = default;
        EntityUid torso = default;

        await Server.WaitAssertion(() =>
        {
            patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            torso = Body.GetBodyChildrenOfType(patient, BodyPartType.Torso).First().Id;
            Standing.Down(patient, playSound: false, dropHeldItems: false);
        });

        return (patient, torso);
    }

    private async Task<(EntityUid Surgeon, EntityUid Patient, EntityUid Torso)> SpawnPair()
    {
        var (patient, torso) = await SpawnPatient();
        EntityUid surgeon = default;

        await Server.WaitAssertion(() =>
        {
            surgeon = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(patient).Coordinates);
            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = TargetBodyPart.Torso;
        });

        return (surgeon, patient, torso);
    }

    [Test]
    public async Task StateFollowsMarkers()
    {
        var (_, torso) = await SpawnPatient();

        await Server.WaitAssertion(() =>
        {
            Assert.That(Sites.GetState(torso), Is.EqualTo(SurgeryState.None));

            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            Sites.Recalculate(torso);
            Assert.That(Sites.GetState(torso).HasAll(SurgeryState.SkinCut), Is.True);
            Assert.That(Sites.GetState(torso).HasAll(SurgeryState.VesselsUnclamped), Is.True,
                "Cutting the skin exposes unclamped vessels.");

            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            Sites.Recalculate(torso);
            Assert.That(Sites.GetState(torso).HasAny(SurgeryState.SkinOpen), Is.True);
            Assert.That(Sites.GetState(torso).HasAny(SurgeryState.SkinCut), Is.False,
                "Retracting the skin replaces the cut state.");

            SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
            Sites.Recalculate(torso);
            Assert.That(Sites.GetState(torso).HasAll(SurgeryState.VesselsClamped), Is.True);
            Assert.That(Sites.GetState(torso).HasAny(SurgeryState.VesselsUnclamped), Is.False);
        });
    }

    [Test]
    public async Task AvailabilityIsStateGated()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        EntityUid scalpel = default;
        EntityUid retractor = default;

        await Server.WaitAssertion(() =>
        {
            scalpel = SEntMan.SpawnAttachedTo("Scalpel", SEntMan.GetComponent<TransformComponent>(patient).Coordinates);
            retractor = SEntMan.SpawnAttachedTo("Retractor", SEntMan.GetComponent<TransformComponent>(patient).Coordinates);

            var options = Surgery.GetAvailableOperations(surgeon, patient, scalpel);
            Assert.That(options.Any(option => option.Operation.ID == "WGInciseSkin"), Is.True,
                "An intact torso should offer the incision.");

            var wrongTool = Surgery.GetAvailableOperations(surgeon, patient, null);
            Assert.That(wrongTool.Any(option => option.Operation.ID == "WGInciseSkin"), Is.False,
                "A bare hand is not a cutting tool.");
        });
    }

    [Test]
    public async Task IncisionExecutesAndEnablesRetraction()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        EntityUid scalpel = default;
        EntityUid retractor = default;

        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            scalpel = SEntMan.SpawnAttachedTo("Scalpel", coords);
            retractor = SEntMan.SpawnAttachedTo("Retractor", coords);
            Hands.TryPickupAnyHand(surgeon, scalpel);

            var option = Surgery.GetAvailableOperations(surgeon, patient, scalpel)
                .First(option => option.Operation.ID == "WGInciseSkin");
            Surgery.StartOperation(surgeon, patient, scalpel, option);
            Assert.That(SEntMan.HasComponent<Content.Shared.DoAfter.ActiveDoAfterComponent>(surgeon), Is.True,
                "The incision should have started a do-after.");
        });

        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<IncisionOpenComponent>(torso), Is.True,
                "The completed incision should have opened the skin.");

            var options = Surgery.GetAvailableOperations(surgeon, patient, retractor);
            Assert.That(options.Any(option => option.Operation.ID == "WGRetractSkin"), Is.True,
                "Once the skin is cut, a retractor should offer retraction.");
            Assert.That(options.Any(option => option.Operation.ID == "WGInciseSkin"), Is.False,
                "A cut torso should not offer another incision.");
        });
    }

    [Test]
    public async Task ClosingClearsState()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        EntityUid cautery = default;

        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            cautery = SEntMan.SpawnAttachedTo("Cautery", coords);
            Hands.TryPickupAnyHand(surgeon, cautery);

            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
            Sites.Recalculate(torso);

            var option = Surgery.GetAvailableOperations(surgeon, patient, cautery)
                .First(option => option.Operation.ID == "WGMendSkin");
            Surgery.StartOperation(surgeon, patient, cautery, option);
        });

        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Sites.GetState(torso), Is.EqualTo(SurgeryState.None),
                "Mending the incision should clear every state it opened.");
        });
    }

    [Test]
    public async Task MendBoneClearsFracture()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        EntityUid boneGel = default;
        EntityUid? fracture = null;

        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            boneGel = SEntMan.SpawnAttachedTo("BoneGel", coords);
            Hands.TryPickupAnyHand(surgeon, boneGel);

            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
            SEntMan.EnsureComponent<RibcageSawedComponent>(torso);
            Sites.Recalculate(torso);

            // An existing fracture must also be mended by the bone repair.
            var wounds = SEntMan.System<WoundSystem>();
            var wound = wounds.CreateOrMergeWound(torso, "BoneFractureWound", 20);
            Assert.That(wound, Is.Not.Null, "the test could not create a fracture wound.");
            var fractureComp = SEntMan.EnsureComponent<WoundFractureComponent>(wound!.Value);
            fractureComp.Grade = FractureGrade.Comminuted;
            fracture = wound;

            var option = Surgery.GetAvailableOperations(surgeon, patient, boneGel)
                .First(option => option.Operation.ID == "WGFixBones");
            Surgery.StartOperation(surgeon, patient, boneGel, option);
        });

        await RunSeconds(8);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<RibcageSawedComponent>(torso), Is.False,
                "Mending the bone should close the sawed ribcage.");
            Assert.That(fracture is { } remaining && SEntMan.EntityExists(remaining), Is.False,
                "Mending the bone should also mend the fracture it left behind.");
        });
    }

    [Test]
    public async Task OrganManipulationCollapsesIntoOneRadialOption()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        EntityUid hemostat = default;

        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            hemostat = SEntMan.SpawnAttachedTo("Hemostat", coords);
            Hands.TryPickupAnyHand(surgeon, hemostat);

            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
            SEntMan.EnsureComponent<InternalBleedersClampedComponent>(torso);
            SEntMan.EnsureComponent<RibcageSawedComponent>(torso);
            Sites.Recalculate(torso);

            var collapsed = Surgery.GetAvailableOperations(surgeon, patient, hemostat, collapseOrganOptions: true)
                .Where(option => option.Operation.ID == "WGOrganManipulation")
                .ToList();
            Assert.That(collapsed, Has.Count.EqualTo(1),
                "the radial should show a single organ-manipulation slice.");
            Assert.That(collapsed[0].Organ, Is.Null);
            Assert.That(collapsed[0].Inserting, Is.False);

            var expanded = Surgery.GetAvailableOperations(surgeon, patient, hemostat)
                .Where(option => option.Operation.ID == "WGOrganManipulation" && !option.Inserting)
                .ToList();
            Assert.That(expanded, Is.Not.Empty,
                "the organ picker needs the per-organ options.");
            Assert.That(expanded.All(option => option.Organ != null), Is.True,
                "every picker entry should identify its organ.");
        });
    }

    [Test]
    public async Task MissingLimbCanBeAttached()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        EntityUid arm = default;
        EntityUid? stumpWound = null;

        await Server.WaitAssertion(() =>
        {
            var body = Body.GetBodyChildrenOfType(patient, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).First();
            arm = body.Id;
            Assert.That(Body.DetachPart(torso, "left arm", arm), Is.True,
                "the test could not detach the left arm.");
            Assert.That(Hands.TryPickupAnyHand(surgeon, arm), Is.True,
                "the surgeon could not hold the detached arm.");

            // A real amputation leaves a stump wound; it must not block reattachment.
            var wounds = SEntMan.System<WoundSystem>();
            var host = SEntMan.GetComponent<WoundHostComponent>(patient);
            stumpWound = wounds.CreateOrMergeWound(torso, host.AmputationConsequenceWound, 20);
            Assert.That(stumpWound, Is.Not.Null, "the test could not create the stump wound.");

            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
            Sites.Recalculate(torso);

            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = TargetBodyPart.Torso;

            var option = Surgery.GetAvailableOperations(surgeon, patient, arm)
                .FirstOrDefault(option => option.Operation.ID.Contains("AttachLeftArm"));
            Assert.That(option, Is.Not.Null,
                "the missing left arm should be attachable from the open torso.");
            Assert.That(option!.Operation.ID, Is.Not.Empty);

            Surgery.StartOperation(surgeon, patient, arm, option);
        });

        await RunSeconds(20);

        await Server.WaitAssertion(() =>
        {
            var attached = Body.GetBodyChildrenOfType(patient, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left);
            Assert.That(attached, Is.Not.Empty, "the attached left arm is not part of the body again.");
            Assert.That(SEntMan.HasComponent<BodyPartReattachedComponent>(attached.First().Id), Is.False,
                "attaching the limb should secure it immediately.");

            Assert.That(Surgery.GetAvailableOperations(surgeon, patient, arm)
                    .Any(option => option.Operation.ID.Contains("AttachLeftArm")),
                Is.False, "a reattached arm should stop being offered for attachment.");

            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            var scalpel = SEntMan.SpawnAttachedTo("Scalpel", coords);
            Hands.TryPickupAnyHand(surgeon, scalpel);
            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = TargetBodyPart.LeftArm;

            Assert.That(Surgery.GetAvailableOperations(surgeon, patient, scalpel)
                    .Any(option => option.Operation.ID == "WGInciseSkin"),
                Is.True, "the reattached limb should be operable again.");

            var host = SEntMan.GetComponent<WoundHostComponent>(patient);
            Assert.That(SEntMan.System<WoundSystem>().GetWounds(torso)
                    .Any(wound => wound.Comp.Prototype == host.AmputationConsequenceWound),
                Is.False, "reattaching the limb should clear the stump wound.");
        });
    }

    [Test]
    public async Task AmputationStillWorksAfterSawing()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        EntityUid arm = default;
        EntityUid saw = default;
        EntityUid hemostat = default;

        void SetActive(EntityUid item)
        {
            if (!SEntMan.TryGetComponent<HandsComponent>(surgeon, out var hands))
                return;

            foreach (var hand in hands.Hands.Values)
            {
                if (hand.HeldEntity != item)
                    continue;

                Hands.SetActiveHand(surgeon, hand);
                return;
            }
        }

        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            arm = Body.GetBodyChildrenOfType(patient, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).First().Id;
            saw = SEntMan.SpawnAttachedTo("Saw", coords);
            hemostat = SEntMan.SpawnAttachedTo("Hemostat", coords);
            Assert.That(Hands.TryPickupAnyHand(surgeon, saw), Is.True);
            Assert.That(Hands.TryPickupAnyHand(surgeon, hemostat), Is.True);
            SetActive(saw);

            SEntMan.EnsureComponent<IncisionOpenComponent>(arm);
            SEntMan.EnsureComponent<SkinRetractedComponent>(arm);
            SEntMan.EnsureComponent<BleedersClampedComponent>(arm);
            Sites.Recalculate(arm);

            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = TargetBodyPart.LeftArm;

            var sawOption = Surgery.GetAvailableOperations(surgeon, patient, saw)
                .FirstOrDefault(option => option.Operation.ID.Contains("SawFeature"));
            Assert.That(sawOption, Is.Not.Null, "sawing the limb should still be offered.");
            SetActive(saw);
            Assert.That(Hands.GetActiveItem(surgeon), Is.EqualTo(saw), "the saw is not the active item.");
            Surgery.StartOperation(surgeon, patient, saw, sawOption!);
            Assert.That(SEntMan.HasComponent<Content.Shared.DoAfter.ActiveDoAfterComponent>(surgeon), Is.True,
                "the saw do-after did not start.");
        });

        await RunSeconds(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<BodyPartSawedComponent>(arm), Is.True,
                "the saw step did not leave its marker on the limb.");

            var clamp = Surgery.GetAvailableOperations(surgeon, patient, hemostat)
                .FirstOrDefault(option => option.Operation.ID == "WGClampInternalBleedersLimbs");
            Assert.That(clamp, Is.Not.Null, "the limb's internal bleeders must be clampable after sawing.");
            SetActive(hemostat);
            Surgery.StartOperation(surgeon, patient, hemostat, clamp!);
        });

        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<InternalBleedersClampedComponent>(arm), Is.True,
                "the clamp step did not leave its marker on the limb.");

            var remove = Surgery.GetAvailableOperations(surgeon, patient, saw)
                .FirstOrDefault(option => option.Operation.ID.Contains("RemoveFeature"));
            Assert.That(remove, Is.Not.Null,
                $"amputating the sawed limb should be offered after clamping. Options: {string.Join(", ", Surgery.GetAvailableOperations(surgeon, patient, saw).Select(option => option.Operation.ID))}");
            SetActive(saw);
            Surgery.StartOperation(surgeon, patient, saw, remove!);
        });

        await RunSeconds(20);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Body.GetBodyChildrenOfType(patient, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left),
                Is.Empty, "the amputated arm is still attached.");
        });
    }

    [Test]
    public async Task LegacyClampInternalBleedersUsesTheLimbOperation()
    {
        var (surgeon, patient, _) = await SpawnPair();
        EntityUid arm = default;

        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            arm = Body.GetBodyChildrenOfType(patient, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).First().Id;
            SEntMan.EnsureComponent<IncisionOpenComponent>(arm);
            SEntMan.EnsureComponent<SkinRetractedComponent>(arm);
            SEntMan.EnsureComponent<BleedersClampedComponent>(arm);
            Sites.Recalculate(arm);

            var hemostat = SEntMan.SpawnAttachedTo("Hemostat", coords);
            Assert.That(Hands.TryPickupAnyHand(surgeon, hemostat, checkActionBlocker: false), Is.True);
            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = TargetBodyPart.LeftArm;

            var chosen = new SurgeryStepChosenBuiMsg(SEntMan.GetNetEntity(arm), "WGSurgeryClampInternalBleeders",
                "SurgeryStepClampInternalBleeders", false)
            {
                UiKey = SurgeryUIKey.Key,
                Actor = surgeon,
                Entity = SEntMan.GetNetEntity(patient),
            };
            SEntMan.EventBus.RaiseLocalEvent(patient, chosen);
        });

        await RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<InternalBleedersClampedComponent>(arm), Is.True,
                "the legacy clamp request did not run the limb internal-bleeder operation.");
        });
    }

    [Test]
    public async Task SkeletonCanAttachALimbThroughImpliedAnatomy()
    {
        var map = await CreateTestMap();
        EntityUid skeleton = default;
        EntityUid surgeon = default;
        EntityUid torso = default;
        EntityUid arm = default;

        await Server.WaitAssertion(() =>
        {
            skeleton = SEntMan.SpawnAttachedTo("MobSkeletonPerson", map.GridCoords);
            torso = Body.GetBodyChildrenOfType(skeleton, BodyPartType.Torso).First().Id;
            arm = Body.GetBodyChildrenOfType(skeleton, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).First().Id;
            Standing.Down(skeleton, playSound: false, dropHeldItems: false);

            Assert.That(Body.DetachPart(torso, "left arm", arm), Is.True);
            Assert.That(Sites.HasSkin(torso), Is.False, "the skeleton's torso should not require a skin incision.");

            surgeon = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = TargetBodyPart.Torso;
            Assert.That(Hands.TryPickupAnyHand(surgeon, arm), Is.True);

            var options = Surgery.GetAvailableOperations(surgeon, skeleton, arm);
            Assert.That(options.Any(option => option.Operation.ID.Contains("AttachLeftArm")), Is.True,
                "a skeleton's implied open skin should satisfy the generic incision prerequisites.");
        });
    }

    [Test]
    public async Task DetachedPartOptionsDoNotUseAnInvalidBody()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        EntityUid arm = default;
        EntityUid scalpel = default;

        await Server.WaitAssertion(() =>
        {
            arm = Body.GetBodyChildrenOfType(patient, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).First().Id;
            Assert.That(Body.DetachPart(torso, "left arm", arm), Is.True);
            scalpel = SEntMan.SpawnAttachedTo("Scalpel", SEntMan.GetComponent<TransformComponent>(patient).Coordinates);
            Hands.TryPickupAnyHand(surgeon, scalpel);

            Assert.DoesNotThrow(() => Surgery.GetAvailableOperations(surgeon, arm, scalpel),
                "validating a detached part must not dispatch to a patient-only body.");
        });
    }

    [Test]
    public async Task OrganIncisionIsNotOfferedOnLimbs()
    {
        var (surgeon, patient, torso) = await SpawnPair();

        await Server.WaitAssertion(() =>
        {
            var arm = Body.GetBodyChildrenOfType(patient, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).First().Id;
            SEntMan.EnsureComponent<SkinRetractedComponent>(arm);
            Sites.Recalculate(arm);
            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = TargetBodyPart.LeftArm;

            var scalpel = SEntMan.SpawnAttachedTo("Scalpel", SEntMan.GetComponent<TransformComponent>(patient).Coordinates);
            Assert.That(Surgery.GetAvailableOperations(surgeon, patient, scalpel)
                    .Any(option => option.Operation.ID == "WGInciseOrgans"),
                Is.False, "organ incision belongs on the head or torso, not on a limb.");

            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            Sites.Recalculate(torso);
            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out targeting))
                targeting.Target = TargetBodyPart.Torso;

            Assert.That(Surgery.GetAvailableOperations(surgeon, patient, scalpel)
                    .Any(option => option.Operation.ID == "WGInciseOrgans"),
                Is.True, "organ incision should still be offered on the torso.");
        });
    }

    [Test]
    public async Task OtherPartOperationsAreNotOffered()
    {
        var (_, patient, torso) = await SpawnPair();

        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<RibcageSawedComponent>(torso);
            Sites.Recalculate(torso);

            var prototypes = Server.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>();
            Assert.That(prototypes.TryIndex<SurgicalOperationPrototype>(
                "WGOpWGSurgeryRepairBrain_WGSurgeryStepRepairBrain", out var brain), Is.True);

            Assert.That(Surgery.IsStateAvailable(patient, torso, brain!, TargetBodyPart.Torso), Is.False,
                "a head operation must not be offered on the torso.");
        });
    }

    [Test]
    public async Task SawedBoneInjurySurvivesClosingUntilMended()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        EntityUid saw = default;
        EntityUid cautery = default;
        EntityUid boneGel = default;

        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            saw = SEntMan.SpawnAttachedTo("Saw", coords);
            cautery = SEntMan.SpawnAttachedTo("Cautery", coords);
            boneGel = SEntMan.SpawnAttachedTo("BoneGel", coords);
            Hold(surgeon, saw);

            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
            Sites.Recalculate(torso);
            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = TargetBodyPart.Torso;

            var option = Surgery.GetAvailableOperations(surgeon, patient, saw)
                .FirstOrDefault(option => option.Operation.ID == "WGSawBone");
            Assert.That(option, Is.Not.Null, "sawing the bone should be offered on an open torso.");
            Surgery.StartOperation(surgeon, patient, saw, option!);
        });

        await RunSeconds(10);

        await Server.WaitAssertion(() =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            Assert.That(wounds.GetWounds(torso).Any(wound => wound.Comp.Prototype == "WGWolfmedSawedBoneWound"),
                Is.True, "sawing the bone did not leave its injury on the part.");

            var diagnostics = SEntMan.System<HealthAnalyzerSystem>().BuildWoundDiagnostics(patient);
            Assert.That(diagnostics, Is.Not.Null, "the patient has no wound diagnostics.");
            Assert.That(diagnostics!.Parts.TryGetValue(TargetBodyPart.Torso, out var torsoDiagnostics) &&
                        torsoDiagnostics.VisibleWounds.Any(wound => wound.Prototype == "WGWolfmedSawedBoneWound"),
                Is.True, "the health analyzer does not show the sawed-bone injury.");

            Hold(surgeon, cautery);
            var close = Surgery.GetAvailableOperations(surgeon, patient, cautery)
                .FirstOrDefault(option => option.Operation.ID == "WGMendSkin");
            Assert.That(close, Is.Not.Null, "closing must still be allowed with unfixed bone damage.");
            Surgery.StartOperation(surgeon, patient, cautery, close!);
        });

        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<IncisionOpenComponent>(torso), Is.False, "the skin did not close.");
            Assert.That(SEntMan.HasComponent<SkinRetractedComponent>(torso), Is.False, "the skin did not close.");
            Assert.That(SEntMan.HasComponent<RibcageSawedComponent>(torso), Is.True,
                "closing the skin must not clear unfixed bone damage.");
            Assert.That(SEntMan.System<WoundSystem>().GetWounds(torso)
                    .Any(wound => wound.Comp.Prototype == "WGWolfmedSawedBoneWound"),
                Is.True, "closing the skin must leave the sawed-bone injury on the patient.");

            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
            Sites.Recalculate(torso);
            Hold(surgeon, boneGel);

            var fix = Surgery.GetAvailableOperations(surgeon, patient, boneGel)
                .FirstOrDefault(option => option.Operation.ID == "WGFixBones");
            Assert.That(fix, Is.Not.Null, "mending the bone should be offered once the site is reopened.");
            Surgery.StartOperation(surgeon, patient, boneGel, fix!);
        });

        await RunSeconds(8);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<RibcageSawedComponent>(torso), Is.False,
                "mending the bone should clear the sawed state.");
            Assert.That(SEntMan.System<WoundSystem>().GetWounds(torso)
                    .Any(wound => wound.Comp.Prototype == "WGWolfmedSawedBoneWound"),
                Is.False, "mending the bone should clear the sawed-bone injury.");
        });
    }

    [Test]
    public async Task TendingArmAlsoTendsItsHand()
    {
        var (surgeon, patient, _) = await SpawnPair();
        EntityUid arm = default;
        EntityUid hand = default;
        EntityUid hemostat = default;

        await Server.WaitAssertion(() =>
        {
            arm = Body.GetBodyChildrenOfType(patient, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).First().Id;
            hand = Body.GetBodyChildrenOfType(patient, BodyPartType.Hand, symmetry: BodyPartSymmetry.Left).First().Id;
            var wounds = SEntMan.System<WoundSystem>();
            Assert.That(wounds.CreateOrMergeWound(arm, "SlashWound", 20), Is.Not.Null);
            Assert.That(wounds.CreateOrMergeWound(hand, "SlashWound", 20), Is.Not.Null);

            SEntMan.EnsureComponent<IncisionOpenComponent>(arm);
            SEntMan.EnsureComponent<SkinRetractedComponent>(arm);
            SEntMan.EnsureComponent<BleedersClampedComponent>(arm);
            Sites.Recalculate(arm);
            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = TargetBodyPart.LeftArm;

            hemostat = SEntMan.SpawnAttachedTo("Hemostat",
                SEntMan.GetComponent<TransformComponent>(patient).Coordinates);
            Hold(surgeon, hemostat);

            var option = Surgery.GetAvailableOperations(surgeon, patient, hemostat)
                .FirstOrDefault(option => option.Operation.ID ==
                    "WGOpSurgeryTendWoundsBrute_SurgeryStepRepairBruteTissue");
            Assert.That(option, Is.Not.Null, "tending should be offered on the opened arm.");
            Surgery.StartOperation(surgeon, patient, hemostat, option!);
        });

        await RunSeconds(10);

        await Server.WaitAssertion(() =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            Assert.That(wounds.GetWounds(arm).Any(wound => wound.Comp.Prototype == "SlashWound"), Is.False,
                "the arm's wound was not tended.");
            Assert.That(wounds.GetWounds(hand).Any(wound => wound.Comp.Prototype == "SlashWound"), Is.False,
                "tending the arm did not tend the hand as well.");
        });
    }

    [Test]
    public async Task TendingHandAndFootAlsoTendTheirParentLimbs()
    {
        await TendingPairFrom(BodyPartType.Hand, BodyPartType.Arm, TargetBodyPart.LeftHand, TargetBodyPart.LeftArm);
        await TendingPairFrom(BodyPartType.Foot, BodyPartType.Leg, TargetBodyPart.LeftFoot, TargetBodyPart.LeftLeg);
    }

    private async Task TendingPairFrom(
        BodyPartType selectedType,
        BodyPartType otherType,
        TargetBodyPart selectedZone,
        TargetBodyPart otherZone)
    {
        var (surgeon, patient, _) = await SpawnPair();
        EntityUid selected = default;
        EntityUid other = default;
        EntityUid hemostat = default;

        await Server.WaitAssertion(() =>
        {
            selected = Body.GetBodyChildrenOfType(patient, selectedType, symmetry: BodyPartSymmetry.Left).First().Id;
            other = Body.GetBodyChildrenOfType(patient, otherType, symmetry: BodyPartSymmetry.Left).First().Id;
            var wounds = SEntMan.System<WoundSystem>();
            Assert.That(wounds.CreateOrMergeWound(selected, "SlashWound", 20), Is.Not.Null);
            Assert.That(wounds.CreateOrMergeWound(other, "SlashWound", 20), Is.Not.Null);

            SEntMan.EnsureComponent<IncisionOpenComponent>(selected);
            SEntMan.EnsureComponent<SkinRetractedComponent>(selected);
            SEntMan.EnsureComponent<BleedersClampedComponent>(selected);
            Sites.Recalculate(selected);
            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = selectedZone;

            hemostat = SEntMan.SpawnAttachedTo("Hemostat",
                SEntMan.GetComponent<TransformComponent>(patient).Coordinates);
            Hold(surgeon, hemostat);

            var option = Surgery.GetAvailableOperations(surgeon, patient, hemostat)
                .FirstOrDefault(option => option.Operation.ID ==
                    "WGOpSurgeryTendWoundsBrute_SurgeryStepRepairBruteTissue");
            Assert.That(option, Is.Not.Null, $"tending was not offered on {selectedZone}.");
            Surgery.StartOperation(surgeon, patient, hemostat, option!);
        });

        await RunSeconds(10);

        await Server.WaitAssertion(() =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            Assert.That(wounds.GetWounds(selected).Any(wound => wound.Comp.Prototype == "SlashWound"), Is.False,
                $"the wound on {selectedZone} was not tended.");
            Assert.That(wounds.GetWounds(other).Any(wound => wound.Comp.Prototype == "SlashWound"), Is.False,
                $"tending {selectedZone} did not tend {otherZone} as well.");
        });
    }

    [Test]
    public async Task FractureOperationsFollowReductionOrder()
    {
        var (_, patient, torso) = await SpawnPair();

        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
            Sites.Recalculate(torso);

            var wounds = SEntMan.System<WoundSystem>();
            var wound = wounds.CreateOrMergeWound(torso, "BoneFractureWound", 20);
            Assert.That(wound, Is.Not.Null, "the test could not create a fracture wound.");
            var fracture = SEntMan.EnsureComponent<WoundFractureComponent>(wound!.Value);
            fracture.Grade = FractureGrade.Comminuted;

            var prototypes = Server.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>();
            const string setBone = "WGOpWGSurgeryMendFracture_WGSurgeryStepSetBone";
            const string mend = "WGOpWGSurgeryMendFracture_WGSurgeryStepMendFracture";

            var before = Surgery.GetStateAvailableOperations(patient, torso, TargetBodyPart.Torso)
                .Select(operation => operation.ID)
                .ToList();
            Assert.Multiple(() =>
            {
                Assert.That(before, Does.Contain(setBone), "setting the bone should be available first.");
                Assert.That(before, Does.Not.Contain(mend),
                    "mending the fracture must wait until the bone is set.");
            });

            fracture.Treatment = FractureTreatment.Reduced;
            var after = Surgery.GetStateAvailableOperations(patient, torso, TargetBodyPart.Torso)
                .Select(operation => operation.ID)
                .ToList();
            Assert.Multiple(() =>
            {
                Assert.That(after, Does.Not.Contain(setBone), "a set bone should stop being offered.");
                Assert.That(after, Does.Contain(mend), "mending the fracture should follow reduction.");
            });
        });
    }

    [Test]
    public async Task EmptyCauteryGunDoesNotStartOperation()
    {
        var (surgeon, patient, torso) = await SpawnPair();

        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
            Sites.Recalculate(torso);

            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            var gun = SEntMan.SpawnAttachedTo("WeaponEnergyGun", coords);
            SEntMan.System<BatterySystem>().SetCharge(gun, 0);
            Hold(surgeon, gun);

            var option = Surgery.GetAvailableOperations(surgeon, patient, gun)
                .FirstOrDefault(option => option.Operation.ID == "WGMendSkin");
            Assert.That(option, Is.Not.Null, "the energy gun should still match the cautery operation.");
            Surgery.StartOperation(surgeon, patient, gun, option!);
            Assert.That(SEntMan.HasComponent<Content.Shared.DoAfter.ActiveDoAfterComponent>(surgeon), Is.False,
                "an empty energy gun must be refused before its do-after starts.");
        });
    }

    [Test]
    public async Task WrenchEndoskeletonSecuresRibcageAndAllowsReopening()
    {
        var map = await CreateTestMap();
        EntityUid patient = default, surgeon = default, torso = default;

        await Server.WaitAssertion(() =>
        {
            patient = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            Standing.Down(patient, playSound: false, dropHeldItems: false);
            torso = Body.GetBodyChildrenOfType(patient, BodyPartType.Torso).First().Id;
            surgeon = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = TargetBodyPart.Torso;

            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
            SEntMan.EnsureComponent<RibcageSawedComponent>(torso);
            SEntMan.EnsureComponent<RibcageOpenComponent>(torso);
            Sites.Recalculate(torso);

            var wrench = SEntMan.SpawnAttachedTo("Wrench", map.GridCoords);
            Hold(surgeon, wrench);
            var option = Surgery.GetAvailableOperations(surgeon, patient, wrench)
                .FirstOrDefault(option => option.Operation.ID == "WGWrenchEndoskeleton");
            Assert.That(option, Is.Not.Null, "the mechanical torso should offer endoskeleton wrenching.");
            Surgery.StartOperation(surgeon, patient, wrench, option!);
        });

        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<RibcageOpenComponent>(torso), Is.False,
                "securing the endoskeleton must close the ribcage.");
            Assert.That(SEntMan.HasComponent<RibcageSawedComponent>(torso), Is.True,
                "securing the endoskeleton must keep the ribcage sawed for reopening.");
            Sites.Recalculate(torso);

            var retractor = SEntMan.SpawnAttachedTo("Retractor", map.GridCoords);
            Hold(surgeon, retractor);
            var reopen = Surgery.GetAvailableOperations(surgeon, patient, retractor)
                .FirstOrDefault(option => option.Operation.ID == "WGOpSurgeryOpenRibcage_SurgeryStepPriseOpenBones");
            Assert.That(reopen, Is.Not.Null, "the secured torso should be priseable open again.");
        });
    }

    [Test]
    public async Task DetachedTorsoRejectsGenericCavityInsertion()
    {
        var map = await CreateTestMap();
        EntityUid user = default, torso = default, analyzer = default;
        EntityUid explicitItem = default;

        await Server.WaitAssertion(() =>
        {
            user = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            torso = SEntMan.SpawnAttachedTo("TorsoHuman", map.GridCoords);
            analyzer = SEntMan.SpawnAttachedTo("HandheldHealthAnalyzer", map.GridCoords);
            Assert.That(Hands.TryPickupAnyHand(user, analyzer, checkActionBlocker: false), Is.True);

            var slots = SEntMan.System<ItemSlotsSystem>();
            var slotName = SEntMan.GetComponent<BodyPartComponent>(torso).ContainerName;
            Assert.That(slots.TryGetSlot(torso, slotName, out var slot), Is.True);
            Assert.That(slots.CanInsert(torso, analyzer, user, slot!), Is.True,
                "the explicit surgery insertion API should still accept the item.");

            var coords = SEntMan.GetComponent<TransformComponent>(torso).Coordinates;
            var interact = new InteractUsingEvent(user, analyzer, torso, coords);
            SEntMan.EventBus.RaiseLocalEvent(torso, interact);
            Assert.Multiple(() =>
            {
                Assert.That(interact.Handled, Is.False, "a generic click must not insert into the torso.");
                Assert.That(slot!.HasItem, Is.False, "a generic click must leave the torso cavity empty.");
            });

            var hands = SEntMan.GetComponent<HandsComponent>(user);
            var verbs = new GetVerbsEvent<AlternativeVerb>(user, torso, analyzer, hands,
                canInteract: true, canComplexInteract: true, canAccess: true, extraCategories: new List<VerbCategory>());
            SEntMan.EventBus.RaiseLocalEvent(torso, verbs);
            Assert.That(verbs.Verbs.Any(verb => verb.Category == VerbCategory.Insert), Is.False,
                "the torso must not offer a generic insert verb.");

            explicitItem = SEntMan.SpawnAttachedTo("HandheldHealthAnalyzer", coords);
            Assert.That(slots.TryInsert(torso, slot!, explicitItem, null), Is.True,
                "the explicit surgery insertion API must still fill the cavity.");
            Assert.That(slot!.Item, Is.EqualTo(explicitItem));
        });
    }

    private void Hold(EntityUid surgeon, EntityUid item)
    {
        foreach (var held in Hands.EnumerateHeld(surgeon).ToList())
            SEntMan.DeleteEntity(held);

        Assert.That(Hands.TryPickupAnyHand(surgeon, item, checkActionBlocker: false), Is.True,
            "the surgeon could not hold the tool.");
    }

    private void OpenChest(EntityUid torso)
    {
        SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
        SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
        SEntMan.EnsureComponent<BleedersClampedComponent>(torso);
        SEntMan.EnsureComponent<RibcageSawedComponent>(torso);
        SEntMan.EnsureComponent<RibcageOpenComponent>(torso);
        Sites.Recalculate(torso);
    }

    [Test]
    public async Task CavityInsertionIsExplicitAndDoesNotHijackItemUse()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        EntityUid analyzer = default;

        await Server.WaitAssertion(() =>
        {
            OpenChest(torso);
            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            analyzer = SEntMan.SpawnAttachedTo("HandheldHealthAnalyzer", coords);
            Assert.That(Hands.TryPickupAnyHand(surgeon, analyzer, checkActionBlocker: false), Is.True);

            var interact = new InteractUsingEvent(surgeon, analyzer, patient, coords);
            SEntMan.EventBus.RaiseLocalEvent(patient, interact);
            Assert.That(interact.Handled, Is.False,
                "a health analyzer click must not be taken over by cavity insertion.");

            var option = Surgery.GetAvailableOperations(surgeon, patient, analyzer)
                .FirstOrDefault(option => option.Operation.Kind == SurgicalOperationKind.CavityInsertion);
            Assert.That(option, Is.Not.Null, "the cavity insertion option should still be offered.");
            Surgery.StartOperation(surgeon, patient, analyzer, option!);
        });

        await RunSeconds(10);

        await Server.WaitAssertion(() =>
        {
            var slotName = SEntMan.GetComponent<BodyPartComponent>(torso).ContainerName;
            var slots = SEntMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryGetSlot(torso, slotName, out var slot), Is.True);
            Assert.That(slot!.Item, Is.EqualTo(analyzer), "the explicitly inserted item did not enter the cavity.");

            var remove = Surgery.GetAvailableOperations(surgeon, patient, null)
                .FirstOrDefault(option => option.Operation.Kind == SurgicalOperationKind.CavityRemoval);
            Assert.That(remove, Is.Not.Null, "an empty-handed surgeon must be able to select cavity removal.");
        });
    }

    [Test]
    public async Task CyborgModuleCavityInsertionLeavesGhostCopy()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        EntityUid moduleItem = default;
        EntityUid ghost = default;

        await Server.WaitAssertion(() =>
        {
            OpenChest(torso);
            SEntMan.EnsureComponent<BorgChassisComponent>(surgeon);
            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            moduleItem = SEntMan.SpawnAttachedTo("HandheldHealthAnalyzer", coords);
            SEntMan.EnsureComponent<UnremoveableComponent>(moduleItem);
            Assert.That(Hands.TryPickupAnyHand(surgeon, moduleItem, checkActionBlocker: false), Is.True);

            var option = Surgery.GetAvailableOperations(surgeon, patient, moduleItem)
                .FirstOrDefault(option => option.Operation.Kind == SurgicalOperationKind.CavityInsertion);
            Assert.That(option, Is.Not.Null, "a cyborg module item should offer cavity insertion.");
            Surgery.StartOperation(surgeon, patient, moduleItem, option!);
        });

        await RunSeconds(10);

        await Server.WaitAssertion(() =>
        {
            var slotName = SEntMan.GetComponent<BodyPartComponent>(torso).ContainerName;
            var slots = SEntMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryGetSlot(torso, slotName, out var slot), Is.True);
            Assert.That(slot!.Item, Is.Not.Null, "the cyborg's cavity item was not inserted.");
            ghost = slot.Item!.Value;

            Assert.Multiple(() =>
            {
                Assert.That(ghost, Is.Not.EqualTo(moduleItem), "the module item itself must stay in the cyborg's hand.");
                Assert.That(Hands.IsHolding(surgeon, moduleItem), Is.True);
                Assert.That(SEntMan.HasComponent<WGGhostCavityItemComponent>(ghost), Is.True);
                Assert.That(SEntMan.HasComponent<UnremoveableComponent>(ghost), Is.False);
            });

            var remove = Surgery.GetAvailableOperations(surgeon, patient, moduleItem)
                .FirstOrDefault(option => option.Operation.Kind == SurgicalOperationKind.CavityRemoval);
            Assert.That(remove, Is.Not.Null, "the cavity item should still be removable.");
            Surgery.StartOperation(surgeon, patient, moduleItem, remove!);
        });

        await RunSeconds(10);

        await Server.WaitAssertion(() =>
        {
            var slotName = SEntMan.GetComponent<BodyPartComponent>(torso).ContainerName;
            var slots = SEntMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryGetSlot(torso, slotName, out var slot), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(slot!.HasItem, Is.False, "the ghost copy did not leave the cavity.");
                Assert.That(SEntMan.EntityExists(ghost), Is.False, "the ghost copy was not deleted.");
                Assert.That(Hands.IsHolding(surgeon, moduleItem), Is.True, "the module item left the cyborg's hand.");
            });
        });
    }

    [Test]
    public async Task AdvancedTendWoundsRequiresOperatingComputerResearchAndReplacesBase()
    {
        var (surgeon, patient, torso) = await SpawnPair();
        const string baseOperation = "WGOpSurgeryTendWoundsBrute_SurgeryStepRepairBruteTissue";
        const string advancedOperation = "WGAdvancedTendWoundsBrute";
        EntityUid hemostat = default;

        await Server.WaitAssertion(() =>
        {
            OpenChest(torso);
            var wounds = SEntMan.System<WoundSystem>();
            Assert.That(wounds.CreateOrMergeWound(torso, "SlashWound", 20), Is.Not.Null);

            var coords = SEntMan.GetComponent<TransformComponent>(patient).Coordinates;
            hemostat = SEntMan.SpawnAttachedTo("Hemostat", coords);
            Hold(surgeon, hemostat);

            var before = Surgery.GetAvailableOperations(surgeon, patient, hemostat)
                .Select(option => option.Operation.ID).ToList();
            Assert.That(before, Does.Contain(baseOperation));
            Assert.That(before, Does.Not.Contain(advancedOperation),
                "an unresearched advanced tend operation must stay locked.");

            var server = SEntMan.SpawnAttachedTo("ResearchAndDevelopmentServer", coords.Offset(new System.Numerics.Vector2(2, 0)));
            var computer = SEntMan.SpawnAttachedTo("WGOperatingComputer", coords.Offset(new System.Numerics.Vector2(1, 0)));
            var research = SEntMan.System<ResearchSystem>();
            Assert.That(SEntMan.TryGetComponent<ResearchClientComponent>(computer, out var client), Is.True);
            Assert.That(SEntMan.TryGetComponent<ResearchServerComponent>(server, out var serverComp), Is.True);
            research.RegisterClient(computer, server, client, serverComp);
            research.AddTechnology(server, "WGAdvancedSurgery");

            var computerComp = SEntMan.GetComponent<OperatingComputerComponent>(computer);
            computerComp.Patient = patient;
            var after = Surgery.GetAvailableOperations(surgeon, patient, hemostat)
                .Select(option => option.Operation.ID).ToList();
            Assert.That(after, Does.Contain(advancedOperation));
            Assert.That(after, Does.Not.Contain(baseOperation),
                "the researched advanced tend operation should replace the basic one.");

            // A closed computer window stops refreshing its cached patient; out of range must not keep access.
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetCoordinates(patient, coords.Offset(new System.Numerics.Vector2(10f, 0f)));
            var far = Surgery.GetAvailableOperations(surgeon, patient, hemostat)
                .Select(option => option.Operation.ID).ToList();
            Assert.That(far, Does.Not.Contain(advancedOperation),
                "a stale cached patient must not grant operating-computer research out of range.");
            Assert.That(far, Does.Contain(baseOperation));
            transform.SetCoordinates(patient, coords);

            var baseStep = SEntMan.GetComponent<SurgeryStepComponent>(Surgery.GetSingleton("SurgeryStepRepairBruteTissue")!.Value);
            var advancedStepEnt = Surgery.GetSingleton("WGSurgeryStepAdvancedTendBrute")!.Value;
            var advancedStep = SEntMan.GetComponent<SurgeryStepComponent>(advancedStepEnt);
            var boost = SEntMan.GetComponent<WolfmedSurgeryTendBoostComponent>(advancedStepEnt);
            Assert.Multiple(() =>
            {
                Assert.That(advancedStep.Duration, Is.LessThan(baseStep.Duration), "advanced tending should be faster.");
                Assert.That(boost.StrengthMultiplier, Is.GreaterThan(1f), "advanced tending should close more wound.");
            });

            var option = Surgery.GetAvailableOperations(surgeon, patient, hemostat)
                .First(option => option.Operation.ID == advancedOperation);
            Surgery.StartOperation(surgeon, patient, hemostat, option);
        });

        await RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<WoundSystem>().GetWounds(torso)
                    .Any(wound => wound.Comp.Prototype == "SlashWound"),
                Is.False, "the advanced tend operation did not close the wound.");
        });
    }

    [Test]
    public async Task ExternalChassisWeldDoesNotRequireAnOpenShell()
    {
        var map = await CreateTestMap();
        EntityUid patient = default;
        EntityUid arm = default;

        await Server.WaitAssertion(() =>
        {
            patient = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            Standing.Down(patient, playSound: false, dropHeldItems: false);
            arm = Body.GetBodyChildrenOfType(patient, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).First().Id;
            Assert.That(SEntMan.System<WoundSystem>().CreateOrMergeWound(arm, "WGWolfmedDentWound", 20), Is.Not.Null);

            var surgeon = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            if (SEntMan.TryGetComponent<TargetingComponent>(surgeon, out var targeting))
                targeting.Target = TargetBodyPart.LeftArm;
            var welder = SEntMan.SpawnAttachedTo("Welder", map.GridCoords);
            Hold(surgeon, welder);

            var offered = Surgery.GetAvailableOperations(surgeon, patient, welder)
                .Any(option => option.Operation.ID == "WGOpWGSurgeryWeldChassis_WGSurgeryStepWeldChassis");
            Assert.That(offered, Is.True, "external chassis welding must be available on a closed shell.");
        });
    }

    [Test]
    public async Task DuplicateAndCavityOperationsAreGone()
    {
        var prototypes = Server.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>();

        await Server.WaitAssertion(() =>
        {
            Assert.That(prototypes.HasIndex<SurgicalOperationPrototype>("WGWidenCavity"), Is.False,
                "cavity widening is not part of the current surgery set.");
            Assert.That(prototypes.HasIndex<SurgicalOperationPrototype>("WGCloseCavity"), Is.False,
                "cavity closing is not part of the current surgery set.");

            var duplicateSteps = new[]
            {
                "SurgeryStepSealOrganWound",
                "SurgeryStepSealWounds",
                "SurgeryStepInsertOrgan",
                "SurgeryStepRemoveOrgan",
                "SurgeryStepInsertHeart",
                "SurgeryStepInsertEyes",
                "SurgeryStepInsertLiver",
                "SurgeryStepInsertLungs",
                "SurgeryStepInsertStomach",
                "WGSurgeryStepInsertKidneys",
            };

            foreach (var operation in prototypes.EnumeratePrototypes<SurgicalOperationPrototype>())
            {
                // The generic organ manipulation legitimately runs the shared remove-organ step; only the
                // generated per-surgery operations were duplicates.
                if (!operation.ID.StartsWith("WGOp", StringComparison.Ordinal) || operation.Step is not { } step)
                    continue;

                Assert.That(duplicateSteps, Has.None.EqualTo(step.ToString()),
                    $"{operation.ID} reintroduces a per-surgery duplicate of {step}.");
            }
        });
    }
}
