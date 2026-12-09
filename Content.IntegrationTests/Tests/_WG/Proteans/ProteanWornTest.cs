using System.Linq;
using Content.Server._WG.Proteans;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory;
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

    /// <summary>A host going critical sheds the Protean.</summary>
    [Test]
    public async Task ReleasedOnCriticalTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host));
            entities.System<Content.Shared.Mobs.Systems.MobStateSystem>().ChangeMobState(host, Content.Shared.Mobs.MobState.Critical);
            Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), Is.False, "the Protean should let go");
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
            Assert.That(worn.TryWear(mob, host));
            var harness = entities.GetComponent<WGProteanWornComponent>(mob).Harness;
            var suit = entities.GetComponent<Content.Shared._WG.Modsuits.Components.ModSuitComponent>(harness);
            Assert.That(worn.Contact((harness, suit)), Is.EqualTo(1), "only the weave touches an unsuited host");

            var ev = new WGProteanAssistActionEvent { Assist = WGProteanAssist.Construction, Performer = mob };
            entities.EventBus.RaiseLocalEvent(mob, ev);
            var speed = new Content.Shared._WG.ArmorSpecialization.WGToolSpeedEvent();
            entities.EventBus.RaiseLocalEvent(host, ref speed);
            Assert.That(speed.Multiplier, Is.GreaterThan(1.3f), "the construction assist should speed the host's tools");
        });

        await pair.CleanReturnAsync();
    }
}
