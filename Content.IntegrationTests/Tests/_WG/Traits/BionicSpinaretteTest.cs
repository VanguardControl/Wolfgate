using System.Linq;
using Content.Server._WG.Traits;
using Content.Shared._WG.Augments;
using Content.Shared.Actions;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Sericulture;
using Content.Shared.Tag;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Traits;

/// <summary>Trait and augment spinarettes grant silk crafting and their tag is removed safely.</summary>
[TestFixture]
public sealed class BionicSpinaretteTest
{
    private static readonly ProtoId<TraitPrototype> SpinaretteTrait = "BionicSpinarette";

    [Test]
    public async Task TraitAndAugmentGrantSilkCrafting()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var tags = server.System<TagSystem>();
            var actions = server.System<SharedActionsSystem>();
            var humanoids = server.System<SharedHumanoidAppearanceSystem>();

            var traitBody = entities.Spawn("MobHuman", map.MapCoords);
            var trait = server.ProtoMan.Index(SpinaretteTrait);
            entities.AddComponents(traitBody, trait.Components, removeExisting: false);

            Assert.That(entities.HasComponent<SericultureComponent>(traitBody));
            Assert.That(entities.HasComponent<WGBionicSpinaretteComponent>(traitBody));
            Assert.That(tags.HasTag(traitBody, "SpiderCraft"));
            Assert.That(HasSericultureAction(traitBody), Is.True);

            entities.RemoveComponent<WGBionicSpinaretteComponent>(traitBody);
            Assert.That(tags.HasTag(traitBody, "SpiderCraft"), Is.False);

            var augmentBody = entities.Spawn("MobHuman", map.MapCoords);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithAugmentImplants(new ProtoId<WGAugmentPrototype>[] { "WGAugmentBionicSpinarette" });
            humanoids.LoadProfile(augmentBody, profile);

            Assert.That(entities.HasComponent<SericultureComponent>(augmentBody));
            Assert.That(entities.HasComponent<WGBionicSpinaretteComponent>(augmentBody));
            Assert.That(tags.HasTag(augmentBody, "SpiderCraft"));
            Assert.That(HasSericultureAction(augmentBody), Is.True);

            var nativeTagBody = entities.Spawn("MobHuman", map.MapCoords);
            tags.AddTag(nativeTagBody, "SpiderCraft");
            entities.AddComponent<WGBionicSpinaretteComponent>(nativeTagBody);
            entities.RemoveComponent<WGBionicSpinaretteComponent>(nativeTagBody);
            Assert.That(tags.HasTag(nativeTagBody, "SpiderCraft"), Is.True,
                "Removing the spinarette must not strip a tag the body already had.");

            bool HasSericultureAction(EntityUid body) =>
                actions.GetActions(body).Any(action =>
                    entities.GetComponent<MetaDataComponent>(action.Id).EntityPrototype?.ID == "ActionSericulture");
        });

        await pair.CleanReturnAsync();
    }
}
