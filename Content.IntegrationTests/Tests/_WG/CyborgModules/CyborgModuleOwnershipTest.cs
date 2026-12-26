#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Lobby;
using Content.IntegrationTests.Pair;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Augments;
using Content.Server._WG.CyborgModules;
using Content.Server.Cargo.Systems;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Client.State;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CyborgModules;

/// <summary>
/// A module is bought once and sold for half. It starts the shift in the cyborg, and stays its character's if it is in that
/// cyborg, alive, at the end. Whoever takes one sells it for half its price and never owns it.
/// </summary>
[TestFixture]
[TestOf(typeof(WGCyborgModuleSystem))]
public sealed class CyborgModuleOwnershipTest
{
    private const int Slot = 0;
    private const string Chassis = "PlayerBorgBattery";
    private static readonly ProtoId<WGCyborgModulePrototype> Cable = "WGCyborgModuleCable";
    private static readonly ProtoId<WGCyborgModulePrototype> Surgery = "WGCyborgModuleAdvancedSurgery";
    private static readonly ProtoId<WGCyborgModulePrototype> Jetpack = "WGCyborgModuleJetpack";

    [Test]
    public async Task PurchaseTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var bench = await Bench.Create(pair);
        await bench.Set(HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(60000));

        // 25,000 of 60,000.
        var stale = bench.Stored();
        await bench.Send(stale.WithCyborgModuleDraft([Cable], [Cable], []));
        Assert.Multiple(() =>
        {
            Assert.That(bench.Stored().BankBalance, Is.EqualTo(35000));
            Assert.That(bench.Stored().CyborgModules, Is.EqualTo(new[] { Cable }));
            Assert.That(bench.Stored().CyborgModulesFitted, Is.EqualTo(new[] { Cable }));
            Assert.That(bench.Stored().CyborgModuleOrder, Is.Empty);
        });

        // The same order again, from a copy that has not heard of the purchase, costs nothing more.
        await bench.Send(stale.WithCyborgModuleDraft([Cable], [Cable], []));
        Assert.That(bench.Stored().BankBalance, Is.EqualTo(35000), "The same module was charged twice.");
        Assert.That(bench.Stored().CyborgModules, Is.EqualTo(new[] { Cable }));

        // A second order goes on from the client's own copy of the first, which has no answer yet.
        await bench.Send(stale.WithCyborgModuleDraft([Cable], [Cable], []).WithCyborgModulesSent());
        Assert.That(bench.Stored().CyborgModulesFitted, Is.EqualTo(new[] { Cable }), "A save right after a purchase switched the module off.");

        // One the bank doesn't cover is dropped, and a client can't make itself an owner.
        await bench.Send(bench.Stored().WithCyborgModuleDraft([Cable, Jetpack], [Jetpack], []));
        await bench.Send(bench.Stored().WithCyborgModules([Cable, Jetpack], [Cable, Jetpack]));
        Assert.Multiple(() =>
        {
            Assert.That(bench.Stored().BankBalance, Is.EqualTo(35000));
            Assert.That(bench.Stored().CyborgModules, Is.EqualTo(new[] { Cable }));
            Assert.That(bench.Stored().CyborgModulesFitted, Is.EqualTo(new[] { Cable }));
        });

