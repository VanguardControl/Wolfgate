using System.Linq;
using System.Numerics;
using Content.Server._WG.Proteans;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>The harness and weave a Protean grows, and the plates it learns and shifts between.</summary>
[TestFixture]
[TestOf(typeof(WGProteanHarnessSystem))]
public sealed class ProteanHarnessTest
{
    private const string Protean = "MobWGProtean";
    private static readonly ProtoId<ModPatternPrototype> Standard = "WGPatternStandard";
    private static readonly ProtoId<ModPatternPrototype> Engineer = "WGPatternEngineer";
    private static readonly ProtoId<ModPatternPrototype> Security = "WGPatternSecurity";

    /// <summary>It grows both, neither comes off, and the seed powers the suit.</summary>
    [Test]
    public async Task GrowsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var harnesses = entities.System<WGProteanHarnessSystem>();
        var inventory = entities.System<InventorySystem>();
        EntityUid mob = default, human = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var harness = harnesses.GetHarness(mob);
            Assert.That(harness, Is.Not.Null, "it should grow a harness");
            var stock = entities.GetComponent<StorageComponent>(harness!.Value.Owner).Container.ContainedEntities;
            Assert.That(stock, Has.Count.EqualTo(1), "it should come with one stack of steel");
            Assert.That(entities.System<SharedStackSystem>().GetCount(stock[0]), Is.EqualTo(10));
            Assert.That(inventory.TryGetSlotEntity(mob, "jumpsuit", out var weave) && entities.HasComponent<WGProteanWeaveComponent>(weave),
                "it should grow a weave");

