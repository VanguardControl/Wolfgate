using System.Linq;
using Content.Server._WG.Proteans;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>
/// The kept Protean: a stapled Protean in a harness that works as a plain modsuit for its wearer, eats, runs thin,
/// collapses and is fed back, reacts aloud, can be freed by a player Protean, and can't be reached by anything else.
/// </summary>
[TestFixture]
[TestOf(typeof(WGProteanKeptSystem))]
public sealed class ProteanKeptTest
{
    private const string KeptHarness = "WGKeptHarness";
    private const string Protean = "MobWGProtean";

    /// <summary>Spawns a kept harness and a person, and puts it on their back.</summary>
    private static (EntityUid Wearer, EntityUid Harness, EntityUid Kept) Wear(IEntityManager entities, EntityCoordinates coords)
    {
        var wearer = entities.SpawnEntity("MobHuman", coords);
        var harness = entities.SpawnEntity(KeptHarness, coords);
        Assert.That(entities.System<InventorySystem>().TryEquip(wearer, harness, "back", silent: true, force: true), "the harness should go on");
        var kept = entities.GetComponent<WGProteanHarnessComponent>(harness).Protean;
        Assert.That(kept, Is.Not.Null, "the harness should hold a kept Protean");

        var godmode = entities.System<SharedGodmodeSystem>();
        godmode.EnableGodmode(wearer);
        godmode.EnableGodmode(kept!.Value);
        return (wearer, harness, kept.Value);
    }

    /// <summary>It spawns in the harness with only its body, powers the suit, and comes off like a bag.</summary>
    [Test]
    public async Task WearTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        EntityUid wearer = default, harness = default, kept = default;

