using System.Linq;
using Content.Server._WG.Proteans;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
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
            mob = entities.SpawnEntity(Protean, map.GridCoords);
            human = entities.SpawnEntity("MobHuman", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var harness = harnesses.GetHarness(mob);
            Assert.That(harness, Is.Not.Null, "it should grow a harness");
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
            mob = entities.SpawnEntity(Protean, map.GridCoords);
            bag = entities.SpawnEntity("ClothingBackpack", map.GridCoords);
            wrench = entities.SpawnEntity("Wrench", map.GridCoords);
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
            mob = entities.SpawnEntity(Protean, map.GridCoords);
            suit = entities.SpawnEntity("ClothingOuterHardsuitBasic", map.GridCoords);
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

        await server.WaitPost(() => mob = entities.SpawnEntity(Protean, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var grown = harnesses.GetHarness(mob)!.Value;
            Entity<ModSuitComponent> suit = (grown.Owner, grown.Comp2);
            harness = grown.Owner;

            module = entities.SpawnEntity("ModsuitModuleGps", map.GridCoords);
            Assert.That(modSuit.TryInstallModule(suit, module, null), "the test needs a removable module installed");
            wrench = entities.SpawnEntity("Wrench", map.GridCoords);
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
                Assert.That(inventory.TryGetSlotEntity(mob, "jumpsuit", out var regrown)
                            && regrown != weave
                            && entities.HasComponent<WGProteanWeaveComponent>(regrown), "a new weave should grow");
            });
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
            mob = entities.SpawnEntity(Protean, map.GridCoords);
            var bag = entities.SpawnEntity("ClothingBackpack", map.GridCoords);
            bagged = entities.SpawnEntity("ModsuitPlatingEngineer", map.GridCoords);
            held = entities.SpawnEntity("ModsuitPlatingSecurity", map.GridCoords);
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

        await server.WaitPost(() => mob = entities.SpawnEntity(Protean, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            wrench = entities.SpawnEntity("Wrench", map.GridCoords);
            Assert.That(inventory.TryEquip(mob, wrench, "pocket1", silent: true, force: true), "pockets should work without clothes");

            jumpsuit = entities.SpawnEntity("ClothingUniformJumpsuitColorGrey", map.GridCoords);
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
            mob = entities.SpawnEntity(Protean, map.GridCoords);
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

        await server.WaitPost(() => mob = entities.SpawnEntity(Protean, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var patterns = new Entity<WGProteanPatternsComponent>(mob, entities.GetComponent<WGProteanPatternsComponent>(mob));
            Assert.That(patterns.Comp.Known, Is.EquivalentTo(new[] { Standard }));
            Assert.That(plates.TryShift(patterns, Engineer), Is.False, "it can't grow a plate it doesn't know");

            plating = entities.SpawnEntity("ModsuitPlatingEngineer", map.GridCoords);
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
            var mob = entities.SpawnEntity(Protean, map.GridCoords);
            var flags = new[] { Engineer.Id, Security.Id, "WGPatternThatWasRemoved" }.Select(id => WGProteanPlatesSystem.FlagPrefix + id).ToList();
            var profile = HumanoidCharacterProfile.RandomWithSpecies("Human").WithPersistentData(flags, [], []);
            entities.EventBus.RaiseLocalEvent(mob, new ProfileLoadFinishedEvent { Profile = profile });

            Assert.That(entities.GetComponent<WGProteanPatternsComponent>(mob).Known, Is.EquivalentTo(new[] { Standard, Engineer }));
        });

        await pair.CleanReturnAsync();
    }
}