        // Switched off it stays owned. Sold twice it pays half once.
        await bench.Send(bench.Stored().WithCyborgModuleDraft([], [], []));
        Assert.That(bench.Stored().CyborgModules, Is.EqualTo(new[] { Cable }));
        var selling = bench.Stored().WithCyborgModuleDraft([], [], [Cable]);
        await bench.Send(selling);
        await bench.Send(selling);
        Assert.Multiple(() =>
        {
            Assert.That(bench.Stored().BankBalance, Is.EqualTo(47500));
            Assert.That(bench.Stored().CyborgModules, Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Staff give and take a module with and without money changing hands.</summary>
    [Test]
    public async Task GiveAndTakeTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var bench = await Bench.Create(pair);
        await bench.Set(HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(30000));

        Assert.That(await bench.Run(() => bench.Modules.Give(bench.Owner, Cable, true)), Is.True);
        Assert.That(bench.Stored().BankBalance, Is.EqualTo(5000));
        Assert.That(await bench.Run(() => bench.Modules.Give(bench.Owner, Cable, false)), Is.False, "It was given twice.");
        Assert.That(await bench.Run(() => bench.Modules.Give(bench.Owner, Jetpack, true)), Is.False, "The bank doesn't cover it.");
        Assert.That(await bench.Run(() => bench.Modules.Take(bench.Owner, Cable, 25000)), Is.True);
        Assert.That(await bench.Run(() => bench.Modules.Take(bench.Owner, Cable, 25000)), Is.False, "It was refunded twice.");
        Assert.That(bench.Stored().BankBalance, Is.EqualTo(30000));
        Assert.That(bench.Stored().CyborgModules, Is.Empty);

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RoundTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var bench = await Bench.Create(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var containers = entMan.System<SharedContainerSystem>();
        var mobState = entMan.System<MobStateSystem>();
        var pricing = entMan.System<PricingSystem>();

        // Alive with both in it: both are kept. The surgery module took the place of the standard one.
        var (borg, modules) = await bench.Spawn();
        await server.WaitAssertion(() =>
        {
            var inside = bench.Inside(borg);
            Assert.That(inside, Does.Contain("BorgModuleCable").And.Contain("BorgModuleAdvancedSurgery"));
            Assert.That(inside, Does.Not.Contain("BorgModuleSurgery"));
            Assert.That(bench.Modules.FittedNow(borg).Count(entry => entry.Owner == bench.Owner), Is.EqualTo(2));
        });
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.EquivalentTo(new[] { Cable, Surgery }), "A living cyborg lost its modules.");
        await bench.Clean(borg);

        // Taken out, it sells for half its price, and is lost if it is still out at the end. The other one stays.
        (borg, modules) = await bench.Spawn();
        await server.WaitAssertion(() =>
        {
            var before = pricing.GetPrice(modules[Cable]);
            containers.TryRemoveFromContainer(modules[Cable], force: true);
            Assert.That(pricing.GetPrice(modules[Cable]) - before, Is.EqualTo(12500).Within(1), "A stolen module should sell for half its price.");
        });
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.EqualTo(new[] { Surgery }));
        Assert.That(bench.Stored().CyborgModulesFitted, Is.EqualTo(new[] { Surgery }));
        await bench.Clean(borg, modules[Cable]);

        // Sold or destroyed out of the cyborg: lost at once, and the end of the round takes nothing more.
        (borg, modules) = await bench.Spawn();
        await bench.Run(() =>
        {
            containers.TryRemoveFromContainer(modules[Cable], force: true);
            return bench.Modules.LoseDestroyed((modules[Cable], entMan.GetComponent<WGCyborgModulePaidComponent>(modules[Cable]))) ?? Task.CompletedTask;
        });
        Assert.That(bench.Stored().CyborgModules, Is.EqualTo(new[] { Surgery }));
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.EqualTo(new[] { Surgery }));
        await bench.Clean(borg, modules[Cable]);

        // Outside its cyborg it can't be sold in the creator for the price it has as loot.
        (borg, modules) = await bench.Spawn();
        await server.WaitPost(() => containers.TryRemoveFromContainer(modules[Cable], force: true));
        var balance = bench.Stored().BankBalance;
        await bench.Send(bench.Stored().WithCyborgModuleDraft([Surgery], [], [Cable]));
        Assert.That(bench.Stored().BankBalance, Is.EqualTo(balance), "A stolen module was paid out.");
        await bench.Send(bench.Stored().WithCyborgModuleDraft([], [], [Surgery]));
        Assert.That(bench.Stored().BankBalance, Is.EqualTo(balance + 50000), "The module still in the cyborg should pay half.");
        Assert.That(bench.Stored().CyborgModules, Is.Empty);
        await bench.Clean(borg, modules[Cable]);

        // A module bought since the cyborg got its own was never in it, so a dead cyborg only costs the others.
        (borg, modules) = await bench.Spawn();
        await bench.Set(bench.Stored().WithCyborgModules([Cable, Surgery, Jetpack], [Cable, Surgery, Jetpack]));
        await server.WaitPost(() => mobState.ChangeMobState(borg, MobState.Dead));
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.EqualTo(new[] { Jetpack }), "A cyborg dead at the end keeps nothing it started with.");
        await bench.Clean(borg);

        // Went into cryo with both: what happens to the stored body after changes nothing.
        (borg, modules) = await bench.Spawn();
        await server.WaitPost(() => entMan.EventBus.RaiseLocalEvent(borg, new CryosleepBeforeMindRemovedEvent(borg, bench.Owner.User), true));
        await bench.Clean(borg);
        await bench.Run(bench.Modules.SaveAll);
        Assert.That(bench.Stored().CyborgModules, Is.EquivalentTo(new[] { Cable, Surgery }), "A cyborg that went into cryo lost its modules.");

