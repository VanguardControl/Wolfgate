using System.Linq;
using Content.Server._WG.Proteans;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Players;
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
            mob = entities.SpawnEntity(Protean, map.GridCoords);
            host = entities.SpawnEntity("MobHuman", map.GridCoords);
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
            var stripper = entities.SpawnEntity("MobHuman", entities.GetComponent<TransformComponent>(host).Coordinates);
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
            var bag = entities.SpawnEntity("ClothingBackpack", entities.GetComponent<TransformComponent>(host).Coordinates);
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
            other = entities.SpawnEntity("MobHuman", entities.GetComponent<TransformComponent>(host).Coordinates);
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

            consent.ConsentSettings.Toggles["WGProteanBinding"] = "on";
            Assert.That(entities.System<SharedVerbSystem>().GetLocalVerbs(harness, host, typeof(Verb))
                .Any(v => v.Text == tear), Is.False, "with the toggle on, there is no tearing free");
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

            var ev = new WGProteanAssistActionEvent { Assist = WGProteanAssist.Construction, Performer = mob };
            entities.EventBus.RaiseLocalEvent(mob, ev);
            var speed = new Content.Shared._WG.ArmorSpecialization.WGToolSpeedEvent();
            entities.EventBus.RaiseLocalEvent(host, ref speed);
            Assert.That(speed.Multiplier, Is.GreaterThan(1.3f), "the construction assist should speed the host's tools");

            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(entities.HasComponent<WGProteanAssistComponent>(host), Is.False, "leaving should end the assist");

            Assert.That(worn.TryWear(mob, host));
            var again = new WGProteanAssistActionEvent { Assist = WGProteanAssist.Movement, Performer = mob };
            entities.EventBus.RaiseLocalEvent(mob, again);
            Assert.That(again.Handled, Is.False, "wearing again should not reset the cooldown");
        });

        await pair.CleanReturnAsync();
    }
}
