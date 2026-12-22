using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server._WG.Proteans;
using Content.Server.Chat.Systems;
using Content.Shared._Starlight.CollectiveMind;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Chat;
using Content.Shared.Cuffs;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>A Protean wearing one other Protean: riding inside the host's harness, one level only, and every way off.</summary>
[TestFixture]
[TestOf(typeof(WGProteanWornSystem))]
public sealed class ProteanStackTest
{
    private const string Protean = "MobWGProtean";

    private sealed record Rig(EntityUid Rider, EntityUid Host, TestMapData Map);

    /// <summary>Two Proteans in godmode with their harnesses grown, the rider a little way off the host.</summary>
    private static async Task<Rig> Spawn(Pair.TestPair pair)
    {
        var map = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        EntityUid rider = default, host = default;
        await pair.Server.WaitPost(() =>
        {
            rider = entities.SpawnAttachedTo(Protean, map.GridCoords.Offset(new Vector2(1f, 0f)));
            host = entities.SpawnAttachedTo(Protean, map.GridCoords);
            var godmode = entities.System<SharedGodmodeSystem>();
            godmode.EnableGodmode(rider);
            godmode.EnableGodmode(host);
        });
        await pair.RunTicksSync(5);
        await pair.Server.WaitPost(() =>
        {
            entities.System<WGNanomassSystem>().SetMass(rider, 100f);
            entities.System<WGNanomassSystem>().SetMass(host, 100f);
        });
        return new Rig(rider, host, map);
    }

    private static EntityUid Harness(IEntityManager entities, EntityUid protean)
    {
        return entities.System<WGProteanHarnessSystem>().GetHarness(protean)!.Value.Owner;
    }

    /// <summary>The rider stands free in its own harness again, and the host carries nothing.</summary>
    private static void AssertFree(IEntityManager entities, EntityUid rider, EntityUid riderHarness, EntityUid host)
    {
        var containers = entities.System<SharedContainerSystem>();
        Assert.Multiple(() =>
        {
            Assert.That(entities.Deleted(rider), Is.False, "the rider must not be lost");
            Assert.That(entities.HasComponent<WGProteanWornComponent>(rider), Is.False, "the rider should have let go");
            Assert.That(entities.HasComponent<WGProteanHostComponent>(host), Is.False);
            Assert.That(entities.System<InventorySystem>().TryGetSlotEntity(rider, "back", out var back) && back == riderHarness,
                "the rider should wear its own harness again");
            Assert.That(entities.GetComponent<WGProteanHarnessComponent>(riderHarness).Host, Is.Null);
            Assert.That(containers.TryGetContainingContainer(riderHarness, out var holder) && holder.ID == WGProteanWornComponent.StackContainer,
                Is.False, "the rider's harness should be out of the host's");
        });
    }

    /// <summary>Worn, the rider's harness sits in the host's own, with no plates, weave or contact, and the rider runs the host's suit.</summary>
    [Test]
    public async Task WearTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var containers = entities.System<SharedContainerSystem>();
        var modSuit = entities.System<ModSuitSystem>();
        var (rider, host, _) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var riderHarness = Harness(entities, rider);
            var hostHarness = Harness(entities, host);
            Assert.That(worn.TryWear(rider, host), "a Protean should be able to wear a Protean");

            var riderSuit = entities.GetComponent<ModSuitComponent>(riderHarness);
            var hostSuit = entities.GetComponent<ModSuitComponent>(hostHarness);
            var tear = server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString("wg-protean-tear-verb");
            Assert.Multiple(() =>
            {
                Assert.That(entities.System<InventorySystem>().TryGetSlotEntity(host, "back", out var back) && back == hostHarness,
                    "the host keeps its own harness on");
                Assert.That(containers.TryGetContainingContainer(riderHarness, out var holder)
                    && holder.Owner == hostHarness && holder.ID == WGProteanWornComponent.StackContainer,
                    "the rider's harness should be inside the host's");
                Assert.That(containers.TryGetContainingContainer(rider, out var seat) && seat.Owner == riderHarness,
                    "the rider should be inside its own harness");
                Assert.That(entities.GetComponent<WGProteanHostComponent>(host).Protean, Is.EqualTo(rider));
                Assert.That(entities.GetComponent<WGProteanWornComponent>(rider).HostWeave, Is.Null, "no weave grows on a Protean host");
                Assert.That(riderSuit.Wearer, Is.Null, "the rider's plates have nothing to close over");
                Assert.That(modSuit.GetDeployedParts((riderHarness, riderSuit)).Any(), Is.False);
                Assert.That(worn.Contact((riderHarness, riderSuit)), Is.Zero, "no contact on a Protean host");
                Assert.That(modSuit.IsOperator((hostHarness, hostSuit), rider), "the rider can run the host's suit");
                Assert.That(entities.System<SharedVerbSystem>().GetLocalVerbs(hostHarness, host, typeof(Verb)).Any(v => v.Text == tear),
                    "the host should find the tear-free verb on its own harness");
            });

