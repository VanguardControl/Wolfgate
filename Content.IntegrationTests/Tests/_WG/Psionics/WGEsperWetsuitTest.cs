using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Clothing;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Gags;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Clothing;
using Content.Shared.Examine;
using Content.Shared.Foldable;
using Content.Shared.Inventory;
using Content.Shared.VendingMachines;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

[TestFixture]
[TestOf(typeof(WGEsperWetsuitSystem))]
public sealed class WGEsperWetsuitTest
{
    [Test]
    public async Task UnzipWhileWornChangesOnlyChestCoverage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var ents = server.EntMan;
        var folds = server.System<FoldableSystem>();
        var inventory = server.System<InventorySystem>();
        var coverage = server.System<GenitalCoverageSystem>();

        await server.WaitAssertion(() =>
        {
            var position = new MapCoordinates(Vector2.Zero, map.MapId);
            var wearer = ents.Spawn("MobHuman", position);
            foreach (var name in new[] { "Sounding", "Current", "Mantle", "Astral", "Riptide", "Nacre" })
            {
                var item = ents.Spawn($"WGClothingUniformJumpsuitEsper{name}", position);
                Assert.That(ents.HasComponent<WGEsperWetsuitComponent>(item), Is.True, name);
                var fold = ents.GetComponent<FoldableComponent>(item);
                Assert.That(inventory.TryEquip(wearer, item, "jumpsuit", silent: true, force: true), Is.True, name);
                Assert.That(folds.IsFolded(item), Is.False);
                Assert.That(coverage.GetItemRegions(item), Is.EqualTo(GenitalRegion.All));

                Assert.That(folds.TryToggleFold(item, fold), Is.True, name);
                Assert.That(coverage.GetItemRegions(item), Is.EqualTo(GenitalRegion.Groin));
                Assert.That(coverage.IsRegionCoveredByClothing(wearer, GenitalRegion.Chest), Is.False);
                Assert.That(coverage.IsRegionCoveredByClothing(wearer, GenitalRegion.Groin), Is.True);

                Assert.That(folds.TryToggleFold(item, fold), Is.True, name);
                Assert.That(coverage.GetItemRegions(item), Is.EqualTo(GenitalRegion.All));
                Assert.That(coverage.IsRegionCoveredByClothing(wearer, GenitalRegion.Chest), Is.True);
                Assert.That(inventory.TryUnequip(wearer, "jumpsuit", silent: true, force: true), Is.True);
                ents.DeleteEntity(item);
            }
            ents.DeleteEntity(wearer);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The ASF drobe offers its colour picker for every Esper suit, glove and boot it sells.</summary>
    [Test]
    public async Task DrobeLetsTheBuyerChooseTheColour()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.Index<EntityPrototype>("WGAsfDrobe")
                .TryComp<VendingMachineComponent>(out var vendor, server.EntMan.ComponentFactory), Is.True);
            Assert.That(vendor!.CanRecolor, Is.True);

            var stock = server.ProtoMan.Index<VendingMachineInventoryPrototype>(vendor.PackPrototypeId).StartingInventory.Keys
                .Where(id => id.StartsWith("WGClothing") && id.Contains("Esper")).ToArray();
            Assert.That(stock, Is.Not.Empty);
            foreach (var id in stock)
                Assert.That(server.System<SharedWGGagsSystem>().DefaultColors(new EntProtoId(id)), Is.Not.Null, id);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The ASF's suits climb five percent at a time. A suit made for anybody else stands on one of the same steps.</summary>
    [Test]
    public async Task EverySuitStandsOnAStepOfFivePercent()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var ladder = new[] { "Sounding", "Current", "Mantle", "Riptide", "Nacre", "Astral" };
            var suits = server.ProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(proto => proto.HasComp<WGEsperWetsuitComponent>(server.EntMan.ComponentFactory) && !pair.IsTestPrototype(proto))
                .ToDictionary(proto => proto.ID, proto => proto.TryComp<WGEsperWetsuitComponent>(out var suit, server.EntMan.ComponentFactory) ? suit.FocusBonus : 0f);

            Assert.Multiple(() =>
            {
                for (var step = 0; step < ladder.Length; step++)
                    Assert.That(suits[$"WGClothingUniformJumpsuitEsper{ladder[step]}"], Is.EqualTo((step + 1) * 0.05f).Within(0.001f), ladder[step]);

                foreach (var (id, bonus) in suits)
                    Assert.That(Enumerable.Range(1, ladder.Length).Any(step => MathHelper.CloseTo(step * 0.05f, bonus, 0.001f)), $"{id} gives {bonus:P0}.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A suit says what it does, does it while it is worn, and adds to the Undertow's own speed.</summary>
    [Test]
    public async Task ASuitBringsFocusBackFaster()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var ents = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var clothing = server.System<WGEsperClothingSystem>();
        var inventory = server.System<InventorySystem>();
        var examine = server.System<ExamineSystemShared>();
        Entity<WGPsionComponent> esper = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var position = new MapCoordinates(new Vector2(400f, 400f), map.MapId);
            esper = psionics.MakePsion(ents.Spawn("MobHuman", position), 6, "WGPsionicHush").Value;
            Assert.That(clothing.FocusFactor(esper), Is.EqualTo(1f), "Focus came back faster without a suit.");
            Assert.That(psionics.BeginStill(esper));
        });
        await PoolManager.WaitUntil(server, () => esper.Comp.DrawRate > 0f);
        var bare = esper.Comp.DrawRate;

        await server.WaitAssertion(() =>
        {
            foreach (var (name, percent) in new[] { ("Sounding", 5), ("Current", 10), ("Mantle", 15), ("Astral", 30), ("Riptide", 20), ("Nacre", 25) })
            {
                inventory.TryUnequip(esper, "jumpsuit", silent: true, force: true);
                var item = ents.Spawn($"WGClothingUniformJumpsuitEsper{name}", new MapCoordinates(new Vector2(400f, 400f), map.MapId));
                Assert.That(inventory.TryEquip(esper, item, "jumpsuit", silent: true, force: true), name);
                Assert.That(clothing.FocusFactor(esper), Is.EqualTo(1f + percent / 100f).Within(0.001f), name);
                Assert.That(examine.GetExamineText(item, esper).ToMarkup(), Does.Contain($"{percent}%"), name);
            }

            // The Nacre stays on.
            psionics.SetHolds(esper, 1);
        });
        await PoolManager.WaitUntil(server, () => MathHelper.CloseTo(esper.Comp.DrawRate, bare * 1.25f, 0.001f));

        await server.WaitAssertion(() =>
        {
            Assert.That(psionics.TryCast(esper, WGPsionicUndertowSystem.Sink, null, null), "They couldn't sink.");
            if (!esper.Comp.Still)
                Assert.That(psionics.BeginStill(esper), "They couldn't be still down there.");
        });
        var sunk = server.CfgMan.GetCVar(WGPsionicsCVars.DrawSunk);
        await PoolManager.WaitUntil(server, () => MathHelper.CloseTo(esper.Comp.DrawRate, bare * sunk * 1.25f, 0.001f));

        await server.WaitPost(() => ents.DeleteEntity(esper));
        await pair.CleanReturnAsync();
    }

    /// <summary>Riptide and Nacre follow the light of the Esper in them. Nobody latent is given away, and a dyed suit keeps its dye.</summary>
    [Test]
    public async Task ResearchSetsTakeOnTheirEspersLight()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var ents = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var inventory = server.System<InventorySystem>();
        var violet = Color.FromHex("#C17BFF");
        Entity<WGPsionComponent> esper = default;
        Entity<WGPsionComponent> latent = default;
        var lit = new List<EntityUid>();
        var dark = new List<EntityUid>();

        EntityUid Wear(EntityUid who, string id, string slot)
        {
            var item = ents.Spawn(id, ents.System<SharedTransformSystem>().GetMapCoordinates(who));
            Assert.That(inventory.TryEquip(who, item, slot, silent: true, force: true), id);
            return item;
        }

        bool All(List<EntityUid> pieces, Color colour) => pieces.All(piece => ents.GetComponent<WGGagsComponent>(piece).Colors[0] == colour);

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            esper = psionics.MakePsion(ents.Spawn("MobHuman", new MapCoordinates(new Vector2(400f, 400f), map.MapId)), 1, "WGPsionicHush").Value;
            latent = psionics.MakePsion(ents.Spawn("MobHuman", new MapCoordinates(new Vector2(403f, 400f), map.MapId))).Value;
            var dyed = psionics.MakePsion(ents.Spawn("MobHuman", new MapCoordinates(new Vector2(406f, 400f), map.MapId)), 1, "WGPsionicHush").Value;
            esper.Comp.Colour = Color.Orange;
            latent.Comp.Colour = Color.Orange;
            dyed.Comp.Colour = Color.Orange;

            lit.Add(Wear(esper, "WGClothingUniformJumpsuitEsperRiptide", "jumpsuit"));
            lit.Add(Wear(esper, "WGClothingHandsEsperNacre", "gloves"));
            lit.Add(Wear(esper, "WGClothingShoesEsperRiptide", "shoes"));
            dark.Add(Wear(latent, "WGClothingUniformJumpsuitEsperNacre", "jumpsuit"));
            dark.Add(Wear(latent, "WGClothingHandsEsperRiptide", "gloves"));
            dark.Add(Wear(latent, "WGClothingShoesEsperNacre", "shoes"));
            dark.Add(Wear(dyed, "WGClothingUniformJumpsuitEsperSounding", "jumpsuit"));
            Assert.That(All(lit, violet) && All(dark, violet), "They don't start out violet.");
        });
        await PoolManager.WaitUntil(server, () => All(lit, Color.Orange));

        // By the time it has followed a second colour, everybody has had a turn.
        await server.WaitPost(() => esper.Comp.Colour = Color.Teal);
        await PoolManager.WaitUntil(server, () => All(lit, Color.Teal));

        await server.WaitAssertion(() =>
        {
            Assert.That(All(dark, violet), "A latent was given away, or a dyed suit lost its dye.");

            // Off again, it keeps the last light it had.
            Assert.That(inventory.TryUnequip(esper, "jumpsuit", silent: true, force: true));
            Assert.That(All(lit, Color.Teal));
        });

        // Waking up is enough: a latent's own things light with them.
        await server.WaitPost(() => psionics.MakePsion(latent, 1, "WGPsionicHush"));
        await PoolManager.WaitUntil(server, () => All(dark.Take(3).ToList(), Color.Orange));
        await pair.CleanReturnAsync();
    }
}
