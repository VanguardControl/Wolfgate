using System.Linq;
using Content.Client._WG.Gags;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Asf;

/// <summary>Checks the lit parts of a worn ASF hardsuit are drawn unshaded, and that a species with its own cut gets its own lit parts.</summary>
[TestOf(typeof(WGGlowPartnerLayersSystem))]
public sealed class AsfHardsuitGlowTest : InteractionTest
{
    [TestCase("MobHuman", "")]
    [TestCase("MobVox", "-vox")]
    [TestCase("MobVulpkanin", "", "-vulpkanin")]
    [TestCase("MobReptilian", "", "-reptilian")]
    public async Task WornSuitGlows(string species, string cut, string helmetCut = null)
    {
        var body = ToServer(await SpawnTarget(species));
        var suit = ToServer(await SpawnTarget("WGAsfClothingOuterHardsuitPathfinder"));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(body, suit, "outerClothing", force: true), "The suit doesn't go on.");
            SEntMan.EventBus.RaiseLocalEvent(suit, new ToggleClothingEvent { Performer = body });
        });
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var layers = CEntMan.GetComponent<SpriteComponent>(ToClient(body)).AllLayers.OfType<SpriteComponent.Layer>().ToList();
            foreach (var (state, own) in new[] { ("equipped-OUTERCLOTHING", cut), ("off-equipped-HELMET", helmetCut ?? cut) })
            {
                Assert.That(layers.Any(l => l.State.Name == state + own), $"{species} isn't drawn in {state + own}.");
                var glow = layers.FirstOrDefault(l => l.State.Name == $"{state}-glow{own}");
                Assert.That(glow, Is.Not.Null, $"{species} has no lit parts for {state}.");
                // Digitigrade legs reshape clothes, with an unlit shader of their own.
                Assert.That(glow!.ShaderPrototype?.Id, Is.EqualTo("unshaded").Or.EqualTo("WGMarkingGlowDisplaced"), "The lit parts go dark with the room.");
            }
        });
    }
}