        await server.WaitPost(() => (wearer, harness, kept) = Wear(entities, map.GridCoords));
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var containers = entities.System<SharedContainerSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Harness, Is.EqualTo(harness));
                Assert.That(containers.TryGetContainingContainer(kept, out var rider) && rider.Owner == harness
                            && rider.ID == WGProteanWornComponent.RiderContainer, "it should ride in the harness");
                Assert.That(entities.HasComponent<WGProteanWearableComponent>(kept), Is.False, "it can't be worn as a player");
                Assert.That(entities.HasComponent<WGProteanAbilitiesComponent>(kept), Is.False, "it has no abilities");
                Assert.That(entities.HasComponent<WGProteanFormsComponent>(kept), Is.False, "it has no forms");
                Assert.That(entities.HasComponent<WGProteanPetsComponent>(kept), Is.False, "it has no pet");
                Assert.That(entities.HasComponent<WGProteanPatternsComponent>(kept), Is.False, "it learns no plates");
                Assert.That(entities.HasComponent<GhostRoleComponent>(kept), Is.False, "it is no ghost role");
                Assert.That(entities.HasComponent<GhostTakeoverAvailableComponent>(kept), Is.False);
                Assert.That(entities.GetComponent<WGProteanHarnessComponent>(harness).Host, Is.EqualTo(wearer), "the wearer should be its host");
                Assert.That(entities.System<WGProteanHarnessSystem>().GetHarness(kept)?.Owner, Is.EqualTo(harness));
                Assert.That(entities.System<ModSuitSystem>().GetBattery((harness, entities.GetComponent<ModSuitComponent>(harness)))?.Owner,
                    Is.EqualTo(entities.System<WGNanomassSystem>().GetSeed(kept)?.Owner), "the suit should run on its seed");
            });

            Assert.That(entities.System<InventorySystem>().TryUnequip(wearer, "back", silent: true), "it should come off like a bag");
            Assert.That(entities.GetComponent<WGProteanHarnessComponent>(harness).Host, Is.Null);
            Assert.That(entities.Deleted(harness), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Plates cost mass a little faster than a Protean's, thin drops them, and stowed it costs a sixteenth.</summary>
    [Test]
    public async Task UpkeepTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var modSuit = entities.System<ModSuitSystem>();
        EntityUid wearer = default, harness = default, kept = default;
        Entity<ModSuitComponent> suit = default;
        var start = 0f;

        await server.WaitPost(() => (wearer, harness, kept) = Wear(entities, map.GridCoords));
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            suit = (harness, entities.GetComponent<ModSuitComponent>(harness));
            modSuit.ToggleAllParts(suit, wearer);
        });
        await pair.RunSeconds(5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(modSuit.GetDeployedParts(suit), Is.Not.Empty, "the plates should deploy onto the wearer");
            Assert.That(modSuit.TryToggleActivation(suit, wearer), "the suit should start");
        });
        await pair.RunSeconds(8f);

        await server.WaitAssertion(() =>
        {
            Assert.That(suit.Comp.State, Is.EqualTo(ModSuitState.Active));
            Assert.That(suit.Comp.Powered, "its mass should power the suit");
            nanomass.SetMass(kept, 100f);
            start = nanomass.GetMass(kept);
        });
        await pair.RunSeconds(30f);

        await server.WaitAssertion(() =>
        {
            var comp = entities.GetComponent<WGNanomassComponent>(kept);
            var rate = (start - nanomass.GetMass(kept)) / 30f;
            Assert.That(comp.Pooled, Is.False, "deployed, it should pay full upkeep");
            Assert.That(rate, Is.GreaterThan(comp.Upkeep * 1.05f), "plates should cost more than idling");
            // Upkeep dominates; the suit's own draw is a fifth more than on a player Protean's harness.
            Assert.That(100f / rate / 60f, Is.InRange(20f, 32f), "a full load should last under half an hour in plates");

            nanomass.SetMass(kept, 1f);
            Assert.That(modSuit.GetDeployedParts(suit), Is.Empty, "running thin should drop the plates");
            nanomass.SetMass(kept, 100f);
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<WGNanomassComponent>(kept).Pooled, "stowed, it should rest");
            start = nanomass.GetMass(kept);
        });
        await pair.RunSeconds(32f);

        await server.WaitAssertion(() =>
        {
            var upkeep = entities.GetComponent<WGNanomassComponent>(kept).Upkeep;
            var rate = (start - nanomass.GetMass(kept)) / 32f;
            Assert.That(rate, Is.GreaterThan(0f), "stowed, it should still eat");
            Assert.That(rate, Is.LessThan(upkeep / 8f), "stowed, it should cost about a sixteenth");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The wearer feeds it through the harness, and it reacts; nobody feeds it while it isn't worn.</summary>
    [Test]
    public async Task FeedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var hands = entities.System<SharedHandsSystem>();
        var interaction = entities.System<SharedInteractionSystem>();
        EntityUid wearer = default, harness = default, kept = default, bystander = default, refused = default;

        await server.WaitPost(() => (wearer, harness, kept) = Wear(entities, map.GridCoords));
        await pair.RunTicksSync(5);
        await pair.RunSeconds(3f);

        await server.WaitPost(() =>
        {
            nanomass.SetMass(kept, 30f);
            var steel = entities.SpawnEntity("SheetSteel", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(wearer, steel));
            interaction.InteractUsing(wearer, steel, harness, map.GridCoords);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(nanomass.GetMass(kept), Is.GreaterThan(31f), "the wearer should feed it through the harness");
            Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Recent, Does.Contain(WGProteanKeptReaction.Fed),
                "being fed should draw a reaction");

            Assert.That(entities.System<InventorySystem>().TryUnequip(wearer, "back", silent: true));
            nanomass.SetMass(kept, 30f);
            bystander = entities.SpawnEntity("MobHuman", map.GridCoords);
            refused = entities.SpawnEntity("SheetSteel", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(bystander, refused));
            interaction.InteractUsing(bystander, refused, harness, map.GridCoords);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
            Assert.That(nanomass.GetMass(kept), Is.LessThanOrEqualTo(30f), "nobody but a wearer should feed it"));

        await pair.CleanReturnAsync();
    }

    /// <summary>At 0 mass it collapses and stays in the harness; it never reforms by itself, and fed to 40 it does.</summary>
    [Test]
    public async Task CollapseTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var containers = entities.System<SharedContainerSystem>();
        EntityUid wearer = default, harness = default, kept = default;

        await server.WaitPost(() => (wearer, harness, kept) = Wear(entities, map.GridCoords));
        await pair.RunTicksSync(5);
        await server.WaitPost(() => nanomass.SetMass(kept, 0f));
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(kept), "it should collapse at 0 mass");
                Assert.That(containers.TryGetContainingContainer(kept, out var rider) && rider.Owner == harness,
                    "it should stay in the harness");
                Assert.That(nanomass.GetSeed(kept), Is.Not.Null, "its seed should stay with it");
                Assert.That(entities.GetComponent<WGProteanKeptHarnessComponent>(harness).NeglectCollapses, Is.EqualTo(1),
                    "starving should count as neglect");
                Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Recent, Does.Contain(WGProteanKeptReaction.Collapse));
                Assert.That(entities.GetComponent<ModSuitComponent>(harness).Powered, Is.False, "the suit should get nothing from it");
            });
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(kept), "it should never reform by itself");
            var seed = nanomass.GetSeed(kept)!.Value.Owner;
            entities.GetComponent<WGProteanSeedComponent>(seed).ReformTime = TimeSpan.FromSeconds(1);
            var steel = entities.SpawnEntity("SheetSteel", map.GridCoords);
            Assert.That(nanomass.TryAbsorb((kept, entities.GetComponent<WGNanomassComponent>(kept)), steel, wearer), "the wearer should feed the seed");
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(kept), Is.False, "fed to 40 it should reform");
                Assert.That(containers.TryGetContainingContainer(kept, out var rider) && rider.Owner == harness,
                    "it should reform in the harness");
                Assert.That(entities.GetComponent<WGProteanKeptComponent>(kept).Recent, Does.Contain(WGProteanKeptReaction.Reform));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Examine says it is stapled, and tells another Protean it is awake in there.</summary>
    [Test]
    public async Task ExamineTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var examine = entities.System<ExamineSystemShared>();
        EntityUid harness = default, human = default, protean = default;

        await server.WaitPost(() =>
        {
            harness = entities.SpawnEntity(KeptHarness, map.GridCoords);
            human = entities.SpawnEntity("MobHuman", map.GridCoords);
            protean = entities.SpawnEntity(Protean, map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var seen = examine.GetExamineText(harness, human).ToString();
            var felt = examine.GetExamineText(harness, protean).ToString();
            Assert.Multiple(() =>
            {
                Assert.That(seen, Does.Contain(Loc.GetString("wg-protean-kept-examine-staple")), "it should say it is stapled");
                Assert.That(seen, Does.Not.Contain(Loc.GetString("wg-protean-kept-examine-protean")));
                Assert.That(felt, Does.Contain(Loc.GetString("wg-protean-kept-examine-protean")), "a Protean should feel it");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A player Protean frees a collapsed one nobody wears: it becomes a ghost role in its own seed, the harness is its
    /// own, and the freed event goes out.
    /// </summary>
    [Test]
    public async Task FreeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var verbs = entities.System<SharedVerbSystem>();
        var containers = entities.System<SharedContainerSystem>();
        var probe = entities.System<KeptFreedProbeSystem>();
        var freeText = string.Empty;
        EntityUid harness = default, kept = default, human = default, protean = default;

        await server.WaitPost(() =>
        {
            freeText = Loc.GetString("wg-protean-kept-free-verb");
            probe.Freed.Clear();
            harness = entities.SpawnEntity(KeptHarness, map.GridCoords);
            human = entities.SpawnEntity("MobHuman", map.GridCoords);
            protean = entities.SpawnEntity(Protean, map.GridCoords);
            kept = entities.GetComponent<WGProteanHarnessComponent>(harness).Protean!.Value;
            var godmode = entities.System<SharedGodmodeSystem>();
            godmode.EnableGodmode(human);
            godmode.EnableGodmode(protean);
            godmode.EnableGodmode(kept);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(verbs.GetLocalVerbs(harness, protean, typeof(Verb)).Any(v => v.Text == freeText), Is.False,
                "an awake one can't be freed");
            nanomass.SetMass(kept, 0f);
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(kept));
            Assert.That(verbs.GetLocalVerbs(harness, human, typeof(Verb)).Any(v => v.Text == freeText), Is.False,
                "only a Protean can pull the staple");
            var verb = verbs.GetLocalVerbs(harness, protean, typeof(Verb)).FirstOrDefault(v => v.Text == freeText);
            Assert.That(verb, Is.Not.Null, "a Protean should be able to free a collapsed one nobody wears");
            verb!.Act!.Invoke();
        });
        await pair.RunSeconds(8f);

        await server.WaitAssertion(() =>
        {
            var dormant = entities.GetComponent<WGProteanDormantComponent>(kept);
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanKeptComponent>(kept), Is.False, "the staple should be out");
                Assert.That(entities.HasComponent<WGProteanKeptHarnessComponent>(harness), Is.False);
                Assert.That(entities.HasComponent<GhostRoleComponent>(kept), "it should be a ghost role");
                Assert.That(entities.HasComponent<GhostTakeoverAvailableComponent>(kept));
                Assert.That(entities.HasComponent<WGProteanWearableComponent>(kept), "it should be a whole Protean");
                Assert.That(entities.HasComponent<WGProteanPatternsComponent>(kept));
                Assert.That(containers.TryGetContainingContainer(kept, out var holder) && holder.Owner == dormant.Seed,
                    "it should wait in its own seed");
                Assert.That(entities.System<InventorySystem>().TryGetSlotEntity(kept, "back", out var back) && back == harness,
                    "the harness should be its own");
                Assert.That(entities.GetComponent<WGProteanHarnessComponent>(harness).Protean, Is.EqualTo(kept));
                Assert.That(probe.Freed.Any(e => e.Harness == harness && e.Protean == kept && e.Freer == protean),
                    "the freed event should go out");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>It answers no to every consent, has no anatomy, and lists no verbs to anyone but examine.</summary>
    [Test]
    public async Task GuardrailTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var verbs = entities.System<SharedVerbSystem>();
        var consent = entities.System<SharedConsentSystem>();
        EntityUid wearer = default, harness = default, kept = default, bystander = default;

        await server.WaitPost(() =>
        {
            (wearer, harness, kept) = Wear(entities, map.GridCoords);
            bystander = entities.SpawnEntity("MobHuman", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var undergarments = Loc.GetString("wg-verb-category-undergarments");
            Assert.Multiple(() =>
            {
                foreach (var toggle in server.ProtoMan.EnumeratePrototypes<ConsentTogglePrototype>())
                {
                    Assert.That(consent.HasConsent(kept, toggle.ID), Is.False, $"it should not consent to {toggle.ID}");
                }

                Assert.That(entities.HasComponent<GenitalsComponent>(kept), Is.False);

                foreach (var user in new[] { wearer, bystander })
                {
                    var listed = verbs.GetLocalVerbs(kept, user, Verb.VerbTypes)
                        .Where(v => v is not ExamineVerb)
                        .Select(v => v.Text)
                        .ToList();
                    Assert.That(listed, Is.Empty, $"{entities.ToPrettyString(user)} should reach no verb on it");

                    var onHarness = verbs.GetLocalVerbs(harness, user, Verb.VerbTypes);
                    Assert.That(onHarness.Any(v => v.Category?.Text == undergarments), Is.False,
                        "nothing intimate should reach it through the harness");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
