using System.Collections.Generic;
using System.Linq;
using Content.Client.Popups;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Resist;
using Content.Server.Temperature.Components;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.RadialSelector;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Strip;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>Being worn: offers, on and off a host, their bag, the ways out, what reaches the rider, contact and the assists.</summary>
[TestFixture]
[TestOf(typeof(WGProteanWornSystem))]
public sealed class ProteanWornTest
{
    private const string Protean = "MobWGProtean";

    private sealed record Pair2(EntityUid Mob, EntityUid Host);

    private static async Task<Pair2> Spawn(Pair.TestPair pair)
    {
        var map = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        EntityUid mob = default, host = default;
        await pair.Server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            host = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(mob);
        });
        await pair.RunTicksSync(5);
        return new Pair2(mob, host);
    }

    /// <summary>Worn, the harness is on the host and the Protean inside it; leaving puts everything back.</summary>
    [Test]
    public async Task WearAndLeaveTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var harnesses = entities.System<WGProteanHarnessSystem>();
        var inventory = entities.System<InventorySystem>();
        var (mob, host) = await Spawn(pair);
        EntityUid harness = default;

        await server.WaitAssertion(() =>
        {
            harness = harnesses.GetHarness(mob)!.Value.Owner;
            Assert.That(worn.TryWear(mob, host));
            Assert.Multiple(() =>
            {
                Assert.That(inventory.TryGetSlotEntity(host, "back", out var back) && back == harness, "the harness should be on the host");
                Assert.That(entities.System<SharedContainerSystem>().TryGetContainingContainer(mob, out var holder) && holder.Owner == harness,
                    "the Protean should ride inside it");
                Assert.That(inventory.TryGetSlotEntity(host, "jumpsuit", out var weave) && entities.HasComponent<WGProteanWeaveComponent>(weave),
                    "a host with nothing under should get the weave");
                Assert.That(harnesses.GetHarness(mob)?.Owner, Is.EqualTo(harness));
                Assert.That(entities.System<ModSuitSystem>().IsOperator((harness, entities.GetComponent<Content.Shared._WG.Modsuits.Components.ModSuitComponent>(harness)), mob),
                    "the Protean should be able to run its suit");
                Assert.That(entities.HasComponent<CanEscapeInventoryComponent>(mob), Is.False, "a worn Protean can't climb out like a thing in a bag");
            });
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(harnesses.GetHarness(mob)?.Owner, Is.EqualTo(harness), "being worn must not grow a second harness");
            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.Multiple(() =>
            {
                Assert.That(inventory.TryGetSlotEntity(mob, "back", out var back) && back == harness, "the harness should be back on the Protean");
                Assert.That(entities.System<SharedContainerSystem>().IsEntityInContainer(mob), Is.False);
                Assert.That(inventory.TryGetSlotEntity(host, "jumpsuit", out _), Is.False, "the weave should leave the host");
                Assert.That(entities.HasComponent<WGProteanHostComponent>(host), Is.False);
                Assert.That(entities.TryGetComponent(mob, out CanEscapeInventoryComponent escape) && escape.BaseResistTime == 5f,
                    "it should be able to climb out of a bag again");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A host going critical only loosens the binding: the Protean stays on, so the suit keeps them sealed.</summary>
    [Test]
    public async Task CriticalHostUnbindsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            var comp = entities.GetComponent<WGProteanHarnessComponent>(harness);
            comp.Bound = true;

            entities.System<Content.Shared.Mobs.Systems.MobStateSystem>().ChangeMobState(host, Content.Shared.Mobs.MobState.Critical);
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), "the Protean should stay on");
                Assert.That(entities.System<InventorySystem>().TryGetSlotEntity(host, "back", out var back) && back == harness,
                    "the harness should stay on the host");
                Assert.That(comp.Bound, Is.False, "the binding should let go");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Taking the harness off an unbound host, here by stripping, makes the Protean let go and wear it again.</summary>
    [Test]
    public async Task StrippedHarnessLeavesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var (mob, host) = await Spawn(pair);
        EntityUid harness = default;

        await server.WaitAssertion(() =>
        {
            var stripper = entities.SpawnAttachedTo("MobHuman", entities.GetComponent<TransformComponent>(host).Coordinates);
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;

            // What the strip menu does once its do-after ends.
            Assert.That(inventory.TryUnequip(stripper, host, "back", silent: true), "an unbound Protean comes off like a bag");
            entities.System<SharedHandsSystem>().PickupOrDrop(stripper, harness);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), Is.False, "the Protean should let go");
                Assert.That(entities.HasComponent<WGProteanHostComponent>(host), Is.False);
                Assert.That(entities.Deleted(harness), Is.False, "the harness must not be lost");
                Assert.That(inventory.TryGetSlotEntity(mob, "back", out var back) && back == harness, "the harness should be back on the Protean");
                Assert.That(entities.System<SharedContainerSystem>().IsEntityInContainer(mob), Is.False, "the Protean should be out of the harness");
                Assert.That(entities.GetComponent<WGProteanHarnessComponent>(harness).Host, Is.Null);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A bag the Protean put on its own back while riding is moved aside so the harness goes back on.</summary>
    [Test]
    public async Task BagOnRiderBackTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(worn.TryWear(mob, host));
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            var bag = entities.SpawnAttachedTo("ClothingBackpack", entities.GetComponent<TransformComponent>(host).Coordinates);
            Assert.That(inventory.TryEquip(mob, bag, "back", silent: true, force: true));

            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.Multiple(() =>
            {
                Assert.That(inventory.TryGetSlotEntity(mob, "back", out var back) && back == harness, "the harness should be back on the Protean");
                Assert.That(entities.Deleted(bag), Is.False, "the bag should be kept");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A worn Protean that collapses lets go first, so it never collapses inside the harness on its host.</summary>
    [Test]
    public async Task CollapseWhileWornTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var (mob, host) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));

            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob), "it should have collapsed");
                Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), Is.False, "it should have let go first");
                Assert.That(entities.HasComponent<WGProteanHostComponent>(host), Is.False);
                Assert.That(inventory.TryGetSlotEntity(host, "back", out _), Is.False, "the harness should leave the host");
                Assert.That(entities.System<SharedContainerSystem>().TryGetContainingContainer(mob, out var holder) && holder.Owner == harness,
                    Is.False, "the seed must not be inside the harness");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A second offer can't be made while one waits, and a yes to one the Protean has moved on from does nothing.</summary>
    [Test]
    public async Task StaleOfferTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host) = await Spawn(pair);
        await Attach(pair, host);

        await server.WaitAssertion(() =>
        {
            var other = entities.SpawnAttachedTo("MobHuman", entities.GetComponent<TransformComponent>(host).Coordinates);
            Offer(server, mob, host);
            var ask = worn.OpenAsk(mob);
            Assert.That(ask, Is.Not.Null, "the host should be asked");

            Offer(server, mob, host);
            Assert.That(worn.OpenAsk(mob), Is.SameAs(ask), "a second window should not open while the first waits");

            Assert.That(worn.TryWear(mob, other));
            ask!.HandleMessage(new WGProteanAskEuiMessage(true, true));
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<WGProteanWornComponent>(mob).Host, Is.EqualTo(other), "it is on someone else's back already");
                Assert.That(entities.HasComponent<WGProteanHostComponent>(host), Is.False);
                Assert.That(entities.GetComponent<WGProteanHarnessComponent>(entities.GetComponent<WGProteanWornComponent>(mob).Harness).Bound, Is.False,
                    "and nobody agreed to it holding on there");
                Assert.That(worn.OpenAsk(mob), Is.Null, "the answered window should be gone");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An offer nobody answers lapses, which isn't a no: the Protean can offer again at once.</summary>
    [Test]
    public async Task OfferLapsesTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host) = await Spawn(pair);
        await Attach(pair, host);
        WGProteanAskEui ask = null;

        await server.WaitAssertion(() =>
        {
            entities.GetComponent<WGProteanWearableComponent>(mob).AskTime = TimeSpan.FromSeconds(1);
            Offer(server, mob, host);
            ask = worn.OpenAsk(mob);
            Assert.That(ask, Is.Not.Null);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(worn.OpenAsk(mob), Is.Null, "the offer should have lapsed");
            Assert.That(ask.IsShutDown, "and its window should be closed");
            Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), Is.False);
            Offer(server, mob, host);
            Assert.That(worn.OpenAsk(mob), Is.Not.Null, "silence shouldn't count as a no");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A worn Protean whose player leaves can't keep its host bound.</summary>
    [Test]
    public async Task DetachedProteanUnbindsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var minds = entities.System<SharedMindSystem>();
        var (mob, host) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var session = pair.Player!;
            minds.WipeMind(session.ContentData()?.Mind);
            var mind = minds.CreateMind(session.UserId).Owner;
            minds.TransferTo(mind, mob);

            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            var comp = entities.GetComponent<WGProteanHarnessComponent>(entities.GetComponent<WGProteanWornComponent>(mob).Harness);
            comp.Bound = true;

            minds.TransferTo(mind, null, createGhost: false);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Bound, Is.False, "the binding should let go");
                Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), "the Protean should stay on");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A bound Protean can't be taken off like clothing; the tear-free verb is gone when the host's toggle is on.</summary>
    [Test]
    public async Task BindingTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var (mob, host) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            var comp = entities.GetComponent<WGProteanHarnessComponent>(harness);
            var tear = server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString("wg-protean-tear-verb");
            comp.Bound = true;

            // A host no player ever had consents to everything; this one has settings, with the toggle off.
            var consent = entities.EnsureComponent<ConsentComponent>(host);
            Assert.That(inventory.TryUnequip(host, "back", silent: true), Is.False, "a bound Protean doesn't come off like a bag");
            Assert.That(entities.System<SharedVerbSystem>().GetLocalVerbs(harness, host, typeof(Verb))
                .Any(v => v.Text == tear), "the host should be able to tear it free");

            Assert.That(inventory.CanUnequip(host, "back", out var reason), Is.False);
            Assert.That(reason, Is.EqualTo("wg-protean-bound-host"), "the host should be pointed at tearing free");

            consent.ConsentSettings.Toggles["WGProteanBinding"] = "on";
            Assert.That(entities.System<SharedVerbSystem>().GetLocalVerbs(harness, host, typeof(Verb))
                .Any(v => v.Text == tear), Is.False, "with the toggle on, there is no tearing free");
            Assert.That(inventory.CanUnequip(host, "back", out reason), Is.False);
            Assert.That(reason, Is.EqualTo("wg-protean-bound-host-fast"), "and the host shouldn't be told to");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Someone else takes a bound Protean off a cuffed host in ten seconds, sealed suit and all, but not off one who is up and free.</summary>
    [Test]
    public async Task StripBoundTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var modSuit = entities.System<ModSuitSystem>();
        var (mob, host) = await Spawn(pair);
        EntityUid harness = default, stripper = default;

        await server.WaitAssertion(() =>
        {
            var coords = entities.GetComponent<TransformComponent>(host).Coordinates;
            stripper = entities.SpawnAttachedTo("MobHuman", coords);
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            entities.GetComponent<WGProteanHarnessComponent>(harness).Bound = true;
            Entity<ModSuitComponent> suit = (harness, entities.GetComponent<ModSuitComponent>(harness));
            Assert.That(modSuit.TryDeployPart(suit, "head", null, silent: true));
            modSuit.ForceActivate(suit);

            Assert.That(inventory.CanUnequip(stripper, host, "back", out var reason), Is.False, "a host up and free holds on to it");
            Assert.That(reason, Is.EqualTo("wg-protean-bound-others"));

            var sleeping = entities.AddComponent<SleepingComponent>(host);
            Assert.That(inventory.CanUnequip(stripper, host, "back", out _), "a sleeping host can't refuse");
            Assert.That(inventory.CanUnequip(host, "back", out _), Is.False, "but nor do they slip it off themselves");
            entities.RemoveComponent(host, sleeping);
            Assert.That(inventory.CanUnequip(stripper, host, "back", out _), Is.False);

            var cuffs = entities.SpawnAttachedTo("Handcuffs", coords);
            Assert.That(entities.System<SharedCuffableSystem>().TryAddNewCuffs(host, stripper, cuffs));
            Assert.That(entities.System<SharedStrippableSystem>().GetStripTimeModifiers(stripper, host, harness, TimeSpan.FromSeconds(4)).Time,
                Is.EqualTo(entities.GetComponent<WGProteanWearableComponent>(mob).TearTime), "it takes as long as tearing free");
            Assert.That(inventory.TryUnequip(stripper, host, "back", silent: true), "a cuffed host can't refuse");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), Is.False, "the Protean should let go");
                Assert.That(inventory.TryGetSlotEntity(mob, "back", out var back) && back == harness, "wearing its harness again");
                Assert.That(entities.GetComponent<ModSuitComponent>(harness).State, Is.EqualTo(ModSuitState.Inactive));
                Assert.That(entities.GetComponent<WGProteanHarnessComponent>(harness).Bound, Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The offer says what holding on means under the host's settings and does it only if they tick the box, and after a no
    /// it waits before it can be made again.
    /// </summary>
    [Test]
    public async Task RefusedQuestionTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var loc = server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>();
        var (mob, host) = await Spawn(pair);
        await Attach(pair, host);

        string Hint() => ((WGProteanAskEuiState) worn.OpenAsk(mob)!.GetNewState()).OptionHint;
        bool Bound() => entities.GetComponent<WGProteanHarnessComponent>(entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value.Owner).Bound;

        await server.WaitAssertion(() =>
        {
            entities.GetComponent<WGProteanWearableComponent>(mob).AskAgainDelay = TimeSpan.FromSeconds(1);
            var consent = entities.EnsureComponent<ConsentComponent>(host);
            consent.ConsentSettings.Toggles["WGProteanBinding"] = "on";

            Offer(server, mob, host);
            Assert.That(Hint(), Is.EqualTo(loc.GetString("wg-protean-offer-bind-fast")), "the toggle leaves no way out but itself, so the window says so");
            worn.OpenAsk(mob)!.HandleMessage(new WGProteanAskEuiMessage(false, true));
            Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), Is.False);

            Offer(server, mob, host);
            Assert.That(worn.OpenAsk(mob), Is.Null, "a no shouldn't be asked again at once");
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            entities.GetComponent<ConsentComponent>(host).ConsentSettings.Toggles["WGProteanBinding"] = "off";
            Offer(server, mob, host);
            Assert.That(worn.OpenAsk(mob), Is.Not.Null, "it may ask again later");
            Assert.That(Hint(), Is.EqualTo(loc.GetString("wg-protean-offer-bind-loose")));
            worn.OpenAsk(mob)!.HandleMessage(new WGProteanAskEuiMessage(true));
            Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), "a yes puts it on");
            Assert.That(Bound(), Is.False, "but it holds on only if they tick the box");

            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Offer(server, mob, host);
            worn.OpenAsk(mob)!.HandleMessage(new WGProteanAskEuiMessage(true, true));
            Assert.That(Bound());
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever asked reads the answer.</summary>
    [Test]
    public async Task AnswerIsToldTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host) = await Spawn(pair);
        await Attach(pair, host);
        WGProteanAskEui ask = null;

        await server.WaitAssertion(() =>
        {
            Offer(server, mob, host);
            ask = worn.OpenAsk(mob);
            Assert.That(ask, Is.Not.Null);
        });

        // There is one player, who was the host; they read the answer from the Protean's body.
        await Attach(pair, mob);
        await server.WaitPost(() => ask.HandleMessage(new WGProteanAskEuiMessage(false)));
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Popups(pair).Any(p => p.Contains("said no")), "the Protean should be told no"));

        await pair.CleanReturnAsync();
    }

    /// <summary>Clicking the harness feeds raw material, fits a module and stores the rest; the Feed verb takes the rest too.</summary>
    [Test]
    public async Task FeedThroughHarnessTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var hands = entities.System<SharedHandsSystem>();
        var containers = entities.System<SharedContainerSystem>();
        var (mob, host) = await Spawn(pair);
        var feed = server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString("wg-protean-feed-verb");
        EntityUid harness = default, steel = default, wrench = default;

        EntityUid Hold(string proto)
        {
            var item = entities.SpawnAttachedTo(proto, entities.GetComponent<TransformComponent>(host).Coordinates);
            Assert.That(hands.TryPickupAnyHand(host, item, checkActionBlocker: false), $"the test needs {proto} in hand");
            hands.TrySetActiveHand(host, hands.EnumerateHands(host).First(h => h.HeldEntity == item).Name);
            return item;
        }

        void Click(EntityUid item) => entities.System<SharedInteractionSystem>().InteractUsing(host, item, harness,
            entities.GetComponent<TransformComponent>(harness).Coordinates);
        string In(EntityUid item) => containers.TryGetContainingContainer(item, out var holder) && holder.Owner == harness ? holder.ID : "";

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            nanomass.SetMass(mob, 50f);

            var module = Hold("ModsuitModuleGps");
            Click(module);
            Assert.That(In(module), Is.EqualTo("mod-modules"), "a module should click in");

            wrench = Hold("Wrench");
            Click(wrench);
            Assert.That(In(wrench), Is.EqualTo("storagebase"), "a tool should be stored, not eaten");
            Assert.That(containers.Remove(wrench, containers.GetContainer(harness, "storagebase")));
            hands.TryPickupAnyHand(host, wrench, checkActionBlocker: false);
            hands.TrySetActiveHand(host, hands.EnumerateHands(host).First(h => h.HeldEntity == wrench).Name);
            var verb = entities.System<SharedVerbSystem>().GetLocalVerbs(harness, host, typeof(InteractionVerb)).FirstOrDefault(v => v.Text == feed);
            Assert.That(verb, Is.Not.Null, "the Feed verb should offer what a click stores");
            Assert.That(hands.TryDrop(host, wrench, checkActionBlocker: false));

            steel = Hold("SheetSteel1");
            Click(steel);
            Assert.That(In(steel), Is.Empty, "steel should be fed, not stored");
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(steel), "the sheet should have been eaten");
            Assert.That(nanomass.GetMass(mob), Is.GreaterThan(55f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The host is warned once at 25 mass, and told the seal is gone when the Protean runs thin in a sealed suit.</summary>
    [Test]
    public async Task HostWarnedTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var modSuit = entities.System<ModSuitSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        var (mob, host) = await Spawn(pair);
        await Attach(pair, host);
        Entity<ModSuitComponent> suit = default;

        void Seal()
        {
            Assert.That(modSuit.TryDeployPart(suit, "head", null, silent: true));
            modSuit.ForceActivate(suit);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            suit = (harness, entities.GetComponent<ModSuitComponent>(harness));
            Seal();
            nanomass.SetMass(mob, 24f);
        });
        await pair.RunSeconds(1.5f);
        await pair.Client.WaitAssertion(() => Assert.That(Popups(pair).Any(p => p.Contains("running low")), "the host should be warned at 25"));

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<WGProteanWornComponent>(mob).ToldLow);
            Assert.That(suit.Comp.State, Is.EqualTo(ModSuitState.Active), "low isn't thin");
            nanomass.SetMass(mob, 3f);
            Assert.That(suit.Comp.State, Is.EqualTo(ModSuitState.Inactive), "thin shuts the suit off");
            Assert.That(modSuit.GetDeployedParts(suit), Is.Empty, "and drops the plates");
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Popups(pair).Any(p => p.Contains("seal breaks") && p.Contains("run thin")),
            "the host should be told the seal is gone and why"));

        await server.WaitAssertion(() =>
        {
            nanomass.SetMass(mob, 60f);
            Seal();
            var ev = new EmpPulseEvent(1000f, false, false, TimeSpan.Zero, null);
            entities.EventBus.RaiseLocalEvent(mob, ref ev);
            Assert.That(suit.Comp.State, Is.EqualTo(ModSuitState.Inactive), "a pulse shuts the suit off");
            Assert.That(modSuit.GetDeployedParts(suit), Is.Not.Empty, "and leaves the plates on");
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Popups(pair).Any(p => p.Contains("seal breaks") && p.Contains("Static")),
            "the host should be told about the pulse"));

        await pair.CleanReturnAsync();
    }

    /// <summary>Contact scales the Protean's own upkeep, and both of them can read it.</summary>
    [Test]
    public async Task ContactUpkeepTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var (mob, host) = await Spawn(pair);
        EntityUid alone = default;
        float wornBefore = 0f, aloneBefore = 0f;

        await server.WaitAssertion(() =>
        {
            alone = entities.SpawnAttachedTo(Protean, entities.GetComponent<TransformComponent>(host).Coordinates);
            foreach (var uid in new[] { mob, alone })
            {
                entities.GetComponent<WGNanomassComponent>(uid).Upkeep = 1f;
            }

            entities.GetComponent<WGProteanWearableComponent>(mob).ContactSaving = 0.1f;
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            Assert.That(entities.GetComponent<WGProteanHarnessComponent>(harness).Contact, Is.EqualTo(5), "the weave and four plates touch");
            var examine = entities.System<ExamineSystemShared>();
            Assert.Multiple(() =>
            {
                Assert.That(examine.GetExamineText(harness, host).ToString(), Does.Contain("Contact 5 of 5: 50%"), "the host reads it on the harness");
                Assert.That(examine.GetExamineText(host, mob).ToString(), Does.Contain("Contact 5 of 5: 50%"), "the Protean reads it on its host");
                Assert.That(examine.GetExamineText(harness, alone).ToString(), Does.Not.Contain("Contact"), "nobody else does");
            });

            wornBefore = nanomass.GetMass(mob);
            aloneBefore = nanomass.GetMass(alone);
        });
        await pair.RunSeconds(6f);

        await server.WaitAssertion(() =>
        {
            var wornSpent = wornBefore - nanomass.GetMass(mob);
            var aloneSpent = aloneBefore - nanomass.GetMass(alone);
            Assert.That(aloneSpent, Is.GreaterThan(4f), "the test needs upkeep to run");
            Assert.That(wornSpent, Is.InRange(1.5f, aloneSpent * 0.75f), "five slots at a tenth each should halve the upkeep");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Cold and vacuum hurt no Protean, worn or not, however bare its host. What heat and high pressure do to one that is
    /// worn depends on its host: their suit covers it, and a bare host shares nothing.
    /// </summary>
    [Test]
    public async Task SharedProtectionTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var harnesses = entities.System<WGProteanHarnessSystem>();
        var modSuit = entities.System<ModSuitSystem>();
        var inventory = entities.System<InventorySystem>();
        var map = await pair.CreateTestMap();
        var hosts = new[] { "MobHuman", "MobHuman", "MobHuman", Protean, Protean };
        var riders = new EntityUid[hosts.Length];
        var bodies = new EntityUid[hosts.Length];
        var before = new Dictionary<EntityUid, float>();
        float Damage(EntityUid uid) => entities.GetComponent<DamageableComponent>(uid).TotalDamage.Float();

        await server.WaitPost(() =>
        {
            for (var i = 0; i < hosts.Length; i++)
            {
                riders[i] = entities.SpawnAttachedTo(Protean, map.GridCoords);
                bodies[i] = entities.SpawnAttachedTo(hosts[i], map.GridCoords);
            }
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < hosts.Length; i++)
            {
                entities.System<WGNanomassSystem>().SetMass(riders[i], 100f);
                Assert.That(worn.TryWear(riders[i], bodies[i]), $"rider {i} should go on");
            }

            void Seal(EntityUid protean)
            {
                var harness = harnesses.GetHarness(protean)!.Value;
                foreach (var slot in harness.Comp2.PartEntities.Keys.ToArray())
                    Assert.That(modSuit.TryDeployPart((harness.Owner, harness.Comp2), slot, null, true), $"the {slot} plate should deploy");
                modSuit.ForceActivate((harness.Owner, harness.Comp2));
            }

            foreach (var rider in new[] { riders[1], riders[2] })
            {
                var harness = harnesses.GetHarness(rider)!.Value;
                modSuit.RetractAll((harness.Owner, harness.Comp2));
            }

            // Sealed in the Protean's own plates, bare, in a hardsuit, a Protean in its own plates, a bare Protean.
            Seal(riders[0]);
            Assert.That(inventory.SpawnItemInSlot(bodies[2], "outerClothing", "ClothingOuterHardsuitEVA", force: true));
            Assert.That(inventory.SpawnItemInSlot(bodies[2], "head", "ClothingHeadHelmetEVA", force: true));
            entities.System<WGNanomassSystem>().SetMass(bodies[3], 100f);
            Seal(bodies[3]);

            // A trace of gas at 20 K, so the cold has something to travel through.
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = 20f };
            air.AdjustMoles(Gas.Nitrogen, 20f);
            entities.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);

            // The vacuum they spawned in may have hurt them once already, before anyone was dressed.
            foreach (var uid in riders.Concat(bodies))
                before[uid] = Damage(uid);
        });

        await pair.RunSeconds(10f);
        await server.WaitAssertion(() =>
        {
            float Hurt(EntityUid uid) => Damage(uid) - before[uid];
            float Heat(EntityUid uid) => entities.GetComponent<TemperatureComponent>(uid).CurrentTemperature;
            var state = string.Join("; ", riders.Select((r, i) => $"{i}: rider {Hurt(r):F1} at {Heat(r):F0} K, host {Hurt(bodies[i]):F1} at {Heat(bodies[i]):F0} K"));
            Assert.Multiple(() =>
            {
                Assert.That(riders.Concat(new[] { bodies[3], bodies[4] }).Select(Hurt), Is.All.Zero, $"cold and vacuum hurt no Protean ({state})");
                Assert.That(Hurt(bodies[1]), Is.GreaterThan(0f), $"the test needs air that hurts a bare human ({state})");
                Assert.That(Heat(riders[0]), Is.GreaterThan(Heat(riders[1]) + 5f), $"sealed keeps the heat in ({state})");

                var barotrauma = entities.System<BarotraumaSystem>();
                float Crush(EntityUid uid) => barotrauma.GetFeltHighPressure(uid, entities.GetComponent<BarotraumaComponent>(uid), 2000f);
                for (var i = 0; i < hosts.Length; i++)
                    Assert.That(Crush(riders[i]), Is.EqualTo(Crush(bodies[i])).Within(0.1f), $"rider {i} should feel the pressure its host does");
                Assert.That(Crush(riders[2]), Is.LessThan(Crush(riders[1])), "a host's hardsuit should keep pressure off the Protean too");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Contact counts the slots the Protean fills with nothing under it, and wearing one steadies the host's hands and guides their tools.</summary>
    [Test]
    public async Task ContactAndAssistTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var alerts = entities.System<AlertsSystem>();
        var (mob, host) = await Spawn(pair);

        (float Tools, float Healing) Help()
        {
            var tools = new Content.Shared._WG.ArmorSpecialization.WGToolSpeedEvent();
            entities.EventBus.RaiseLocalEvent(host, ref tools);
            var healing = new WGHealingDelayEvent(1f);
            entities.EventBus.RaiseLocalEvent(host, ref healing);
            return (tools.Multiplier, healing.Multiplier);
        }

        await server.WaitAssertion(() =>
        {
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value.Owner;
            var suit = entities.GetComponent<ModSuitComponent>(harness);
            Assert.That(worn.Contact((harness, suit)), Is.Zero, "a Protean in its own plates has no contact");
            Assert.That(Help(), Is.EqualTo((1f, 1f)));

            Assert.That(worn.TryWear(mob, host));
            Assert.That(worn.Contact((harness, suit)), Is.EqualTo(1), "only the weave touches a host whose plates are still in");
            Assert.That(Help().Tools, Is.EqualTo(1.2f).Within(0.01f), "a host's tools are faster for as long as they wear it");
            Assert.That(Help().Healing, Is.EqualTo(0.8f).Within(0.01f), "and they treat people faster");

            Assert.That(Hurry(entities, mob));
            Assert.That(alerts.IsShowingAlert(host, "WGProteanHandsHeld"), "the host should see that their hands are held");
            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(entities.HasComponent<WGProteanAssistComponent>(host), Is.False, "leaving should end the assist");
            Assert.That(alerts.IsShowingAlert(host, "WGProteanHandsHeld"), Is.False);
            Assert.That(Help(), Is.EqualTo((1f, 1f)), "and take its help with it");

            Assert.That(worn.TryWear(mob, host));
            Assert.That(Hurry(entities, mob), Is.False, "wearing again should not reset the cooldown");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Shots, assists and tending are off the bar and in wheels, which list them and do what is picked.</summary>
    [Test]
    public async Task WheelsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var actions = entities.System<SharedActionsSystem>();
        var wheels = entities.System<WGProteanWheelSystem>();
        var ui = entities.System<SharedUserInterfaceSystem>();
        var (mob, host) = await Spawn(pair);
        EntityUid harness = default;

        EntityUid Find(string id) => entities.GetComponent<WGProteanWornComponent>(mob).Actions
            .Single(a => entities.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == id);

        BaseActionComponent Data(string id) => actions.TryGetActionData(Find(id), out var data) ? data : null;

        string[] Open(string wheel)
        {
            var uid = Find(wheel);
            var instant = entities.GetComponent<InstantActionComponent>(uid);
            actions.PerformAction(mob, null, uid, instant, instant.Event, server.Timing.CurTime, false);
            Assert.That(ui.IsUiOpen(harness, RadialSelectorUiKey.Key, mob), $"{wheel} should open");
            Assert.That(ui.TryGetUiState<RadialSelectorState>(harness, RadialSelectorUiKey.Key, out var state));
            return state!.Entries.Select(e => e.Prototype).ToArray();
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(wheels.TrySelect(mob, "wg-protean-shot-name-heavy"), Is.False, "there are no wheels unworn");
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;

            string[] assists = ["ActionWGProteanAssistMovement"];
            string[] tending = ["ActionWGProteanKnit", "ActionWGProteanDraw"];
            Assert.Multiple(() =>
            {
                foreach (var held in assists.Concat(tending).Append("ActionWGProteanShotMode"))
                    Assert.That(Data(held)?.AttachedEntity, Is.Null, $"{held} should be off the bar");
                foreach (var shown in new[] { "ActionWGProteanShotWheel", "ActionWGProteanAssistWheel", "ActionWGProteanTendWheel", "ActionWGProteanWhip" })
                    Assert.That(Data(shown)?.AttachedEntity, Is.EqualTo(mob), $"{shown} should be on the bar");
            });

            Assert.That(Open("ActionWGProteanAssistWheel"), Is.EquivalentTo(assists));
            Assert.That(Open("ActionWGProteanTendWheel"), Is.EquivalentTo(tending));
            Assert.That(Open("ActionWGProteanShotWheel"), Does.Contain("wg-protean-shot-name-heavy").And.Not.Contain("wg-protean-shot-name-stun"));
        });

        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(harness, RadialSelectorUiKey.Key, mob), "a wheel should stay open inside the harness");

            Assert.That(wheels.TrySelect(mob, "wg-protean-shot-name-heavy"));
            var abilities = entities.GetComponent<WGProteanAbilitiesComponent>(mob);
            Assert.That(abilities.Shot, Is.EqualTo(WGProteanShot.Heavy));
            Assert.That(wheels.TrySelect(mob, "wg-protean-shot-name-stun"));
            Assert.That(abilities.Shot, Is.EqualTo(WGProteanShot.Heavy), "plates without a charge can't be set to a charged shot");

            Assert.That(wheels.TrySelect(mob, "ActionWGProteanAssistMovement"));
            Assert.That(entities.HasComponent<WGProteanAssistComponent>(host), "a pick should do it");

            Assert.That(wheels.TrySelect(mob, "ActionWGProteanWhip"), Is.False, "only what a wheel holds can be picked");
            entities.System<WGProteanWornSystem>().Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(wheels.TrySelect(mob, "ActionWGProteanAssistMovement"), Is.False, "the wheels go with the host");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>While the movement assist runs, the host can't attack, shoot or throw.</summary>
    [Test]
    public async Task MovementHoldsHandsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var blocker = entities.System<ActionBlockerSystem>();
        var (mob, host) = await Spawn(pair);
        EntityUid wrench = default;

        await server.WaitAssertion(() =>
        {
            wrench = entities.SpawnAttachedTo("Wrench", entities.GetComponent<TransformComponent>(host).Coordinates);
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            Assert.That(blocker.CanAttack(host) && blocker.CanThrow(host, wrench), "being worn holds nobody's hands");
            entities.GetComponent<WGProteanWearableComponent>(mob).MovementTime = TimeSpan.FromSeconds(1);
            Assert.That(Hurry(entities, mob));
            Assert.Multiple(() =>
            {
                // Guns and melee both ask this.
                Assert.That(blocker.CanAttack(host), Is.False, "they can't shoot or strike");
                Assert.That(blocker.CanThrow(host, wrench), Is.False, "they can't throw");
                Assert.That(blocker.CanInteract(host, wrench), Is.False, "they can't use anything");
            });
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(blocker.CanAttack(host) && blocker.CanThrow(host, wrench), "their hands are theirs again");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Accepting closes the plates over the host by itself, and one press then seals them.</summary>
    [Test]
    public async Task WearDeploysTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var modSuit = entities.System<ModSuitSystem>();
        var (mob, host) = await Spawn(pair);
        Entity<ModSuitComponent> suit = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            suit = (harness, entities.GetComponent<ModSuitComponent>(harness));
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(modSuit.AllPartsDeployed(suit), "the plates should close over the host with nobody pressing anything");
            Assert.That(suit.Comp.State, Is.EqualTo(ModSuitState.Inactive), "sealing them is still somebody's choice");
            modSuit.RetractAll(suit);
            Assert.That(modSuit.TryToggleActivation(suit, mob), "one press should do for both");
        });
        await pair.RunSeconds(10f);

        await server.WaitAssertion(() =>
        {
            Assert.That(suit.Comp.State, Is.EqualTo(ModSuitState.Active));
            Assert.That(modSuit.AllPartsDeployed(suit), "a suit that is on has its plates out");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Anyone can take a Protean that isn't bound off a downed host with the suit still on, in the time tearing free takes, so
    /// its rider can't stop them by switching the suit back on.
    /// </summary>
    [Test]
    public async Task PulledOffDownedHostTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var modSuit = entities.System<ModSuitSystem>();
        var (mob, host) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var stripper = entities.SpawnAttachedTo("MobHuman", entities.GetComponent<TransformComponent>(host).Coordinates);
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            Entity<ModSuitComponent> suit = (harness, entities.GetComponent<ModSuitComponent>(harness));
            Assert.That(modSuit.TryDeployPart(suit, "head", null, silent: true));
            modSuit.ForceActivate(suit);
            Assert.That(inventory.CanUnequip(stripper, host, "back", out _), Is.False, "a sealed suit doesn't come off someone up and free");

            entities.System<MobStateSystem>().ChangeMobState(host, MobState.Critical);
            Assert.That(inventory.CanUnequip(stripper, host, "back", out _), "a downed host can't refuse, sealed or not");
            Assert.That(entities.System<SharedStrippableSystem>().GetStripTimeModifiers(stripper, host, harness, TimeSpan.FromSeconds(4)).Time,
                Is.EqualTo(entities.GetComponent<WGProteanWearableComponent>(mob).TearTime), "it takes as long as tearing free");
            Assert.That(inventory.TryUnequip(stripper, host, "back", silent: true));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), Is.False, "the Protean should let go");
            Assert.That(entities.HasComponent<WGProteanHostComponent>(host), Is.False);
            Assert.That(entities.System<WGProteanHarnessSystem>().GetHarness(mob)?.Comp2.State, Is.EqualTo(ModSuitState.Inactive));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A rider that isn't driving takes its share of every hit its host does, and none of what thin air or fire does to them.</summary>
    [Test]
    public async Task RiderSharesHitsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var damageable = entities.System<DamageableSystem>();
        var (mob, host) = await Spawn(pair);
        var blunt = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 10);
        float Hurt() => entities.GetComponent<DamageableComponent>(mob).TotalDamage.Float();

        await server.WaitAssertion(() =>
        {
            entities.System<SharedGodmodeSystem>().DisableGodmode(mob);
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));

            var before = Hurt();
            damageable.TryChangeDamage(host, blunt, interruptsDoAfters: false);
            Assert.That(Hurt(), Is.EqualTo(before).Within(0.01f), "what isn't a hit stays the host's");

            damageable.TryChangeDamage(host, blunt);
            Assert.That(Hurt(), Is.InRange(before + 1f, before + 6f), "about a third of a hit should reach the rider");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A hit on a sealed host that is one too many for the rider collapses it, and leaves nothing behind: the seed on the floor
    /// beside them, its harness on it, no plates, weave, line or binding on the host, their bag back on and the seal's alarm told.
    /// </summary>
    [Test]
    public async Task RiderCollapsesOnHostTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var containers = entities.System<SharedContainerSystem>();
        var modSuit = entities.System<ModSuitSystem>();
        var damageable = entities.System<DamageableSystem>();
        var (mob, host) = await Spawn(pair);
        await Attach(pair, host);
        var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
        EntityUid bag = default, wrench = default, seed = default;
        Entity<ModSuitComponent> suit = default;

        await server.WaitAssertion(() =>
        {
            entities.System<SharedGodmodeSystem>().DisableGodmode(mob);
            entities.System<WGNanomassSystem>().SetMass(mob, 100f);
            seed = entities.System<WGNanomassSystem>().GetSeed(mob)!.Value.Owner;
            (bag, var packed) = Pack(entities, host, "Wrench");
            wrench = packed[0];

            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host, true));
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            suit = (harness, entities.GetComponent<ModSuitComponent>(harness));
            foreach (var slot in suit.Comp.PartEntities.Keys.ToArray())
                Assert.That(modSuit.TryDeployPart(suit, slot, null, silent: true));
            modSuit.ForceActivate(suit);

            damageable.TryChangeDamage(mob, new DamageSpecifier(blunt, 74), ignoreResistances: true);
            Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), "74 is not enough");
            damageable.TryChangeDamage(host, new DamageSpecifier(blunt, 20), ignoreResistances: true);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var at = entities.System<SharedTransformSystem>().GetMapCoordinates(seed);
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob), "the hit on its host should have collapsed it");
                Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), Is.False);
                Assert.That(containers.IsEntityInContainer(seed), Is.False, "the seed should be on the floor");
                Assert.That(at.InRange(entities.System<SharedTransformSystem>().GetMapCoordinates(host), 1.5f), "beside its host");
                Assert.That(inventory.TryGetSlotEntity(mob, "back", out var worn) && worn == suit.Owner, "in its own harness");
                Assert.That(suit.Comp.State, Is.EqualTo(ModSuitState.Inactive));
                Assert.That(suit.Comp.PartEntities.Values.All(p => suit.Comp.PartsContainer.Contains(p)), "with every plate in it");

                var held = entities.GetComponent<WGProteanHarnessComponent>(suit.Owner);
                Assert.That(held.Host, Is.Null);
                Assert.That(held.Bound, Is.False);
                Assert.That(entities.HasComponent<WGProteanHostComponent>(host), Is.False);
                Assert.That(entities.HasComponent<Content.Shared._Starlight.CollectiveMind.CollectiveMindComponent>(host), Is.False, "the private line should close");
                Assert.That(inventory.TryGetSlotEntity(host, "jumpsuit", out _), Is.False, "the weave should go");
                Assert.That(inventory.TryGetSlotEntity(host, "back", out var back) && back == bag, "the host should have their bag back on");
                Assert.That(entities.GetComponent<StorageComponent>(bag).Container.Contains(wrench), "with what was in it, not spilled with the harness");
            });
        });
        await pair.Client.WaitAssertion(() => Assert.That(Popups(pair).Any(p => p.Contains("seal breaks") && p.Contains("fallen apart")),
            "the host should hear the seal go, and why"));

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The harness takes the place of a bag and takes in what it held. When the Protean leaves, the bag goes back on with
    /// whatever is left, and the host's stacks never merge into the Protean's.
    /// </summary>
    [Test]
    public async Task BagRoundTripTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var (bag, items) = Pack(entities, host, "Wrench", "Crowbar", "SheetSteel10");
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value.Owner;
            Assert.That(worn.TryWear(mob, host), "a bag shouldn't be in the way");

            var inside = entities.GetComponent<StorageComponent>(harness).Container;
            Assert.Multiple(() =>
            {
                Assert.That(inventory.TryGetSlotEntity(host, "back", out var back) && back == harness);
                Assert.That(items.All(i => inside.Contains(i)), "the harness should hold what the bag did");
                Assert.That(entities.System<SharedContainerSystem>().TryGetContainingContainer(bag, out var holder) && holder.Owner == harness
                    && holder.ID == WGProteanWornComponent.BagContainer, "and the bag itself, out of the way");
            });

            // One used up, and one more put in while it is worn.
            entities.DeleteEntity(items[0]);
            var added = entities.SpawnAttachedTo("Screwdriver", entities.GetComponent<TransformComponent>(host).Coordinates);
            Assert.That(entities.System<SharedStorageSystem>().Insert(harness, added, out _, playSound: false));

            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            var kept = entities.GetComponent<StorageComponent>(bag).Container;
            Assert.Multiple(() =>
            {
                Assert.That(inventory.TryGetSlotEntity(host, "back", out var back) && back == bag, "the bag should be back on");
                Assert.That(kept.ContainedEntities, Is.EquivalentTo(new[] { items[1], items[2] }), "with what is left of its contents");
                Assert.That(entities.GetComponent<StackComponent>(items[2]).Count, Is.EqualTo(10));
                Assert.That(inside.Contains(added), "what was stored in the harness leaves with it");
                Assert.That(inside.ContainedEntities.Any(i => entities.HasComponent<StackComponent>(i)), "as does the Protean's own steel");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What doesn't fit stays in the bag at the host's feet, and goes back on with the rest if it is still by them.</summary>
    [Test]
    public async Task BagOverflowTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value.Owner;
            var storage = entities.GetComponent<StorageComponent>(harness);
            entities.System<SharedContainerSystem>().EmptyContainer(storage.Container);
            storage.Grid = new List<Box2i> { new(0, 0, 1, 1) };
            var (bag, items) = Pack(entities, host, "Crowbar", "Wrench", "Screwdriver");

            Assert.That(worn.TryWear(mob, host));
            var stayed = items.Where(i => entities.GetComponent<StorageComponent>(bag).Container.Contains(i)).ToArray();
            Assert.That(stayed, Is.Not.Empty, "the test needs something that doesn't fit");
            Assert.That(stayed, Has.Length.LessThan(3), "and something that does");
            Assert.That(entities.System<SharedContainerSystem>().IsEntityInContainer(bag), Is.False, "the bag should be on the floor with it");

            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(inventory.TryGetSlotEntity(host, "back", out var back) && back == bag, "the bag should go back on");
            Assert.That(entities.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Is.EquivalentTo(items));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The offer is there for someone with a bag on, and greyed out with the reason for someone with anything else on their back.</summary>
    [Test]
    public async Task OfferRefusalShownTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var loc = server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>();
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host) = await Spawn(pair);
        await Attach(pair, host);

        await server.WaitAssertion(() =>
        {
            Pack(entities, host, "Wrench");
            var offer = OfferVerb(server, mob, host);
            Assert.That(offer, Is.Not.Null, "the offer should be there with a bag on");
            Assert.That(offer!.Disabled, Is.False);
            offer.Act!.Invoke();
            var state = (WGProteanAskEuiState) worn.OpenAsk(mob)!.GetNewState();
            Assert.That(state.Body, Does.Contain("backpack"), "the window should say what becomes of their bag");
            worn.OpenAsk(mob)!.HandleMessage(new WGProteanAskEuiMessage(false));

            Assert.That(inventory.TryUnequip(host, "back", silent: true, force: true));
            Assert.That(inventory.SpawnItemInSlot(host, "back", "JetpackBlue", silent: true, force: true));
            offer = OfferVerb(server, mob, host);
            Assert.That(offer, Is.Not.Null, "a refusal should be shown, not hidden");
            Assert.That(offer!.Disabled);
            Assert.That(offer.Message, Is.EqualTo(loc.GetString("wg-protean-offer-no-room")));
            Assert.That(worn.TryWear(mob, host), Is.False, "a jetpack isn't a bag");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Leaving a host it has sealed in takes two presses within three seconds; an unsealed one takes one.</summary>
    [Test]
    public async Task LeaveConfirmTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var modSuit = entities.System<ModSuitSystem>();
        var (mob, host) = await Spawn(pair);
        await Attach(pair, host);

        bool Press()
        {
            entities.EventBus.RaiseLocalEvent(mob, new WGProteanLeaveActionEvent { Performer = mob });
            return !entities.HasComponent<WGProteanWornComponent>(mob);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            Assert.That(Press(), "nothing is sealed, so one press will do");

            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            Entity<ModSuitComponent> suit = (harness, entities.GetComponent<ModSuitComponent>(harness));
            Assert.That(modSuit.TryDeployPart(suit, "head", null, silent: true));
            modSuit.ForceActivate(suit);
            Assert.That(Press(), Is.False, "the first press only warns");
        });
        await pair.RunSeconds(3.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Press(), Is.False, "a press this late is a first one again");
            Assert.That(Press(), "the second lets go");
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Popups(pair).Any(p => p.Contains("seal breaks")), "the host should hear the seal go"));

        await pair.CleanReturnAsync();
    }

    /// <summary>A rider nobody bound is told its host went under, and its Take control lights up until they come round.</summary>
    [Test]
    public async Task HostDownToldTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var mobState = entities.System<MobStateSystem>();
        var (mob, host) = await Spawn(pair);
        await Attach(pair, mob);

        bool Lit()
        {
            var control = entities.GetComponent<WGProteanWornComponent>(mob).Actions
                .Single(a => entities.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "ActionWGProteanControl");
            return entities.System<SharedActionsSystem>().TryGetActionData(control, out var data) && data.Toggled;
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            Assert.That(Lit(), Is.False);
            mobState.ChangeMobState(host, MobState.Critical);
            Assert.That(Lit(), "it should show it can take the body now");
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Popups(pair).Any(p => p.Contains("gone under")), "the rider should be told"));

        await server.WaitAssertion(() =>
        {
            mobState.ChangeMobState(host, MobState.Alive);
            Assert.That(Lit(), Is.False, "and not once they are up again");
            entities.AddComponent<SleepingComponent>(host);
        });
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() => Assert.That(Lit(), "a sleeper can't answer for their body either"));

        await pair.CleanReturnAsync();
    }

    /// <summary>Anyone looking at a host reads that something in the suit is awake, or while it drives them that the suit is walking.</summary>
    [Test]
    public async Task BystanderExamineTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var examine = entities.System<ExamineSystemShared>();
        var minds = entities.System<SharedMindSystem>();
        var (mob, host) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var bystander = entities.SpawnAttachedTo("MobHuman", entities.GetComponent<TransformComponent>(host).Coordinates);
            minds.TransferTo(minds.CreateMind(null, "Protean").Owner, mob);
            string Read(EntityUid who) => examine.GetExamineText(host, who).ToString();

            Assert.That(Read(bystander), Does.Not.Contain("behind the plates"));
            var worn = entities.System<WGProteanWornSystem>();
            Assert.That(worn.TryWear(mob, host));
            Assert.That(Read(bystander), Does.Contain("A light moves behind the plates. Something in there is awake."));
            Assert.That(Read(mob), Does.Not.Contain("behind the plates"), "it is the something");

            Assert.That(worn.TryStartControl((mob, entities.GetComponent<WGProteanWornComponent>(mob)), true));
            Assert.That(Read(bystander), Does.Contain("Their suit is doing the walking.").And.Not.Contain("behind the plates"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Presses a worn Protean's movement assist; whether it took.</summary>
    private static bool Hurry(IEntityManager entities, EntityUid mob)
    {
        var ev = new WGProteanAssistActionEvent { Performer = mob };
        entities.EventBus.RaiseLocalEvent(mob, ev);
        return ev.Handled;
    }

    /// <summary>The verb a Protean offers itself to someone with, greyed out or not.</summary>
    private static Verb OfferVerb(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid mob, EntityUid host)
    {
        var text = server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString("wg-protean-offer-verb");
        return server.EntMan.System<SharedVerbSystem>().GetLocalVerbs(host, mob, typeof(InnateVerb)).FirstOrDefault(v => v.Text == text);
    }

    private static void Offer(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid mob, EntityUid host)
    {
        var verb = OfferVerb(server, mob, host);
        Assert.That(verb, Is.Not.Null, "the Protean should be able to offer itself");
        verb!.Act!.Invoke();
    }

    /// <summary>Puts a backpack holding these on someone.</summary>
    private static (EntityUid Bag, EntityUid[] Items) Pack(IEntityManager entities, EntityUid host, params string[] contents)
    {
        var coords = entities.GetComponent<TransformComponent>(host).Coordinates;
        var bag = entities.SpawnAttachedTo("ClothingBackpack", coords);
        var items = contents.Select(proto => entities.SpawnAttachedTo(proto, coords)).ToArray();
        foreach (var item in items)
            Assert.That(entities.System<SharedStorageSystem>().Insert(bag, item, out _, playSound: false, stackAutomatically: false), "the test needs it in the bag");
        Assert.That(entities.System<InventorySystem>().TryEquip(host, bag, "back", silent: true, force: true));
        return (bag, items);
    }

    /// <summary>Puts the pair's player into a mob.</summary>
    private static async Task Attach(Pair.TestPair pair, EntityUid uid)
    {
        await pair.Server.WaitPost(() =>
        {
            var minds = pair.Server.EntMan.System<SharedMindSystem>();
            var session = pair.Player!;
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, uid);
        });
        await pair.RunTicksSync(5);
    }

    /// <summary>The popups the pair's client has on screen.</summary>
    private static string[] Popups(Pair.TestPair pair)
    {
        return pair.Client.System<PopupSystem>().WorldLabels.Select(l => l.Text).ToArray();
    }
}