            var window = new WGProteanSuitActionEvent { Performer = rider };
            entities.EventBus.RaiseLocalEvent(rider, window);
        });

        await pair.RunTicksSync(30);
        await server.WaitAssertion(() => Assert.That(
            entities.System<SharedUserInterfaceSystem>().IsUiOpen(Harness(entities, host), ModSuitUiKey.Key, rider),
            "the host's suit window should stay open for the rider"));

        await pair.CleanReturnAsync();
    }

    /// <summary>The rider's abilities act from where the host stands, and it guides their tools.</summary>
    [Test]
    public async Task AbilityFromHostTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var transform = entities.System<SharedTransformSystem>();
        var (rider, host, _) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(rider, host));
            var action = entities.GetComponent<WGProteanAbilitiesComponent>(rider).ActionEntities
                .Single(a => entities.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "ActionWGProteanDecoy");
            Assert.That(entities.System<SharedActionsSystem>().TryGetActionData(action, out var data));

            var decoys = entities.EntityQuery<WGHoloDecoyComponent>().Count();
            var decoy = new WGProteanDecoyActionEvent { Performer = rider, Action = (action, data!) };
            entities.EventBus.RaiseLocalEvent(rider, decoy);
            Assert.That(decoy.Handled, "the rider's decoy should split off");

            var copy = entities.EntityQueryEnumerator<WGHoloDecoyComponent>();
            EntityUid? split = null;
            while (copy.MoveNext(out var uid, out var holo))
            {
                if (holo.Source == host)
                    split = uid;
            }

            Assert.That(entities.EntityQuery<WGHoloDecoyComponent>().Count(), Is.EqualTo(decoys + 1));
            Assert.That(split, Is.Not.Null, "the decoy should copy the host");
            var at = transform.GetMapCoordinates(split!.Value).Position;
            var hostAt = transform.GetMapCoordinates(host).Position;
            Assert.That((at - hostAt).Length(), Is.LessThan(0.1f), "the decoy should split off where the host stands");

            var speed = new Content.Shared._WG.ArmorSpecialization.WGToolSpeedEvent();
            entities.EventBus.RaiseLocalEvent(host, ref speed);
            Assert.That(speed.Multiplier, Is.GreaterThan(1.1f), "a rider should guide a Protean host's tools too");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A rider and its Protean host have the private line both ways, and the host's follows its player into their pet;
    /// while the rider drives, its own gauge is on the host's body, which has its own back after.
    /// </summary>
    [Test]
    public async Task LineAndGaugeTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var minds = entities.System<SharedMindSystem>();
        var chat = entities.System<ChatSystem>();
        var worn = entities.System<WGProteanWornSystem>();
        var pets = entities.System<WGProteanPetSystem>();
        var alerts = entities.System<AlertsSystem>();
        var dummies = await server.AddDummySessions(1);
        var (rider, host, _) = await Spawn(pair);
        EntityUid pet = default;

        short? Gauge(EntityUid uid) => alerts.GetActiveAlerts(uid)!.Values.Single(a => a.Type == "WGProteanMass").Severity;
        void Say(EntityUid from, string message) =>
            chat.TrySendInGameICMessage(from, $"+ {message}", InGameICChatType.CollectiveMind, ChatTransmitRange.Normal);

        await server.WaitAssertion(() =>
        {
            minds.WipeMind(pair.Player!.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Host").Owner, host);
            minds.TransferTo(minds.CreateMind(dummies[0].UserId, "Rider").Owner, rider);
            Assert.That(worn.TryWear(rider, host));
            pet = pets.TrySplit((host, entities.GetComponent<WGProteanPetsComponent>(host)))!.Value;
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History.Clear());

        await server.WaitAssertion(() =>
        {
            Say(rider, "lanterns");
            Say(host, "harbour");
            Assert.That(pets.TryFocus((host, entities.GetComponent<WGProteanPetsComponent>(host))));
            Say(rider, "kettle");
            Say(pet, "meadow");
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var heard = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History
                .Where(h => h.Msg.Channel == ChatChannel.CollectiveMind).Select(h => h.Msg.Message.ToLowerInvariant()).ToArray();
            Assert.That(heard, Is.EqualTo(new[] { "lanterns", "harbour", "kettle", "meadow" }));
        });

        await server.WaitAssertion(() =>
        {
            pets.Unfocus((pet, entities.GetComponent<WGProteanPetComponent>(pet)));
            Assert.That(entities.HasComponent<CollectiveMindComponent>(pet), Is.False, "the line leaves the pet with the player");

            entities.System<WGNanomassSystem>().SetMass(host, 80f);
            entities.System<WGNanomassSystem>().SetMass(rider, 40f);
            Assert.That(Gauge(host), Is.EqualTo(8));
            Assert.That(worn.TryStartControl((rider, entities.GetComponent<WGProteanWornComponent>(rider)), true));
            Assert.That(Gauge(host), Is.EqualTo(4), "the rider's gauge takes the place of the host's");
            entities.System<WGNanomassSystem>().SetMass(host, 70f);
            Assert.That(Gauge(host), Is.EqualTo(4), "and the host's doesn't come back over it");
            worn.EndControl(host);
            Assert.That(Gauge(host), Is.EqualTo(7), "until the rider lets go");

            worn.Leave((rider, entities.GetComponent<WGProteanWornComponent>(rider)));
            Assert.That(entities.HasComponent<CollectiveMindComponent>(host) || entities.HasComponent<CollectiveMindComponent>(rider), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>One level only: a worn Protean can't carry, and a carrying one can't be worn or change form.</summary>
    [Test]
    public async Task SecondLevelRefusedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var (rider, host, map) = await Spawn(pair);
        EntityUid third = default, human = default;

        await server.WaitPost(() =>
        {
            third = entities.SpawnAttachedTo(Protean, map.GridCoords);
            human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(third);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(worn.TryWear(rider, host));
            Assert.Multiple(() =>
            {
                Assert.That(worn.TryWear(third, rider), Is.False, "a worn Protean can't take a rider");
                Assert.That(worn.TryWear(host, human), Is.False, "a Protean carrying a rider can't be worn");
                Assert.That(worn.TryWear(host, third), Is.False, "nor by another Protean");
                Assert.That(worn.TryWear(third, host), Is.False, "a host carries one rider");
                Assert.That(entities.HasComponent<WGProteanWornComponent>(third), Is.False);
                Assert.That(entities.HasComponent<WGProteanWornComponent>(host), Is.False);
                Assert.That(entities.HasComponent<WGProteanHostComponent>(human), Is.False);
                Assert.That(entities.GetComponent<WGProteanHostComponent>(host).Protean, Is.EqualTo(rider));
                Assert.That(entities.System<WGProteanFormsSystem>().TryPuddle((host, entities.GetComponent<WGProteanFormsComponent>(host))),
                    Is.Null, "a host can't pool with a rider in its harness");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The host opens its rider's storage from its own harness and keeps it open; nobody else can, nor once the rider is off.</summary>
    [Test]
    public async Task RiderStorageTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var ui = entities.System<SharedUserInterfaceSystem>();
        var verbs = entities.System<SharedVerbSystem>();
        var containers = entities.System<SharedContainerSystem>();
        var (rider, host, map) = await Spawn(pair);
        var text = server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString("wg-protean-rider-storage-verb");
        EntityUid riderHarness = default, hostHarness = default;
        Verb open = null;

        Verb Find(EntityUid user) => verbs.GetLocalVerbs(hostHarness, user, typeof(ActivationVerb)).FirstOrDefault(v => v.Text == text);
        bool IsOpen() => ui.IsUiOpen(riderHarness, StorageComponent.StorageUiKey.Key, host);

        await server.WaitAssertion(() =>
        {
            riderHarness = Harness(entities, rider);
            hostHarness = Harness(entities, host);
            Assert.That(Find(host), Is.Null, "there is no rider yet");
            Assert.That(worn.TryWear(rider, host));

            var human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(Find(human), Is.Null, "someone who can't open the host's storage can't open its rider's");
            open = Find(host);
            Assert.That(open, Is.Not.Null, "the host should be offered its rider's storage");
            open!.Act!.Invoke();
            Assert.That(IsOpen(), "the rider's storage should open");
            Assert.That(containers.TryGetContainingContainer(riderHarness, out var holder) && containers.Remove(riderHarness, holder), Is.False,
                "the host can't pull the rider's harness out by it");
        });

        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(IsOpen(), "it should stay open");
            worn.Leave((rider, entities.GetComponent<WGProteanWornComponent>(rider)));
            Assert.That(IsOpen(), Is.False, "the rider takes its storage with it");
            open!.Act!.Invoke();
            Assert.That(IsOpen(), Is.False, "a menu left open from before opens nothing");
            Assert.That(Find(host), Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A rider inside a cuffed Protean's harness is out of the strip menu's reach, so there is a verb to pull it off them; it
    /// isn't there while they can refuse.
    /// </summary>
    [Test]
    public async Task PulledOffTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (rider, host, map) = await Spawn(pair);
        var text = server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString("wg-protean-pry-verb");
        EntityUid riderHarness = default;

        await server.WaitAssertion(() =>
        {
            riderHarness = Harness(entities, rider);
            entities.GetComponent<WGProteanWearableComponent>(rider).TearTime = TimeSpan.FromSeconds(1);
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(rider, host));
            var puller = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(puller);
            Verb Find() => entities.System<SharedVerbSystem>().GetLocalVerbs(host, puller, typeof(InteractionVerb)).FirstOrDefault(v => v.Text == text);
            Assert.That(Find(), Is.Null, "a host up and free can refuse");

            var cuffs = entities.SpawnAttachedTo("Handcuffs", map.GridCoords);
            Assert.That(entities.System<SharedCuffableSystem>().TryAddNewCuffs(host, puller, cuffs));
            var pull = Find();
            Assert.That(pull, Is.Not.Null, "a cuffed one can't");
            pull!.Act!.Invoke();
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() => AssertFree(entities, rider, riderHarness, host));
        await pair.CleanReturnAsync();
    }

    /// <summary>A host that collapses puts its rider down first, standing in its own harness.</summary>
    [Test]
    public async Task HostCollapseTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (rider, host, _) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var riderHarness = Harness(entities, rider);
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(rider, host));
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(host));

            Assert.That(entities.HasComponent<WGProteanDormantComponent>(host), "the host should have collapsed");
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(rider), Is.False, "the rider stays whole");
            AssertFree(entities, rider, riderHarness, host);
            Assert.That(entities.System<SharedContainerSystem>().IsEntityInContainer(rider), Is.False, "the rider should stand on the floor");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The rider leaving, and the rider collapsing, both leave the host as it was.</summary>
    [Test]
    public async Task RiderLeaveTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var containers = entities.System<SharedContainerSystem>();
        var (rider, host, _) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var riderHarness = Harness(entities, rider);
            var hostHarness = Harness(entities, host);
            Assert.That(worn.TryWear(rider, host));
            worn.Leave((rider, entities.GetComponent<WGProteanWornComponent>(rider)));

            AssertFree(entities, rider, riderHarness, host);
            Assert.Multiple(() =>
            {
                Assert.That(containers.IsEntityInContainer(rider), Is.False);
                Assert.That(entities.GetComponent<ModSuitComponent>(riderHarness).Wearer, Is.EqualTo(rider), "the rider's suit is its own again");
                Assert.That(entities.System<InventorySystem>().TryGetSlotEntity(host, "back", out var back) && back == hostHarness,
                    "the host keeps its harness");
            });

            Assert.That(worn.TryWear(rider, host), "the rider can climb back on");
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(rider));
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(rider), "the rider should have collapsed");
                Assert.That(entities.HasComponent<WGProteanWornComponent>(rider), Is.False, "it should have let go first");
                Assert.That(entities.HasComponent<WGProteanHostComponent>(host), Is.False);
                Assert.That(containers.TryGetContainingContainer(riderHarness, out var holder) && holder.Owner == hostHarness,
                    Is.False, "its harness should be out of the host's");
                Assert.That(entities.HasComponent<WGProteanSeedComponent>(containers.TryGetContainingContainer(rider, out var seed) ? seed.Owner : EntityUid.Invalid),
                    "the rider should be in its seed, not in a harness");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Deleting the rider takes only its harness; deleting the host, or forcing its harness off, puts the rider down.</summary>
    [Test]
    public async Task DeletionTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var inventory = entities.System<InventorySystem>();
        var (rider, host, map) = await Spawn(pair);
        EntityUid riderHarness = default, second = default, third = default;

        await server.WaitAssertion(() =>
        {
            riderHarness = Harness(entities, rider);
            var hostHarness = Harness(entities, host);
            Assert.That(worn.TryWear(rider, host));
            entities.DeleteEntity(rider);
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanHostComponent>(host), Is.False);
                Assert.That(entities.Deleted(riderHarness) || entities.IsQueuedForDeletion(riderHarness), "the rider's harness goes with it");
                Assert.That(inventory.TryGetSlotEntity(host, "back", out var back) && back == hostHarness, "the host keeps its harness");
                Assert.That(entities.Deleted(hostHarness) || entities.IsQueuedForDeletion(hostHarness), Is.False);
            });

            second = entities.SpawnAttachedTo(Protean, map.GridCoords.Offset(new Vector2(1f, 0f)));
            third = entities.SpawnAttachedTo(Protean, map.GridCoords.Offset(new Vector2(-1f, 0f)));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            riderHarness = Harness(entities, second);
            Assert.That(worn.TryWear(second, host));
            entities.DeleteEntity(host);
            AssertFree(entities, second, riderHarness, host);

            // The forced-off harness of a Protean host is deleted, so its rider has to be out before that.
            rider = third;
            riderHarness = Harness(entities, rider);
            host = entities.SpawnAttachedTo(Protean, map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(worn.TryWear(rider, host));
            Assert.That(inventory.TryUnequip(host, "back", silent: true, force: true));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            AssertFree(entities, rider, riderHarness, host);
        });

        await pair.CleanReturnAsync();
    }
}