            Assert.Multiple(() =>
            {
                Assert.That(inventory.TryUnequip(human, mob, "back", silent: true), Is.False, "nobody can strip the harness");
                Assert.That(inventory.TryUnequip(mob, "back", silent: true), Is.False, "not even the Protean");
                Assert.That(inventory.TryUnequip(mob, "jumpsuit", silent: true), Is.False);
                Assert.That(entities.System<ModSuitSystem>().GetBattery((harness!.Value.Owner, harness.Value.Comp2))?.Owner,
                    Is.EqualTo(entities.System<WGNanomassSystem>().GetSeed(mob)?.Owner), "the suit should run on the seed");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The bag a job hands out is emptied into the harness that takes its place.</summary>
    [Test]
    public async Task JobBagTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        EntityUid mob = default, bag = default, wrench = default;

        await server.WaitAssertion(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            bag = entities.SpawnAttachedTo("ClothingBackpack", map.GridCoords);
            wrench = entities.SpawnAttachedTo("Wrench", map.GridCoords);
            Assert.That(entities.System<SharedStorageSystem>().Insert(bag, wrench, out _, playSound: false));
            Assert.That(entities.System<InventorySystem>().TryEquip(mob, bag, "back", silent: true, force: true));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob);
            Assert.That(harness, Is.Not.Null, "the bag should give way to the harness");
            Assert.Multiple(() =>
            {
                Assert.That(entities.Deleted(bag), "the empty bag should go");
                Assert.That(entities.System<SharedContainerSystem>().TryGetContainingContainer(wrench, out var holder)
                            && holder.Owner == harness!.Value.Owner, "its contents should be in the harness");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A loadout forces gear on past the refusal; the hardsuit comes off once the harness grows.</summary>
    [Test]
    public async Task LoadoutHardsuitTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        EntityUid mob = default, suit = default;

        await server.WaitAssertion(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            suit = entities.SpawnAttachedTo("ClothingOuterHardsuitBasic", map.GridCoords);
            Assert.That(inventory.TryEquip(mob, suit, "outerClothing", silent: true, force: true), "the test needs the hardsuit forced on");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob);
            Assert.That(harness, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(inventory.TryGetSlotEntity(mob, "outerClothing", out _), Is.False, "the hardsuit should come off");
                Assert.That(entities.Deleted(suit), Is.False, "the hardsuit should be kept");
                Assert.That(!entities.System<SharedContainerSystem>().TryGetContainingContainer(suit, out var holder)
                            || holder.Owner == harness!.Value.Owner, "the hardsuit should be in the harness or on the floor");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Forcing the harness off (a polymorph, an admin outfit) keeps its modules and contents, and a weave forced off
    /// goes rather than lying about. Both regrow.
    /// </summary>
    [Test]
    public async Task ForcedOffTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var harnesses = entities.System<WGProteanHarnessSystem>();
        var modSuit = entities.System<ModSuitSystem>();
        var containers = entities.System<SharedContainerSystem>();
        EntityUid mob = default, harness = default, weave = default, module = default, wrench = default;

        await server.WaitPost(() => mob = entities.SpawnAttachedTo(Protean, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var grown = harnesses.GetHarness(mob)!.Value;
            Entity<ModSuitComponent> suit = (grown.Owner, grown.Comp2);
            harness = grown.Owner;

            module = entities.SpawnAttachedTo("ModsuitModuleGps", map.GridCoords);
            Assert.That(modSuit.TryInstallModule(suit, module, null), "the test needs a removable module installed");
            wrench = entities.SpawnAttachedTo("Wrench", map.GridCoords);
            Assert.That(entities.System<SharedStorageSystem>().Insert(harness, wrench, out _, playSound: false));
            Assert.That(modSuit.TryDeployPart(suit, "head", null, silent: true), "the test needs a plate out");
            Assert.That(inventory.TryGetSlotEntity(mob, "jumpsuit", out var worn));
            weave = worn!.Value;

            Assert.That(inventory.TryUnequip(mob, "back", silent: true, force: true));
            Assert.That(inventory.TryUnequip(mob, "jumpsuit", silent: true, force: true));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.Deleted(harness), "the old harness should go");
                Assert.That(entities.Deleted(weave), "a weave forced off should go");
                Assert.That(!entities.Deleted(module) && !containers.IsEntityInContainer(module), "the module should fall out");
                Assert.That(!entities.Deleted(wrench) && !containers.IsEntityInContainer(wrench), "the harness's contents should fall out");
                Assert.That(inventory.TryGetSlotEntity(mob, "head", out _), Is.False, "the plate should go with the harness");
                Assert.That(harnesses.GetHarness(mob)?.Owner, Is.Not.Null.And.Not.EqualTo(harness), "a new harness should grow");
                Assert.That(entities.GetComponent<StorageComponent>(harnesses.GetHarness(mob)!.Value.Owner).Container.ContainedEntities,
                    Is.Empty, "a harness that grows back should bring no more steel");
                Assert.That(inventory.TryGetSlotEntity(mob, "jumpsuit", out var regrown)
                            && regrown != weave
                            && entities.HasComponent<WGProteanWeaveComponent>(regrown), "a new weave should grow");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Collapsing empties the harness's storage beside the seed and keeps its modules; standing up brings no new steel.</summary>
    [Test]
    public async Task CollapseSpillsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var harnesses = entities.System<WGProteanHarnessSystem>();
        var containers = entities.System<SharedContainerSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid mob = default, module = default, wrench = default;

        await server.WaitPost(() => mob = entities.SpawnAttachedTo(Protean, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var harness = harnesses.GetHarness(mob)!.Value;
            module = entities.SpawnAttachedTo("ModsuitModuleGps", map.GridCoords);
            Assert.That(entities.System<ModSuitSystem>().TryInstallModule((harness.Owner, harness.Comp2), module, null), "the test needs a module installed");
            wrench = entities.SpawnAttachedTo("Wrench", map.GridCoords);
            Assert.That(entities.System<SharedStorageSystem>().Insert(harness.Owner, wrench, out _, playSound: false));

            var seed = nanomass.GetSeed(mob)!.Value.Owner;
            entities.GetComponent<WGProteanSeedComponent>(seed).ReformTime = TimeSpan.FromSeconds(1);
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));
            Assert.Multiple(() =>
            {
                Assert.That(containers.IsEntityInContainer(wrench), Is.False, "what the harness carried should land on the floor");
                Assert.That(containers.IsEntityInContainer(module), Is.True, "the modules should stay in");
                Assert.That(entities.GetComponent<TransformComponent>(wrench).Coordinates.TryDistance(entities,
                    entities.GetComponent<TransformComponent>(seed).Coordinates, out var distance) && distance < 1f, "it should land by the seed");
            });
            nanomass.SetMass(mob, 40f);
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob), Is.False);
            Assert.That(entities.GetComponent<StorageComponent>(harnesses.GetHarness(mob)!.Value.Owner).Container.ContainedEntities, Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Someone else can go through a cuffed Protean's harness over six seconds: its storage opens and stays open beside
    /// them, and closes when the cuffs come off or they walk away. An uncuffed one can't be searched.
    /// </summary>
    [Test]
    public async Task SearchCuffedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var harnesses = entities.System<WGProteanHarnessSystem>();
        var cuffing = entities.System<SharedCuffableSystem>();
        var ui = entities.System<SharedUserInterfaceSystem>();
        var text = server.ResolveDependency<ILocalizationManager>().GetString("wg-protean-harness-search-verb");
        EntityUid mob = default, human = default, harness = default, cuffs = default;
        Entity<WGProteanPatternsComponent> ent = default;

        bool IsOpen() => ui.IsUiOpen(harness, StorageComponent.StorageUiKey.Key, human);
        bool Offered() => entities.System<SharedVerbSystem>().GetLocalVerbs(mob, human, typeof(Verb)).Any(v => v.Text == text);

        await server.WaitPost(() =>
        {
            // Side by side: two mobs on one spot push apart, and moving breaks the search.
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = -1; x <= 8; x++)
                entities.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), new Tile(plating));
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            human = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            entities.System<SharedGodmodeSystem>().EnableGodmode(human);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            ent = (mob, entities.GetComponent<WGProteanPatternsComponent>(mob));
            harness = harnesses.GetHarness(mob)!.Value.Owner;
            Assert.That(Offered(), Is.False, "a free Protean can't be searched");
            Assert.That(harnesses.StartSearch(ent, human), Is.False);

            cuffs = entities.SpawnAttachedTo("Handcuffs", map.GridCoords);
            Assert.That(cuffing.TryAddNewCuffs(mob, human, cuffs), Is.True, "the test needs a cuffed Protean");
            Assert.That(Offered(), Is.True, "a cuffed Protean's harness should offer a search");
            Assert.That(harnesses.StartSearch(ent, human), Is.True);
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() => Assert.That(IsOpen(), Is.False, "the search should take six seconds"));
        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(IsOpen(), Is.True, "the harness should open, and stay open");
            var steel = entities.GetComponent<StorageComponent>(harness).Container.ContainedEntities[0];
            Assert.That(entities.System<SharedInteractionSystem>().InRangeAndAccessible(human, steel), Is.True, "what's in it should be in reach");
            Assert.That(entities.System<InventorySystem>().TryUnequip(human, mob, "back", silent: true), Is.False, "the harness itself stays on");

            entities.System<SharedTransformSystem>().SetCoordinates(human, map.GridCoords.Offset(new Vector2(7.5f, 0.5f)));
        });

        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(IsOpen(), Is.False, "walking away should end the search");
            Assert.That(entities.HasComponent<WGProteanSearcherComponent>(human), Is.False);

            entities.System<SharedTransformSystem>().SetCoordinates(human, map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            ent.Comp.SearchTime = TimeSpan.FromSeconds(0.5);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(harnesses.StartSearch(ent, human), Is.True));
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(IsOpen(), Is.True);
            entities.System<SharedContainerSystem>().Remove(cuffs, entities.GetComponent<CuffableComponent>(mob).Container);
            Assert.That(cuffing.IsCuffed((mob, entities.GetComponent<CuffableComponent>(mob))), Is.False, "the test needs the cuffs off");
            Assert.That(IsOpen(), Is.False, "freed hands should end the search");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A plating a Protean spawns with, in its bag or its hands, is learned as the harness grows.</summary>
    [Test]
    public async Task SpawnPlatingTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        EntityUid mob = default, bagged = default, held = default;

        await server.WaitAssertion(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            var bag = entities.SpawnAttachedTo("ClothingBackpack", map.GridCoords);
            bagged = entities.SpawnAttachedTo("ModsuitPlatingEngineer", map.GridCoords);
            held = entities.SpawnAttachedTo("ModsuitPlatingSecurity", map.GridCoords);
            Assert.That(entities.System<SharedStorageSystem>().Insert(bag, bagged, out _, playSound: false));
            Assert.That(entities.System<InventorySystem>().TryEquip(mob, bag, "back", silent: true, force: true));
            Assert.That(entities.System<SharedHandsSystem>().TryPickupAnyHand(mob, held));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var known = entities.GetComponent<WGProteanPatternsComponent>(mob).Known;
            Assert.Multiple(() =>
            {
                Assert.That(known, Does.Contain(Engineer), "the plating in the bag should be learned");
                Assert.That(known, Does.Contain(Security), "the plating in hand should be learned");
                Assert.That(entities.Deleted(bagged), "the bagged plating should be used up");
                Assert.That(entities.Deleted(held), "the held plating should be used up");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A real jumpsuit replaces the weave without emptying the pockets, and the weave comes back after.</summary>
    [Test]
    public async Task WeaveTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        EntityUid mob = default, jumpsuit = default, wrench = default;

        await server.WaitPost(() => mob = entities.SpawnAttachedTo(Protean, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            wrench = entities.SpawnAttachedTo("Wrench", map.GridCoords);
            Assert.That(inventory.TryEquip(mob, wrench, "pocket1", silent: true, force: true), "pockets should work without clothes");

            jumpsuit = entities.SpawnAttachedTo("ClothingUniformJumpsuitColorGrey", map.GridCoords);
            Assert.That(entities.System<SharedHandsSystem>().TryPickupAnyHand(mob, jumpsuit));
            Assert.That(inventory.TryGetSlotEntity(mob, "jumpsuit", out var weave));
            entities.System<SharedInteractionSystem>().InteractUsing(mob, jumpsuit, weave!.Value, entities.GetComponent<TransformComponent>(weave.Value).Coordinates);

            Assert.Multiple(() =>
            {
                Assert.That(inventory.TryGetSlotEntity(mob, "jumpsuit", out var worn) && worn == jumpsuit, "the jumpsuit should be on");
                Assert.That(inventory.TryGetSlotEntity(mob, "pocket1", out var kept) && kept == wrench, "the pocket should keep its wrench");
            });
            Assert.That(inventory.TryUnequip(mob, "jumpsuit", silent: true));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
            Assert.That(inventory.TryGetSlotEntity(mob, "jumpsuit", out var weave) && entities.HasComponent<WGProteanWeaveComponent>(weave),
                "the weave should come back"));

        await pair.CleanReturnAsync();
    }

    /// <summary>Wearing plates costs mass, at a rate a person can feed; having none drops them.</summary>
    [Test]
    public async Task PowerTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var modSuit = entities.System<ModSuitSystem>();
        EntityUid mob = default;
        Entity<ModSuitComponent> suit = default;
        var start = 0f;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(mob);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value;
            suit = (harness.Owner, harness.Comp2);
            modSuit.ToggleAllParts(suit, mob);
        });
        await pair.RunSeconds(5f);
        await server.WaitAssertion(() => Assert.That(modSuit.TryToggleActivation(suit, mob), "the suit should start"));
        await pair.RunSeconds(8f);

        await server.WaitAssertion(() =>
        {
            Assert.That(suit.Comp.State, Is.EqualTo(ModSuitState.Active));
            Assert.That(suit.Comp.Powered, "nanomass should power it");
            nanomass.SetMass(mob, 100f);
            start = nanomass.GetMass(mob);
        });
        await pair.RunSeconds(30f);

        await server.WaitAssertion(() =>
        {
            var upkeep = entities.GetComponent<WGNanomassComponent>(mob).Upkeep;
            var rate = (start - nanomass.GetMass(mob)) / 30f;
            Assert.That(rate, Is.GreaterThan(upkeep * 1.05f), "plates should cost more than standing idle");
            Assert.That(100f / rate / 60f, Is.InRange(20f, 33f), "a full load should last about 25 minutes in plates");

            nanomass.SetMass(mob, 1f);
            Assert.That(modSuit.GetDeployedParts(suit), Is.Empty, "a Protean running thin can't hold its plates");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A plating is spent to learn its plate, and shifting into it costs mass.</summary>
    [Test]
    public async Task PlatesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var plates = entities.System<WGProteanPlatesSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid mob = default, plating = default;

        await server.WaitPost(() => mob = entities.SpawnAttachedTo(Protean, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var patterns = new Entity<WGProteanPatternsComponent>(mob, entities.GetComponent<WGProteanPatternsComponent>(mob));
            Assert.That(patterns.Comp.Known, Is.EquivalentTo(new[] { Standard }));
            Assert.That(plates.TryShift(patterns, Engineer), Is.False, "it can't grow a plate it doesn't know");

            plating = entities.SpawnAttachedTo("ModsuitPlatingEngineer", map.GridCoords);
            Assert.That(plates.TryLearn(patterns, plating));
            Assert.That(patterns.Comp.Known, Does.Contain(Engineer));

            nanomass.SetMass(mob, 9f);
            Assert.That(plates.TryShift(patterns, Engineer), Is.False, "shifting should need the mass it costs");

            nanomass.SetMass(mob, 50f);
            Assert.That(plates.TryShift(patterns, Engineer));
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(harness.Comp2.Pattern, Is.EqualTo(Engineer));
                Assert.That(nanomass.GetMass(mob), Is.EqualTo(40f).Within(0.1f));
            });
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() => Assert.That(entities.Deleted(plating), "the plating should be used up"));
        await pair.CleanReturnAsync();
    }

    /// <summary>Only civilian plates come back from a saved character.</summary>
    [Test]
    public async Task SavedPlatesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            var flags = new[] { Engineer.Id, Security.Id, "WGPatternThatWasRemoved" }.Select(id => WGProteanPlatesSystem.FlagPrefix + id).ToList();
            var profile = HumanoidCharacterProfile.RandomWithSpecies("Human").WithPersistentData(flags, [], []);
            entities.EventBus.RaiseLocalEvent(mob, new ProfileLoadFinishedEvent { Profile = profile });

            Assert.That(entities.GetComponent<WGProteanPatternsComponent>(mob).Known, Is.EquivalentTo(new[] { Standard, Engineer }));
        });

        await pair.CleanReturnAsync();
    }
}
