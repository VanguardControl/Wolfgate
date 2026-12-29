#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.InnateOrgans;
using Content.Shared._Mono.Claws.Components;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared.Actions;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.InnateOrgans;

/// <summary>Medium claws and longer cut clothes and do a scalpel's work, and stop once they are clipped.</summary>
[TestFixture]
[TestOf(typeof(WGClawBladeSystem))]
public sealed class ClawBladeTest : WolfmedGameTest
{
    private const string ActionId = "WGActionClawBlade";
    private const string Clothes = "ClothingUniformJumpsuitColorGrey";
    private const string Cloth = "MaterialCloth1";
    private const string Incision = "SurgeryStepOpenIncisionScalpel";

    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    [TestCase("ReptilianSmallClaws", false)]
    [TestCase("ReptilianMediumClaws", true)]
    [TestCase("ReptilianBigClaws", true)]
    [TestCase("ReptilianHugeClaws", true)]
    public async Task OnlyClawsFromMediumUpGetTheAction(string stage, bool cuts)
    {
        var map = await CreateTestMap();
        var lizard = await Grown(map.GridCoords, stage);
        await Server.WaitAssertion(() => Assert.That(HasAction(lizard), Is.EqualTo(cuts)));
    }

    [Test]
    public async Task MediumClawsCutClothesAndSkin()
    {
        var map = await CreateTestMap();
        var lizard = await Grown(map.GridCoords, "ReptilianMediumClaws");
        EntityUid clothes = default;
        await Server.WaitAssertion(() =>
        {
            var claws = Toggle(lizard);
            Assert.That(claws, Is.Not.Null, "the claws weren't held out.");

            var surgery = SEntMan.System<SharedSurgerySystem>();
            var patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var torso = SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(patient, BodyPartType.Torso).Single().Id;
            Assert.That(surgery.CanPerformStep(lizard, patient, torso, surgery.GetSingleton(Incision)!.Value, false), Is.True,
                "the claws are no scalpel.");

            Assert.That(SEntMan.System<SharedMeleeWeaponSystem>().TryGetWeapon(lizard, out var weapon, out _), Is.True);
            Assert.That(weapon, Is.EqualTo(lizard), "the lizard doesn't hit with its own claws.");

            clothes = SEntMan.SpawnAttachedTo(Clothes, map.GridCoords);
            SEntMan.System<SharedInteractionSystem>().InteractUsing(lizard, claws!.Value, clothes, map.GridCoords);
        });

        await RunSeconds(12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(clothes), Is.False, "the clothes weren't cut up.");
            Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(meta => meta.EntityPrototype?.ID == Cloth), Is.True);
            Assert.That(Toggle(lizard), Is.Null, "the claws weren't put away.");
        });
    }

    [Test]
    public async Task ClippedClawsGoAway()
    {
        var map = await CreateTestMap();
        var lizard = await Grown(map.GridCoords, "ReptilianHugeClaws");
        EntityUid claws = default;
        await Server.WaitAssertion(() =>
        {
            claws = Toggle(lizard)!.Value;
            Assert.That(Hands.TryDrop(lizard, claws), Is.False, "the claws were dropped.");
            SEntMan.GetComponent<ClawsComponent>(lizard).ClawStage = "ReptilianSmallClaws";
        });

        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(claws), Is.False);
            Assert.That(HasAction(lizard), Is.False);
        });
    }

    private async Task<EntityUid> Grown(EntityCoordinates at, string stage)
    {
        EntityUid lizard = default;
        await Server.WaitPost(() =>
        {
            lizard = SEntMan.SpawnAttachedTo("MobReptilian", at);
            SEntMan.GetComponent<ClawsComponent>(lizard).ClawStage = stage;
        });
        await RunSeconds(3);
        return lizard;
    }

    /// <summary>Uses the action and returns what is in the hand after it.</summary>
    private EntityUid? Toggle(EntityUid lizard)
    {
        var host = SEntMan.GetComponent<WGClawBladeHostComponent>(lizard);
        Assert.That(SEntMan.System<WGClawBladeSystem>().TryToggle((lizard, host)), Is.True);
        return host.Blade is { } blade && Hands.IsHolding(lizard, blade, out _) ? blade : null;
    }

    private bool HasAction(EntityUid uid)
    {
        return SEntMan.System<SharedActionsSystem>().GetActions(uid)
            .Any(action => SEntMan.GetComponent<MetaDataComponent>(action.Id).EntityPrototype?.ID == ActionId);
    }
}
