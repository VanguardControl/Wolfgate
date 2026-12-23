#nullable enable
using System.Linq;
using Content.Server._WG.RaceGoblin;
using Content.Server._WG.RaceGoblin.Kitbash;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.RaceGoblin.Kitbash;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Cuffs;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceGoblin;

/// <summary>A tool rigged out of rubbish is slow, wears out, sells for nothing and gives its rubbish back.</summary>
[TestFixture]
[TestOf(typeof(WGKitbashSystem))]
public sealed class RiggedToolTest
{
    [Test]
    public async Task RiggedWornAndTakenApart()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await GoblinTestKit.Deck(pair);
        var kitbash = server.System<WGKitbashSystem>();
        var hands = server.System<SharedHandsSystem>();
        var containers = server.System<SharedContainerSystem>();

        Entity<WGKitbasherComponent> goblin = default;
        EntityUid scrap = default, tool = default;
        await server.WaitAssertion(() =>
        {
            var body = GoblinTestKit.PlaceBody(entMan, map, GoblinTestKit.Goblin, 1, 1);
            goblin = (body, entMan.GetComponent<WGKitbasherComponent>(body));
            scrap = GoblinTestKit.Give(entMan, map, goblin, GoblinTestKit.Rubbish);
            GoblinTestKit.Place(entMan, map, GoblinTestKit.Rubbish, 1, 1);
            Assert.That(kitbash.TryStartRigging(goblin, scrap, "WGRiggedCrowbar"), Is.False, "two pieces were enough");

            GoblinTestKit.Place(entMan, map, GoblinTestKit.Rubbish, 1, 1);
            Assert.That(kitbash.TryStartRigging(goblin, scrap, "Welder"), Is.False, "it rigs what isn't on the list");
            Assert.That(kitbash.TryStartRigging(goblin, scrap, "WGRiggedCrowbar"), Is.True);
        });
        await pair.RunSeconds(7);

        await server.WaitAssertion(() =>
        {
            tool = hands.EnumerateHeld(goblin).Single(held => entMan.HasComponent<WGRiggedToolComponent>(held));
            Assert.That(entMan.GetComponent<ToolComponent>(tool).SpeedModifier, Is.EqualTo(0.55f).Within(0.01f));
            Assert.That(server.System<SharedToolSystem>().HasQuality(tool, "Prying"), Is.True);
            Assert.That(server.System<PricingSystem>().GetPrice(tool), Is.Zero);
            Assert.That(entMan.GetComponent<WGToolQuirkComponent>(tool).Quirk, Is.Not.Null);
            Assert.That(containers.GetContainer(tool, WGRiggedToolComponent.Scraps).ContainedEntities, Has.Count.EqualTo(3));
            Assert.That(containers.GetContainer(tool, WGRiggedToolComponent.Scraps).Contains(scrap), Is.True);

            // Five uses, and it is gone, with two of the three pieces left.
            for (var i = 0; i < 4; i++)
            {
                Use(tool);
                Assert.That(entMan.IsQueuedForDeletion(tool), Is.False, $"it broke after {i + 1} uses");
            }

            Use(tool);
            Assert.That(entMan.IsQueuedForDeletion(tool), Is.True, "it lasts more than five uses");
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGScrapSystem>().InReach(goblin), Has.Count.EqualTo(2), "it left the wrong number of pieces");

            // An unused one gives everything back.
            tool = Rigged(3);
            Assert.That(kitbash.TryStartApart(tool, goblin), Is.True);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(tool), Is.True);
            Assert.That(server.System<WGScrapSystem>().InReach(goblin), Has.Count.EqualTo(5));
        });

        await pair.CleanReturnAsync();

        void Use(EntityUid used)
        {
            var ev = new WGToolUsedEvent(goblin);
            entMan.EventBus.RaiseLocalEvent(used, ref ev);
        }

        EntityUid Rigged(int pieces)
        {
            var made = GoblinTestKit.Place(entMan, map, "WGRiggedWrench", 1, 1);
            var inside = containers.EnsureContainer<Container>(made, WGRiggedToolComponent.Scraps);
            for (var i = 0; i < pieces; i++)
            {
                Assert.That(containers.Insert(GoblinTestKit.Place(entMan, map, GoblinTestKit.Rubbish, 1, 1), inside), Is.True);
            }

            return made;
        }
    }

    [Test]
    public async Task RefusesWhatIsNotRubbishAndCuffs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await GoblinTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var scraps = server.System<WGScrapSystem>();
            var solutions = server.System<SharedSolutionContainerSystem>();
            var kitbash = server.System<WGKitbashSystem>();

            var packet = GoblinTestKit.Place(entMan, map, GoblinTestKit.Rubbish, 1, 1);
            Assert.That(scraps.Refusal(packet), Is.Null, "a plain packet isn't rubbish");
            Assert.That(scraps.Refusal(GoblinTestKit.Place(entMan, map, "Screwdriver", 3, 1)), Is.Not.Null);

            var dosed = GoblinTestKit.Place(entMan, map, GoblinTestKit.Rubbish, 1, 1);
            Assert.That(solutions.TryGetSolution(dosed, "food", out var food), Is.True);
            Assert.That(solutions.TryAddReagent(food!.Value, "Amatoxin", 2), Is.True);
            Assert.That(scraps.Refusal(dosed), Is.Not.Null, "poisoned rubbish passes for clean");

            for (var i = 0; i < 3; i++)
            {
                GoblinTestKit.Place(entMan, map, GoblinTestKit.Rubbish, 1, 1);
            }

            var body = GoblinTestKit.PlaceBody(entMan, map, GoblinTestKit.Goblin, 1, 1);
            Assert.That(scraps.InReach(body), Has.Count.EqualTo(4), "it takes the wrong pieces");

            var cuffs = GoblinTestKit.Place(entMan, map, "Handcuffs", 1, 1);
            Assert.That(server.System<SharedCuffableSystem>().TryAddNewCuffs(body, body, cuffs), Is.True, "Precondition: the cuffs are on.");
            Assert.That(kitbash.TryStartRigging((body, entMan.GetComponent<WGKitbasherComponent>(body)), packet, "WGRiggedWrench"), Is.False,
                "it rigs a tool in cuffs");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyFourPlainTools()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var factory = server.ResolveDependency<IComponentFactory>();
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.Index<EntityPrototype>(GoblinTestKit.Goblin).TryComp<WGKitbasherComponent>(out var kitbasher, factory), Is.True);
            foreach (var id in kitbasher!.Rigged)
            {
                var tool = prototypes.Index(id);
                Assert.That(tool.TryComp<WGRiggedToolComponent>(out _, factory), Is.True, id.Id);
                foreach (var barred in new[] { "Welder", "NetworkConfigurator", "MeleeWeapon", "Tag", "PhysicalComposition" })
                {
                    Assert.That(tool.Components.ContainsKey(barred), Is.False, $"{id} has {barred}");
                }
            }

            Assert.That(prototypes.Index<EntityPrototype>("MobHuman").TryComp<WGKitbasherComponent>(out _, factory), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
