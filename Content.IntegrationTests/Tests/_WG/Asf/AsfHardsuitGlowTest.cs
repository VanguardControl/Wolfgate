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
    public async Task WornSuitGlows(string species, string cut)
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
            foreach (var state in new[] { "equipped-OUTERCLOTHING", "off-equipped-HELMET" })
            {
                Assert.That(layers.Any(l => l.State.Name == state + cut), $"{species} isn't drawn in {state + cut}.");
                var glow = layers.FirstOrDefault(l => l.State.Name == $"{state}-glow{cut}");
                Assert.That(glow, Is.Not.Null, $"{species} has no lit parts for {state}.");
                Assert.That(glow!.ShaderPrototype?.Id, Is.EqualTo("unshaded"), "The lit parts go dark with the room.");
            }
        });
    }
}
