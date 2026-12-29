using System.Linq;
using Content.Shared._Mono.PersonalShield;
using Content.Shared._WG.ArmorSpecialization;
using Content.Shared.Armor;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Store;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Asf;

/// <summary>Checks the ASF hardsuits: their armour budget, their helmets and who starts in one. The Aegis' shield is in WGEnergyShieldTest.</summary>
[TestFixture]
public sealed class AsfHardsuitTest
{
    private const string Pathfinder = "WGAsfClothingOuterHardsuitPathfinder";
    private const string Aegis = "WGAsfClothingOuterHardsuitAegis";

    private static readonly string[] Brute = ["Blunt", "Slash", "Piercing", "Heat"];

    private static readonly ProtoId<LoadoutPrototype> SuitLoadout = "WGAsfLoadoutHardsuitPathfinder";
    private static readonly ProtoId<LoadoutGroupPrototype>[] SuitGroups = ["WGAsfOuter", "WGAsfOuterEnforcer"];

    /// <summary>The Pathfinder spends the T2 budget; the Aegis stays off the T3 one because its shield is the rest of it.</summary>
    [Test]
    [TestCase(Pathfinder, 2.5f, true)]
    [TestCase(Aegis, 2.55f, false)]
    public async Task SuitKeepsToItsBudget(string id, float budget, bool lined)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var proto = prototypes.Index<EntityPrototype>(id);
            Assert.That(proto.TryComp<ArmorComponent>(out var armor, factory), Is.True);
            var taken = Brute.Sum(type => armor!.Modifiers.Coefficients[type]);
            Assert.That(taken, Is.EqualTo(budget).Within(0.001f), $"{id} is off its armour budget (Docs/_WG/ArmorBalance).");
            Assert.That(proto.HasComp<WGBlastLinerComponent>(factory), Is.EqualTo(lined));
            Assert.That(proto.HasComp<PersonalShieldComponent>(factory), Is.EqualTo(!lined), "One headline a suit: the liner or the shield.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    [TestCase(Pathfinder, "WGAsfClothingHeadHelmetHardsuitPathfinder")]
    [TestCase(Aegis, "WGAsfClothingHeadHelmetHardsuitAegis")]
    public async Task HelmetComesUp(string id, string helmet)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();

        await server.WaitAssertion(() =>
        {
            var human = Wear(entities, id, out var suit);
            entities.EventBus.RaiseLocalEvent(suit, new ToggleClothingEvent { Performer = human });
            Assert.That(inventory.TryGetSlotEntity(human, "head", out var worn), Is.True, "The helmet should come up.");
            Assert.That(entities.GetComponent<MetaDataComponent>(worn!.Value).EntityPrototype?.ID, Is.EqualTo(helmet));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Pathfinders and Wardens can start in the suit, and nothing hands out the retired modsuits any more.</summary>
    [Test]
    public async Task SuitsReplacedTheModsuits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            foreach (var group in SuitGroups)
            {
                Assert.That(prototypes.Index(group).Loadouts, Does.Contain(SuitLoadout), $"{group} should offer the hardsuit.");
            }

            var sold = prototypes.EnumeratePrototypes<ListingPrototype>()
                .Select(listing => listing.ProductEntity?.Id)
                .Where(product => product != null)
                .ToHashSet();
            Assert.That(sold, Is.SupersetOf(new[] { Pathfinder, Aegis }));
            Assert.That(sold.Where(product => product!.StartsWith("WGAsfClothingModsuit")), Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid Wear(IEntityManager entities, string id, out EntityUid suit)
    {
        entities.System<SharedMapSystem>().CreateMap(out var mapId);
        var coords = new MapCoordinates(0, 0, mapId);
        var human = entities.Spawn("MobHuman", coords);
        suit = entities.Spawn(id, coords);
        Assert.That(entities.System<InventorySystem>().TryEquip(human, suit, "outerClothing", silent: true, force: true), Is.True);
        return human;
    }
}
