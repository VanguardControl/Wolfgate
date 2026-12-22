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
using Content.Shared.Players;
using Content.Shared.Strip;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>Being worn: on and off a host, the host's ways out, contact and the assists.</summary>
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

    /// <summary>
    /// A bind window answered after the Protean moved to someone else binds nobody, and a second window can't be
    /// opened while one waits.
    /// </summary>
    [Test]
    public async Task StaleBindWindowTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var minds = entities.System<SharedMindSystem>();
        var (mob, host) = await Spawn(pair);
        EntityUid other = default;

        await server.WaitPost(() =>
        {
            other = entities.SpawnAttachedTo("MobHuman", entities.GetComponent<TransformComponent>(host).Coordinates);
            var session = pair.Player!;
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, host);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(worn.TryWear(mob, host));
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            entities.EventBus.RaiseLocalEvent(mob, new WGProteanBindActionEvent { Performer = mob });
            var ask = worn.OpenAsk(mob);
            Assert.That(ask, Is.Not.Null, "the host should be asked");

            entities.EventBus.RaiseLocalEvent(mob, new WGProteanBindActionEvent { Performer = mob });
            Assert.That(worn.OpenAsk(mob), Is.SameAs(ask), "a second window should not open while the first waits");

            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(worn.TryWear(mob, other));
            ask!.HandleMessage(new WGProteanAskEuiMessage(true));
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<WGProteanHarnessComponent>(harness).Bound, Is.False, "the yes was for someone else");
                Assert.That(worn.OpenAsk(mob), Is.Null, "the answered window should be gone");
            });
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

    /// <summary>The bind window says whether there is a way out, and after a no the same question waits before it can be put again.</summary>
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

        void Bind() => entities.EventBus.RaiseLocalEvent(mob, new WGProteanBindActionEvent { Performer = mob });
        string Body() => ((WGProteanAskEuiState) worn.OpenAsk(mob)!.GetNewState()).Body;

        await server.WaitAssertion(() =>
        {
            entities.GetComponent<WGProteanWearableComponent>(mob).AskAgainDelay = TimeSpan.FromSeconds(1);
            var consent = entities.EnsureComponent<ConsentComponent>(host);
            consent.ConsentSettings.Toggles["WGProteanBinding"] = "on";
            Assert.That(worn.TryWear(mob, host));
            var name = Content.Shared.IdentityManagement.Identity.Name(mob, entities, host);

            Bind();
            Assert.That(Body(), Is.EqualTo(loc.GetString("wg-protean-bind-body-fast", ("name", name))), "the toggle leaves no way out, so the window says so");
            worn.OpenAsk(mob)!.HandleMessage(new WGProteanAskEuiMessage(false));

            Bind();
            Assert.That(worn.OpenAsk(mob), Is.Null, "a no shouldn't be asked again at once");
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            entities.GetComponent<ConsentComponent>(host).ConsentSettings.Toggles["WGProteanBinding"] = "off";
            var name = Content.Shared.IdentityManagement.Identity.Name(mob, entities, host);
            Bind();
            Assert.That(worn.OpenAsk(mob), Is.Not.Null, "it may ask again later");
            Assert.That(Body(), Is.EqualTo(loc.GetString("wg-protean-bind-body", ("name", name))));

            worn.OpenAsk(mob)!.HandleMessage(new WGProteanAskEuiMessage(true));
            Assert.That(entities.GetComponent<WGProteanHarnessComponent>(entities.GetComponent<WGProteanWornComponent>(mob).Harness).Bound);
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
            Assert.That(worn.TryWear(mob, host));
            entities.EventBus.RaiseLocalEvent(mob, new WGProteanBindActionEvent { Performer = mob });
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

            entities.GetComponent<WGProteanWearableComponent>(mob).ContactSaving = 0.5f;
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            Assert.That(entities.GetComponent<WGProteanHarnessComponent>(harness).Contact, Is.EqualTo(1), "the weave touches");
            var examine = entities.System<ExamineSystemShared>();
            Assert.Multiple(() =>
            {
                Assert.That(examine.GetExamineText(harness, host).ToString(), Does.Contain("Contact 1 of 5"), "the host reads it on the harness");
                Assert.That(examine.GetExamineText(host, mob).ToString(), Does.Contain("Contact 1 of 5"), "the Protean reads it on its host");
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
            Assert.That(wornSpent, Is.InRange(1.5f, aloneSpent * 0.75f), "one slot at a half saving should halve the upkeep");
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

    /// <summary>Contact counts the slots the Protean fills with nothing under it, and an assist speeds the host.</summary>
    [Test]
    public async Task ContactAndAssistTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value.Owner;
            var suit = entities.GetComponent<Content.Shared._WG.Modsuits.Components.ModSuitComponent>(harness);
            Assert.That(worn.Contact((harness, suit)), Is.Zero, "a Protean in its own plates has no contact");

            Assert.That(worn.TryWear(mob, host));
            Assert.That(worn.Contact((harness, suit)), Is.EqualTo(1), "only the weave touches an unsuited host");

            Assert.That(Assist(entities, mob, WGProteanAssist.Construction));
            var speed = new Content.Shared._WG.ArmorSpecialization.WGToolSpeedEvent();
            entities.EventBus.RaiseLocalEvent(host, ref speed);
            Assert.That(speed.Multiplier, Is.GreaterThan(1.3f), "the construction assist should speed the host's tools");

            Assert.That(Assist(entities, mob, WGProteanAssist.Movement), "an assist that is on shouldn't lock the movement one out");
            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(entities.HasComponent<WGProteanAssistComponent>(host), Is.False, "leaving should end the assists");

            Assert.That(worn.TryWear(mob, host));
            Assert.That(Assist(entities, mob, WGProteanAssist.Movement), Is.False, "wearing again should not reset the cooldown");
            Assert.That(Assist(entities, mob, WGProteanAssist.Medical), "nor should the cooldown touch the others");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Shots, assists and tending are off the bar and in wheels, which list them, do what is picked and light while one is on.</summary>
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

            string[] assists = ["ActionWGProteanAssistMovement", "ActionWGProteanAssistMedical", "ActionWGProteanAssistConstruction"];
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

            Assert.That(Data("ActionWGProteanAssistWheel").Toggled, Is.False);
            Assert.That(wheels.TrySelect(mob, "ActionWGProteanAssistConstruction"));
            Assert.That(entities.GetComponent<WGProteanAssistComponent>(host).Held, Is.EqualTo(WGProteanAssist.Construction));
            Assert.That(Data("ActionWGProteanAssistWheel").Toggled, "the wheel should light with its assist");
            Assert.That(wheels.TrySelect(mob, "ActionWGProteanAssistConstruction"));
            Assert.That(entities.GetComponent<WGProteanAssistComponent>(host).Held, Is.EqualTo(WGProteanAssist.Construction),
                "a second pick inside the cooldown should do nothing");

            Assert.That(wheels.TrySelect(mob, "ActionWGProteanWhip"), Is.False, "only what a wheel holds can be picked");
            entities.System<WGProteanWornSystem>().Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(wheels.TrySelect(mob, "ActionWGProteanAssistConstruction"), Is.False, "the wheels go with the host");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The medical and construction assists are switches, one on at a time, paid by the second and off when thin.</summary>
    [Test]
    public async Task AssistToggleTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var (mob, host) = await Spawn(pair);
        var before = 0f;

        bool Lit(string action)
        {
            var uid = entities.GetComponent<WGProteanWornComponent>(mob).Actions
                .Single(a => entities.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == action);
            return entities.System<SharedActionsSystem>().TryGetActionData(uid, out var data) && data.Toggled;
        }

        WGProteanAssist? Held() => entities.TryGetComponent(host, out WGProteanAssistComponent assist) ? assist.Held : null;

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            entities.GetComponent<WGNanomassComponent>(mob).Upkeep = 0f;
            entities.GetComponent<WGProteanWearableComponent>(mob).AssistUpkeep = 1f;

            Assert.That(Assist(entities, mob, WGProteanAssist.Construction));
            Assert.That(Lit("ActionWGProteanAssistConstruction"), "the action should show it is on");
            Assert.That(Assist(entities, mob, WGProteanAssist.Medical));
            Assert.Multiple(() =>
            {
                Assert.That(Held(), Is.EqualTo(WGProteanAssist.Medical), "the second should replace the first");
                Assert.That(Lit("ActionWGProteanAssistMedical"));
                Assert.That(Lit("ActionWGProteanAssistConstruction"), Is.False);
            });

            Assert.That(Assist(entities, mob, WGProteanAssist.Medical));
            Assert.That(Held(), Is.Null, "pressing it again should turn it off");
            Assert.That(Lit("ActionWGProteanAssistMedical"), Is.False);

            Assert.That(Assist(entities, mob, WGProteanAssist.Medical));
            before = nanomass.GetMass(mob);
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(before - nanomass.GetMass(mob), Is.InRange(2.5f, 5.5f), "an assist that is on costs mass");
            Assert.That(Held(), Is.EqualTo(WGProteanAssist.Medical), "and stays on");
            nanomass.SetMass(mob, 3f);
            Assert.That(Held(), Is.Null, "running thin should turn it off");
            Assert.That(Lit("ActionWGProteanAssistMedical"), Is.False);
            Assert.That(Assist(entities, mob, WGProteanAssist.Medical), Is.False, "and it can't be turned on while thin");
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
            Assert.That(Assist(entities, mob, WGProteanAssist.Construction));
            Assert.That(blocker.CanAttack(host) && blocker.CanThrow(host, wrench), "only the movement assist holds the hands");

            entities.GetComponent<WGProteanWearableComponent>(mob).MovementTime = TimeSpan.FromSeconds(1);
            Assert.That(Assist(entities, mob, WGProteanAssist.Movement));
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
            Assert.That(entities.GetComponent<WGProteanAssistComponent>(host).Held, Is.EqualTo(WGProteanAssist.Construction),
                "the other assist should still be on");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Presses one of a worn Protean's assists; whether it took.</summary>
    private static bool Assist(IEntityManager entities, EntityUid mob, WGProteanAssist kind)
    {
        var ev = new WGProteanAssistActionEvent { Assist = kind, Performer = mob };
        entities.EventBus.RaiseLocalEvent(mob, ev);
        return ev.Handled;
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