        // A new cyborg gets the modules, and the ones in the old body are nobody's.
        (borg, modules) = await bench.Spawn();
        var (second, _) = await bench.Spawn();
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGCyborgModulePaidComponent>(modules[Cable]), Is.False, "The module left behind can still be sold as loot.");
            Assert.That(bench.Modules.FittedNow(second).Count(entry => entry.Owner == bench.Owner), Is.EqualTo(2));
        });
        await bench.Clean(borg, second);

        await pair.CleanReturnAsync();
    }

    /// <summary>One character in the lobby, whose cyborgs and saves the tests make by hand.</summary>
    private sealed class Bench
    {
        private TestPair _pair = default!;
        private IServerPreferencesManager _prefs = default!;
        private EntityUid _map;
        private Robust.Shared.Map.EntityCoordinates _coords;

        public WGCyborgModuleSystem Modules = default!;
        public WGAugmentOwner Owner;

        public static async Task<Bench> Create(TestPair pair)
        {
            var client = pair.Client;
            var states = client.ResolveDependency<IStateManager>();
            var map = await pair.CreateTestMap();
            await pair.RunTicksSync(1);
            await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);
            return new Bench
            {
                _pair = pair,
                _prefs = pair.Server.ResolveDependency<IServerPreferencesManager>(),
                _map = map.Grid.Owner,
                _coords = map.GridCoords,
                Modules = pair.Server.System<WGCyborgModuleSystem>(),
                Owner = new WGAugmentOwner(client.ResolveDependency<IClientNetManager>().ServerChannel!.UserId, Slot),
            };
        }

        public HumanoidCharacterProfile Stored()
        {
            return (HumanoidCharacterProfile) _prefs.GetPreferences(Owner.User).Characters[Slot];
        }

        /// <summary>Saves a profile as the server does.</summary>
        public Task Set(HumanoidCharacterProfile profile)
        {
            return Run(() => _prefs.SetProfile(Owner.User, Slot, profile));
        }

        /// <summary>Saves a profile as a client asks to.</summary>
        public Task Send(HumanoidCharacterProfile profile)
        {
            return Run(() => _prefs.SetProfile(Owner.User, Slot, profile, authoritative: false));
        }

        /// <summary>Starts a save on the server thread and ticks until it is done.</summary>
        public async Task Run(Func<Task> save)
        {
            Task task = default!;
            await _pair.Server.WaitPost(() => task = save());
            await PoolManager.WaitUntil(_pair.Server, () => task.IsCompleted, maxTicks: 300);
            Assert.That(task.IsCompletedSuccessfully, $"The save failed: {task.Exception}");
        }

        public async Task<bool> Run(Func<Task<bool>> save)
        {
            var result = false;
            await Run((Func<Task>) (async () => result = await save()));
            return result;
        }

        /// <summary>A medical cyborg the character plays, started with the cable and advanced surgery modules it owns.</summary>
        public async Task<(EntityUid Borg, Dictionary<ProtoId<WGCyborgModulePrototype>, EntityUid> Modules)> Spawn()
        {
            await Set(HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(0).WithCyborgModules([Cable, Surgery], [Cable, Surgery]));
            var entMan = _pair.Server.EntMan;
            EntityUid borg = default;
            var modules = new Dictionary<ProtoId<WGCyborgModulePrototype>, EntityUid>();
            await _pair.Server.WaitAssertion(() =>
            {
                Assert.That(entMan.EntityExists(_map));
                borg = entMan.SpawnAttachedTo(Chassis, _coords);
                var minds = entMan.System<SharedMindSystem>();
                minds.TransferTo(minds.GetOrCreateMind(Owner.User).Owner, borg);
                Modules.Track(borg, Owner);
                Assert.That(Modules.FittedNow(borg), Is.Empty, "The modules went in before the cyborg had a type.");
                entMan.EventBus.RaiseLocalEvent(borg, new BorgSelectTypeMessage("medical", "default_medical")
                {
                    Actor = borg,
                    UiKey = BorgSwitchableTypeUiKey.SelectBorgType,
                });
                foreach (var (module, bought, _) in Modules.FittedNow(borg))
                {
                    if (bought is { } id)
                        modules[id] = module;
                }

                Assert.That(modules.Keys, Is.EquivalentTo(new[] { Cable, Surgery }), "The character's modules didn't go in.");
            });
            return (borg, modules);
        }

        /// <summary>The prototypes of a cyborg's modules.</summary>
        public List<string?> Inside(EntityUid borg)
        {
            var entMan = _pair.Server.EntMan;
            return entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities
                .Select(module => entMan.GetComponent<MetaDataComponent>(module).EntityPrototype?.ID)
                .ToList();
        }

        /// <summary>Takes the player out of the cyborg, which a client still attached to it throws on, and deletes everything.</summary>
        public async Task Clean(params EntityUid[] uids)
        {
            var entMan = _pair.Server.EntMan;
            await _pair.Server.WaitPost(() =>
            {
                var minds = entMan.System<SharedMindSystem>();
                if (minds.TryGetMind(Owner.User, out var mind))
                    minds.WipeMind(mind.Value.Owner);
            });
            await _pair.RunTicksSync(5);
            await _pair.Server.WaitPost(() =>
            {
                foreach (var uid in uids)
                    entMan.DeleteEntity(uid);
            });
        }
    }
}
