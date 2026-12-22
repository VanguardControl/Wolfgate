#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.ActionLayouts;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Actions;
using Content.IntegrationTests.Pair;
using Content.Server._WG.ActionLayouts;
using Content.Server.Database;
using Content.Shared._WG.ActionLayouts;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Evolution;
using Content.Shared.Actions;
using Content.Shared.Mind;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.ActionLayouts;

/// <summary>
/// Saved action bar orders from the client's bar to the database and back: across bodies, strains and reconnects, what
/// the server refuses, and that one player's orders never touch another's.
/// </summary>
[TestFixture]
[TestOf(typeof(WGActionLayoutSystem))]
public sealed class WGActionLayoutTest
{
    private const string Drone = "CMXenoDrone";
    private const string Gardener = "CMXenoDroneGardener";
    private const string Larva = "CMXenoLarva";
    private const string Rest = "ActionXenoRest";
    private const string TailStab = "ActionXenoTailStab";

    /// <summary>On a drone but not on a gardener.</summary>
    private const string WeakAcid = "ActionXenoAcidWeak";

    /// <summary>Every playable xenonid saves under its caste, which its strains share.</summary>
    [Test]
    public async Task EveryCasteHasItsKey()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();
        var layouts = server.System<WGActionLayoutSystem>();

        await server.WaitAssertion(() =>
        {
            var castes = 0;
            Assert.Multiple(() =>
            {
                foreach (var entity in proto.EnumeratePrototypes<EntityPrototype>())
                {
                    if (!entity.TryComp<XenoComponent>(out var xeno, factory))
                        continue;

                    castes++;
                    var key = entity.TryComp<WGActionLayoutComponent>(out var layout, factory) ? layout.Key : null;
                    Assert.That(key, Is.EqualTo(xeno.Role.Id), $"{entity.ID} needs a WGActionLayout with its role as the key.");
                    Assert.That(layouts.IsKey(xeno.Role.Id), $"{xeno.Role} can't be saved.");
                }
            });
            Assert.That(castes, Is.GreaterThan(20));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RowsArePerPlayerAndKey()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();

        Assert.That(await db.GetActionLayoutsAsync(alice), Is.Empty);

        await db.SaveActionLayoutAsync(alice, "One", "[\"A\"]");
        await db.SaveActionLayoutAsync(alice, "Two", "[\"B\"]");
        await db.SaveActionLayoutAsync(bob, "One", "[\"C\"]");
        await db.SaveActionLayoutAsync(alice, "One", "[\"D\"]");
        Assert.That(await db.GetActionLayoutsAsync(alice), Is.EquivalentTo(new WGStoredActionLayout[]
        {
            new("One", "[\"D\"]"), new("Two", "[\"B\"]"),
        }), "A second save replaces the row for its key only.");

        await db.DeleteActionLayoutsAsync(alice, new[] { "One", "NoSuchKey" });
        Assert.That(await db.GetActionLayoutsAsync(alice), Is.EqualTo(new WGStoredActionLayout[] { new("Two", "[\"B\"]") }));
        Assert.That(await db.GetActionLayoutsAsync(bob), Is.EqualTo(new WGStoredActionLayout[] { new("One", "[\"C\"]") }),
            "Another player's rows stay.");

        await pair.CleanReturnAsync();
    }

    /// <summary>The server takes only known keys, real actions and lists within the limit, and not too many of them.</summary>
    [Test]
    public async Task ServerChecksEveryOrder()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var layouts = server.System<WGActionLayoutSystem>();

        // A name of its own, so no other test has used up this player's allowance.
        var player = await server.AddDummySession($"wgl{Guid.NewGuid():N}"[..16]);
        await WaitFor(pair, () => layouts.IsLoaded(player.UserId), "The player's rows were never read.");

        await server.WaitAssertion(() =>
        {
            var user = player.UserId;
            var full = Enumerable.Repeat(Rest, WGActionLayoutRules.MaxActions).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(layouts.TrySave(user, "WGNoSuchKey", new[] { Rest }), Is.False, "Unknown key.");
                Assert.That(layouts.TrySave(user, null, new[] { Rest }), Is.False, "No key.");
                Assert.That(layouts.TrySave(user, Drone, null), Is.False, "No list.");
                Assert.That(layouts.TrySave(user, Drone, new[] { Rest, null }), Is.False, "Null in the list.");
                Assert.That(layouts.TrySave(user, Drone, new[] { Rest, "WGNoSuchAction" }), Is.False, "Unknown prototype.");
                Assert.That(layouts.TrySave(user, Drone, new[] { Rest, Drone }), Is.False, "A prototype that isn't an action.");
                Assert.That(layouts.TrySave(user, Drone, full.Append(Rest).ToList()), Is.False, "Too many.");
                Assert.That(layouts.TrySave(new NetUserId(Guid.NewGuid()), Drone, new[] { Rest }), Is.False, "Nobody by that ID is here.");
                Assert.That(layouts.Get(user, Drone), Is.Null, "A refused order must change nothing.");
                Assert.That(layouts.TrySave(user, Drone, full), "A list at the limit is fine.");
            });

            // Each order is one longer, so the one kept tells how many were taken.
            for (var i = 1; i <= WGActionLayoutSystem.SavesPerWindow + 5; i++)
            {
                var ev = new WGActionLayoutSaveEvent { Key = Larva, Actions = Enumerable.Repeat(Rest, i).ToList() };
                Assert.That(layouts.TakeSave(player, ev), Is.EqualTo(i <= WGActionLayoutSystem.SavesPerWindow), $"Save {i}.");
            }

            Assert.That(layouts.Get(user, Larva), Has.Count.EqualTo(WGActionLayoutSystem.SavesPerWindow));
        });

        await server.RemoveDummySession(player);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The order holds for a new body of the caste, survives a body of another caste and a ghost, and a strain shares
    /// it without losing the actions only the base caste has.
    /// </summary>
    [Test]
    public async Task BarFollowsTheCasteAcrossBodies()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var user = pair.Player!.UserId;
        var layouts = server.System<WGActionLayoutSystem>();
        var evolution = server.System<XenoEvolutionSystem>();
        var body = await Play(pair, Drone);

        var first = await Rearrange(pair, bar => bar.Reverse());
        await WaitFor(pair, () => layouts.Get(user, Drone)?.SequenceEqual(first) == true, "The server never got the new order.");

        // Another caste keeps the default order and leaves the drone's alone.
        await server.WaitPost(() => body = evolution.DevolveInto(body, Larva));
        await pair.RunTicksSync(10);
        Assert.That(await Bar(pair), Does.Contain(Rest));
        await server.WaitAssertion(() =>
        {
            Assert.That(layouts.Get(user, Larva), Is.Null, "Changing body must not save an order.");
            Assert.That(layouts.Get(user, Drone), Is.EqualTo(first));
        });

        await server.WaitPost(() => body = evolution.DevolveInto(body, Drone));
        await pair.RunTicksSync(10);
        AssertFollows(await Bar(pair), first, "a new drone");

        // A ghost has no key; coming back finds the order again.
        await server.WaitPost(() =>
        {
            var ghost = server.EntMan.SpawnAtPosition("MobObserver", server.EntMan.GetComponent<TransformComponent>(body).Coordinates);
            server.PlayerMan.SetAttachedEntity(pair.Player, ghost);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Layouts(pair).CurrentKey, Is.Null));
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player, body));
        await pair.RunTicksSync(10);
        AssertFollows(await Bar(pair), first, "the body after a ghost");

        // A strain shares the caste's order and keeps what it lacks.
        await server.WaitPost(() => body = evolution.DevolveInto(body, Gardener));
        await pair.RunTicksSync(10);
        AssertFollows(await Bar(pair), first, "a strain");
        var strain = await Rearrange(pair, bar =>
        {
            var moved = bar[0];
            bar.RemoveAt(0);
            bar.Add(moved);
        });
        await WaitFor(pair, () => layouts.Get(user, Drone) is { } saved && !saved.SequenceEqual(first), "The strain's order was never saved.");
        var merged = layouts.Get(user, Drone)!.ToList();
        Assert.That(merged, Does.Contain(WeakAcid), "An action the strain lacks must stay in the order.");
        Assert.That(merged.Where(strain.Contains), Is.EqualTo(strain));

        await server.WaitPost(() => body = evolution.DevolveInto(body, Drone));
        await pair.RunTicksSync(10);
        AssertFollows(await Bar(pair), merged, "the base caste after its strain");

        await Finish(pair);
    }

    /// <summary>
    /// An action the body loses and gains again returns to its place, one taken off the bar is forgotten, and a reset
    /// brings back the default order here and on the server.
    /// </summary>
    [Test]
    public async Task GainedRemovedAndResetActions()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var user = pair.Player!.UserId;
        var layouts = server.System<WGActionLayoutSystem>();
        var actions = server.System<SharedActionsSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var body = await Play(pair, Drone);

        // The action to lose stands second, so that going to the end or the front would show.
        var order = await Rearrange(pair, bar =>
        {
            bar.Reverse();
            var stab = bar.Single(a => Id(pair, a) == TailStab);
            bar.Remove(stab);
            bar.Insert(1, stab);
        });
        await WaitFor(pair, () => layouts.Get(user, Drone)?.SequenceEqual(order) == true, "The server never got the new order.");

        await server.WaitPost(() =>
        {
            var stab = actions.GetActions(body).Single(a => server.EntMan.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == TailStab);
            actions.RemoveAction(body, stab.Id);
        });
        await pair.RunTicksSync(10);
        Assert.That(await Bar(pair), Is.EqualTo(order.Where(id => id != TailStab)), "A lost action leaves no hole.");
        await server.WaitPost(() => Assert.That(actions.AddAction(body, TailStab), Is.Not.Null));
        await pair.RunTicksSync(10);
        Assert.That(await Bar(pair), Is.EqualTo(order), "A gained action goes to its saved place.");
        Assert.That(layouts.Get(user, Drone), Is.EqualTo(order), "Losing and gaining an action must not save an order.");

        await Rearrange(pair, bar => bar.RemoveAt(order.IndexOf(TailStab)));
        await WaitFor(pair, () => layouts.Get(user, Drone)?.Contains(TailStab) == false, "Taking a button off was never saved.");

        // Putting the same buttons back where they were changes nothing.
        await pair.Client.WaitAssertion(() =>
        {
            var controller = Controller(pair);
            var kept = Layouts(pair).Get(Drone);
            controller.WgBarRearranged(controller.WgBar.ToArray());
            Assert.That(Layouts(pair).Get(Drone), Is.SameAs(kept));

            controller.WgResetLayout();
            Assert.That(Layouts(pair).Get(Drone), Is.Null);
        });
        await WaitFor(pair, () => layouts.Get(user, Drone) == null, "The reset never reached the server.");
        Assert.That(await Bar(pair), Is.EquivalentTo(order), "A reset brings every button back.");
        Assert.That((await Await(pair, () => db.GetActionLayoutsAsync(user.UserId))).Select(r => r.Key), Does.Not.Contain(Drone));

        await Finish(pair);
    }

    /// <summary>Rows are read again on a reconnect in the round, and bad ones mean the default order.</summary>
    [Test]
    public async Task ReconnectLoadsRowsAndSkipsBadOnes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var user = pair.Player!.UserId;
        var name = pair.Player.Name;
        var layouts = server.System<WGActionLayoutSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var net = client.ResolveDependency<IClientNetManager>();
        await Play(pair, Drone);

        await Await(pair, async () =>
        {
            await db.SaveActionLayoutAsync(user.UserId, Drone, $"[\"WGNoSuchAction\",\"{TailStab}\",\"{Rest}\"]");
            await db.SaveActionLayoutAsync(user.UserId, Larva, "not json");
            await db.SaveActionLayoutAsync(user.UserId, "WGNoSuchKey", $"[\"{Rest}\"]");
            return true;
        });

        await client.WaitPost(() => net.ClientDisconnect("For testing"));
        await pair.RunTicksSync(10);
        await WaitFor(pair, () => !layouts.IsLoaded(user), "The orders stayed in memory after the player left.");

        // The unreadable row is logged as a warning, which would fail the test.
        var failureLevel = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Error;
        client.SetConnectTarget(server);
        await client.WaitPost(() => net.ClientConnect(null!, 0, name));
        await pair.RunTicksSync(10);
        await WaitFor(pair, () => layouts.IsLoaded(user), "The orders were never read again.");
        await pair.RunTicksSync(10);
        pair.ServerLogHandler.FailureLevel = failureLevel;

        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(server.PlayerMan.Sessions.Single().UserId, Is.EqualTo(user));
            Assert.That(layouts.Get(user, Drone), Is.EqualTo(new[] { TailStab, Rest }));
            Assert.That(layouts.Get(user, Larva), Is.Null);
        }));
        Assert.That((await Bar(pair)).Take(2), Is.EqualTo(new[] { TailStab, Rest }), "The body they left takes the saved order.");
        Assert.That((await Await(pair, () => db.GetActionLayoutsAsync(user.UserId))).Select(r => r.Key),
            Is.SupersetOf(new[] { Drone, Larva, "WGNoSuchKey" }), "Rows that can't be used are left alone.");

        await Await(pair, async () =>
        {
            await db.DeleteActionLayoutsAsync(user.UserId, new[] { Larva, "WGNoSuchKey" });
            return true;
        });
        await Finish(pair);
    }

    /// <summary>What one client sends changes that player's orders only.</summary>
    [Test]
    public async Task TwoPlayersKeepTheirOwnOrders()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var user = pair.Player!.UserId;
        var layouts = server.System<WGActionLayoutSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var other = await server.AddDummySession();
        await WaitFor(pair, () => layouts.IsLoaded(other.UserId), "The second player's rows were never read.");
        await server.WaitPost(() => Assert.That(layouts.TrySave(other.UserId, Drone, new[] { TailStab, Rest })));

        await Play(pair, Drone);
        var mine = await Rearrange(pair, bar => bar.Reverse());
        await WaitFor(pair, () => layouts.Get(user, Drone)?.SequenceEqual(mine) == true, "The server never got the new order.");
        Assert.That(layouts.Get(other.UserId, Drone), Is.EqualTo(new[] { TailStab, Rest }));

        var stored = await Await(pair, () => db.GetActionLayoutsAsync(other.UserId.UserId));
        Assert.That(WGActionLayoutStore.Deserialize(stored.Single(r => r.Key == Drone).Data), Is.EqualTo(new[] { TailStab, Rest }));
        stored = await Await(pair, () => db.GetActionLayoutsAsync(user.UserId));
        Assert.That(WGActionLayoutStore.Deserialize(stored.Single(r => r.Key == Drone).Data), Is.EqualTo(mine));

        await server.WaitPost(() => layouts.TrySave(other.UserId, Drone, Array.Empty<string>()));
        await server.RemoveDummySession(other);
        await Finish(pair);
    }

    /// <summary>Puts the connected player in a new body, on the game screen and without saved orders.</summary>
    private static async Task<EntityUid> Play(TestPair pair, string proto)
    {
        var server = pair.Server;
        var layouts = server.System<WGActionLayoutSystem>();
        var map = await pair.CreateTestMap();
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
        await WaitFor(pair, () => layouts.IsLoaded(pair.Player!.UserId), "The player's rows were never read.");
        await pair.RunTicksSync(5);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(Layouts(pair).Loaded, "The client never got its orders.");
            Layouts(pair).Reset(Drone);
            Layouts(pair).Reset(Larva);
        });

        EntityUid body = default;
        await server.WaitPost(() =>
        {
            var minds = server.System<SharedMindSystem>();
            body = server.EntMan.SpawnAttachedTo(proto, map.GridCoords);
            minds.TransferTo(minds.GetOrCreateMind(pair.Player!.UserId), body);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Layouts(pair).CurrentKey, Is.Not.Null, "The client doesn't control the body."));
        return body;
    }

    /// <summary>Forgets the test's orders, as the pair's database outlives it.</summary>
    private static async Task Finish(TestPair pair)
    {
        await pair.Client.WaitPost(() =>
        {
            Layouts(pair).Reset(Drone);
            Layouts(pair).Reset(Larva);
        });
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    /// <summary>Changes the bar as a drag does, sends the order without the pause and returns the new bar.</summary>
    private static async Task<List<string>> Rearrange(TestPair pair, Action<List<EntityUid?>> change)
    {
        await pair.Client.WaitPost(() =>
        {
            var controller = Controller(pair);
            var before = controller.WgBar.ToArray();
            change((List<EntityUid?>) controller.WgBar);
            controller.WgBarRearranged(before);
            Layouts(pair).Flush();
        });
        await pair.RunTicksSync(5);
        return await Bar(pair);
    }

    /// <summary>The prototype IDs on the client's action bar.</summary>
    private static async Task<List<string>> Bar(TestPair pair)
    {
        var bar = new List<string>();
        await pair.Client.WaitPost(() => bar = Controller(pair).WgBar
            .Select(a => Id(pair, a))
            .ToList());
        return bar;
    }

    /// <summary>The prototype ID of an action on the client. Client thread only.</summary>
    private static string Id(TestPair pair, EntityUid? action)
    {
        return pair.Client.EntMan.GetComponent<MetaDataComponent>(action!.Value).EntityPrototype!.ID;
    }

    /// <summary>The saved actions a bar has come first and in the saved order; the rest come after.</summary>
    private static void AssertFollows(List<string> bar, List<string> saved, string what)
    {
        var known = saved.Where(bar.Contains).ToList();
        Assert.That(known, Has.Count.GreaterThan(5), $"The test needs {what} to share actions with the order.");
        Assert.That(bar.Take(known.Count), Is.EqualTo(known), $"The bar of {what} doesn't follow the saved order.");
        Assert.That(bar.Skip(known.Count).Where(saved.Contains), Is.Empty);
    }

    private static ActionUIController Controller(TestPair pair)
    {
        return pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ActionUIController>();
    }

    private static WGActionLayoutClientSystem Layouts(TestPair pair)
    {
        return pair.Client.System<WGActionLayoutClientSystem>();
    }

    private static async Task WaitFor(TestPair pair, Func<bool> done, string message)
    {
        var met = false;
        for (var i = 0; i < 300 && !met; i++)
        {
            await pair.RunTicksSync(1);
            await pair.Server.WaitPost(() => met = done());
        }

        Assert.That(met, message);
    }

    private static async Task<T> Await<T>(TestPair pair, Func<Task<T>> start)
    {
        Task<T> task = default!;
        await pair.Server.WaitPost(() => task = start());
        for (var i = 0; i < 600 && !task.IsCompleted; i++)
        {
            await pair.RunTicksSync(1);
        }

        Assert.That(task.IsCompleted, "The database call never finished.");
        return await task;
    }
}
