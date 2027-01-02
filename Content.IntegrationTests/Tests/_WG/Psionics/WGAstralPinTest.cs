#nullable enable
using System.Linq;
using Content.Server._Mono.Persistence;
using Content.Server._WG.Cleanup;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.TidyMagnet;
using Content.Server.Database;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>An Astral pin becomes the first Esper's who is strong enough for it, and comes back with them every round.</summary>
[TestFixture]
[TestOf(typeof(WGAstralPinSystem))]
public sealed class WGAstralPinTest
{
    private const string Pin = "WGEsperAstralPin";

    /// <summary>Left on a floor, a pin or a certificate is still there when its owner comes back for it.</summary>
    [Test]
    public async Task NobodyTidiesAwayAPinOrACertificate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var magnets = server.System<WGTidyMagnetSystem>();
            foreach (var proto in new[] { Pin, "WGEsperCertificate" })
            {
                var item = server.EntMan.SpawnAttachedTo(proto, map.GridCoords);
                Assert.That(magnets.JudgeBy(WGLitterCleanupSystem.Rules, item).Action, Is.EqualTo(WGTidyAction.Leave), proto);
                Assert.That(magnets.JudgeBy("WGTidyMagnetRules", item).Action, Is.EqualTo(WGTidyAction.Pile), proto);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task APinBindsToAnEsperAtTheTopAndNobodyElse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        var inventory = server.System<InventorySystem>();
        var persistence = server.System<WGPsionicPersistenceSystem>();
        EntityUid esper = default;
        WGPsionComponent psion = default!;

        await server.WaitAssertion(() =>
        {
            esper = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var other = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var pin = entMan.SpawnAttachedTo(Pin, map.GridCoords);
            psion = psionics.MakePsion(esper, 5, "WGPsionicHush")!.Value.Comp;
            persistence.SetCharacter(esper, 12);

            Assert.That(inventory.TryEquip(esper, pin, "neck"));
            Assert.That(psion.Astral, Is.False, "level 5 was enough.");
            Assert.That(inventory.TryUnequip(esper, "neck"));

            psionics.MakePsion(esper, 6);
            Assert.That(inventory.TryEquip(esper, pin, "neck"));
            Assert.That(psion.Astral, "it didn't take.");
            Assert.That(Pins(), Is.EqualTo(1), "being Astral brought a second pin.");
            Assert.That(inventory.TryUnequip(esper, "neck"));

            psionics.MakePsion(other, 6, "WGPsionicHush");
            Assert.That(inventory.TryEquip(other, pin, "neck"), Is.False, "somebody else put it on.");
            Assert.That(inventory.TryEquip(esper, pin, "neck"), "it doesn't know them any more.");

            // As a deposit box keeps it.
            var store = server.System<PersistentProfileSystem>();
            Assert.That(store.TrySerializeEntity(pin, out var data));
            Assert.That(store.TryDeserializeEntity(data, out var stored));
            server.System<SharedTransformSystem>().SetCoordinates(stored, map.GridCoords);
            Assert.That(inventory.TryEquip(other, stored, "neck"), Is.False, "it forgot in a deposit box whose it is.");
            psionics.SetAstral((esper, psion), false);
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Pins(), Is.Zero, "somebody who isn't Astral kept the pin.");

            // The next round: a new body, and the record that says they are Astral.
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            persistence.SetCharacter(body, 13);
            persistence.Apply(body, new WolfgatePsion { ProfileId = 13, Rank = 6, PrimaryDiscipline = "WGPsionicHush", Colour = "#6FB6FF", Astral = true });
            Assert.That(inventory.TryGetSlotEntity(body, "neck", out var worn));
            Assert.That(entMan.GetComponent<MetaDataComponent>(worn!.Value).EntityPrototype?.ID, Is.EqualTo(Pin), "it didn't come back with them.");
            Assert.That(inventory.TryEquip(esper, worn.Value, "neck", force: false), Is.False);
        });
        await pair.CleanReturnAsync();
        return;

        int Pins() => entMan.EntityQuery<WGAstralPinComponent>().Count();
    }

    /// <summary>A ship sleeps while nobody is near, and a pin aboard with it. It is still theirs, and goes once they aren't Astral.</summary>
    [Test]
    public async Task APinThatSleepsIsStillTheirs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        EntityUid pin = default;
        Entity<WGPsionComponent> esper = default;

        await server.WaitAssertion(() =>
        {
            esper = psionics.MakePsion(entMan.SpawnAttachedTo("MobHuman", map.GridCoords), 6, "WGPsionicHush")!.Value;
            psionics.SetAstral(esper, true);
            Assert.That(server.System<InventorySystem>().TryUnequip(esper, "neck", out var worn));
            pin = worn!.Value;
            server.System<MetaDataSystem>().SetEntityPaused(pin, true);

            var again = new WGPsionAstralEvent(esper, true);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref again);
            Assert.That(entMan.EntityQuery<WGAstralPinComponent>(true).Count(), Is.EqualTo(1), "they were given a second pin.");
            psionics.SetAstral(esper, false);
        });

        await pair.RunTicksSync(2);
        Assert.That(entMan.EntityExists(pin), Is.False, "somebody who isn't Astral kept the pin.");
        await pair.CleanReturnAsync();
    }
}
