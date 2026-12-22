#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._WG.ActionLayouts;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Actions;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Client.UserInterface.Systems.Actions.Windows;
using Content.IntegrationTests.Pair;
using Content.Server._WG.ActionLayouts;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared._WG.ActionLayouts;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Evolution;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Content.Shared.Mind;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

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

    /// <summary>The key of every body without one of its own.</summary>
    private const string Shared = WGActionLayoutRules.DefaultKey;

    private const string Rest = "ActionXenoRest";
    private const string TailStab = "ActionXenoTailStab";
    private const string Watch = "ActionXenoWatch";

    /// <summary>An action no bar is filled with by default.</summary>
    private const string OffBar = "ActionVehicleLock";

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

    /// <summary>A key left empty or too long for its column would silently never be saved.</summary>
    [Test]
    public async Task EveryKeyFits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var entity in proto.EnumeratePrototypes<EntityPrototype>())
            {
                if (!entity.TryComp<WGActionLayoutComponent>(out var layout, factory))
                    continue;

                Assert.That(layout.Key.Length, Is.InRange(1, WGActionLayoutRules.MaxKeyLength), $"The layout key of {entity.ID}.");
                Assert.That(layout.Key, Is.Not.EqualTo(Shared), $"{entity.ID} names the key of bodies without the component.");
            }
        }));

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
                Assert.That(layouts.TrySave(user, Shared, new[] { Rest }), "The shared key needs no prototype.");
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
        await Flush(pair);
        await server.WaitAssertion(() =>
        {
            Assert.That(layouts.Get(user, Larva), Is.Null, "Changing body must not save an order.");
            Assert.That(layouts.Get(user, Drone), Is.EqualTo(first));
        });

        await server.WaitPost(() => body = evolution.DevolveInto(body, Drone));
        await pair.RunTicksSync(10);
        AssertFollows(await Bar(pair), first, "a new drone");

        // A ghost uses the shared order; coming back finds the caste's again.
        await server.WaitPost(() =>
        {
            var ghost = server.EntMan.SpawnAtPosition("MobObserver", server.EntMan.GetComponent<TransformComponent>(body).Coordinates);
            server.PlayerMan.SetAttachedEntity(pair.Player, ghost);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(Layouts(pair).CurrentKey, Is.EqualTo(Shared)));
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

        await Take(pair, body, TailStab);
        Assert.That(await Bar(pair), Is.EqualTo(order.Where(id => id != TailStab)), "A lost action leaves no hole.");
        await Give(pair, body, TailStab);
        Assert.That(await Bar(pair), Is.EqualTo(order), "A gained action goes to its saved place.");
        await Flush(pair);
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

    /// <summary>
    /// The player's own input saves an order, with nothing in the test recording or sending it: a right click takes a
    /// button off, then a drag to nowhere takes another, and each is sent once the pause is over.
    /// </summary>
    [Test]
    public async Task MouseInputIsSavedAfterThePause()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var user = pair.Player!.UserId;
        var layouts = pair.Server.System<WGActionLayoutSystem>();
        await Play(pair, Drone);
        var bar = await Bar(pair);

        var button = await Button(pair, 0);
        await Mouse(pair, button, EngineKeyFunctions.UIRightClick, BoundKeyState.Down);
        await Mouse(pair, button, EngineKeyFunctions.UIRightClick, BoundKeyState.Up);
        Assert.That(await Bar(pair), Is.EqualTo(bar.Skip(1)));
        await WaitForSend(pair, () => layouts.Get(user, Drone)?.SequenceEqual(bar.Skip(1)) == true, "The right click was never saved.");

        button = await Button(pair, 0);
        await Mouse(pair, button, EngineKeyFunctions.UIClick, BoundKeyState.Down);
        await StartDrag(pair);
        await Mouse(pair, button, EngineKeyFunctions.UIClick, BoundKeyState.Up);
        Assert.That(await Bar(pair), Is.EqualTo(bar.Skip(2)));
        await WaitForSend(pair, () => layouts.Get(user, Drone)?.SequenceEqual(bar.Skip(2)) == true, "The drag was never saved.");

        await Finish(pair);
    }

    /// <summary>
    /// An action gained while the mouse is down shifts the buttons, but the click and the drag stay with the action the
    /// mouse went down on.
    /// </summary>
    [Test]
    public async Task GainedActionDoesNotStealThePress()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var body = await Play(pair, Drone);
        var order = await Rearrange(pair, bar => ToFront(pair, bar, Watch, TailStab));
        Assert.That(order.Take(2), Is.EqualTo(new[] { Watch, TailStab }));

        await Take(pair, body, Watch);
        var button = await Button(pair, 0);
        await Mouse(pair, button, EngineKeyFunctions.UIClick, BoundKeyState.Down);
        await Give(pair, body, Watch);
        Assert.That(await Bar(pair), Is.EqualTo(order));
        await pair.Client.WaitAssertion(() => Assert.That(Id(pair, button.ActionId), Is.EqualTo(Watch), "The test needs the button to change under the mouse."));
        await Mouse(pair, button, EngineKeyFunctions.UIClick, BoundKeyState.Up);
        await pair.Client.WaitAssertion(() =>
            Assert.That(Controller(pair).SelectingTargetFor is { } uid ? Id(pair, uid) : null, Is.EqualTo(TailStab), "The click must be for the action pressed."));

        // The same click again stops targeting.
        button = await Button(pair, 1);
        await Mouse(pair, button, EngineKeyFunctions.UIClick, BoundKeyState.Down);
        await Mouse(pair, button, EngineKeyFunctions.UIClick, BoundKeyState.Up);
        await pair.Client.WaitAssertion(() => Assert.That(Controller(pair).SelectingTargetFor, Is.Null));

        await Take(pair, body, Watch);
        button = await Button(pair, 0);
        await Mouse(pair, button, EngineKeyFunctions.UIClick, BoundKeyState.Down);
        await StartDrag(pair);
        await Give(pair, body, Watch);
        await Mouse(pair, button, EngineKeyFunctions.UIClick, BoundKeyState.Up);
        Assert.That(await Bar(pair), Is.EqualTo(order.Where(id => id != TailStab)), "The drag must move the action pressed.");
        await pair.Client.WaitAssertion(() =>
            Assert.That(Layouts(pair).Get(Drone), Does.Contain(Watch).And.Not.Contain(TailStab)));

        await Finish(pair);
    }

    /// <summary>An action no bar is filled with is saved once the player puts it there, and comes back to its place.</summary>
    [Test]
    public async Task ActionPutOnTheBarIsSaved()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var body = await Play(pair, Drone);
        await Give(pair, body, OffBar);
        Assert.That(await Bar(pair), Does.Not.Contain(OffBar), "The test needs an action that stays off the bar.");

        var order = await Rearrange(pair, bar =>
        {
            var actions = pair.Client.System<SharedActionsSystem>().GetActions(pair.Client.EntMan.GetEntity(server.EntMan.GetNetEntity(body)));
            bar.Insert(1, actions.Single(a => Id(pair, a.Id) == OffBar).Id);
        });
        Assert.That(order[1], Is.EqualTo(OffBar));

        await Take(pair, body, OffBar);
        await Give(pair, body, OffBar);
        Assert.That(await Bar(pair), Is.EqualTo(order), "Gained again, it goes to its place.");

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player, null));
        await pair.RunTicksSync(10);
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player, body));
        await pair.RunTicksSync(10);
        Assert.That(await Bar(pair), Is.EqualTo(order), "A bar filled again has it.");

        await Finish(pair);
    }

    /// <summary>
    /// Bodies without a key of their own share one order: another species takes it over, a ghost changes it without losing
    /// what only a person has, and a caste neither uses nor changes it.
    /// </summary>
    [Test]
    public async Task EveryOtherBodySharesOneOrder()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var user = pair.Player!.UserId;
        var layouts = server.System<WGActionLayoutSystem>();
        var body = await Play(pair, "MobHuman");
        await pair.Client.WaitAssertion(() => Assert.That(Layouts(pair).CurrentKey, Is.EqualTo(Shared)));

        await Give(pair, body, Watch);
        await Give(pair, body, TailStab);
        var order = await Rearrange(pair, bar => ToFront(pair, bar, Watch, TailStab));
        Assert.That(order.Take(2), Is.EqualTo(new[] { Watch, TailStab }));
        await WaitFor(pair, () => layouts.Get(user, Shared)?.SequenceEqual(order) == true, "The server never got a person's order.");

        await Take(pair, body, Watch);
        await Give(pair, body, Watch);
        Assert.That(await Bar(pair), Is.EqualTo(order), "A gained action goes to its saved place.");

        var other = await Attach(pair, "MobReptilian", body);
        await Give(pair, other, TailStab);
        await Give(pair, other, Watch);
        Assert.That((await Bar(pair)).Take(2), Is.EqualTo(new[] { Watch, TailStab }), "Another species has the same order.");

        await Attach(pair, "MobObserver", body);
        var ghost = await Rearrange(pair, bar => bar.Reverse());
        Assert.That(ghost, Has.Count.GreaterThan(1), "The test needs a ghost with actions to reorder.");
        await WaitFor(pair, () => layouts.Get(user, Shared)?.Where(ghost.Contains).SequenceEqual(ghost) == true, "The server never got a ghost's order.");
        var merged = layouts.Get(user, Shared)!.ToList();
        Assert.That(merged.Where(id => order.Contains(id) && !ghost.Contains(id)), Is.EqualTo(order.Where(id => !ghost.Contains(id))),
            "A ghost must not lose or reorder what only a person has.");

        await Attach(pair, Drone, body);
        await pair.Client.WaitAssertion(() => Assert.That(Layouts(pair).CurrentKey, Is.EqualTo(Drone)));
        var drone = await Rearrange(pair, bar => bar.Reverse());
        await WaitFor(pair, () => layouts.Get(user, Drone)?.SequenceEqual(drone) == true, "The server never got the caste's order.");
        Assert.That(layouts.Get(user, Shared), Is.EqualTo(merged), "A caste must leave the shared order alone.");

        await Finish(pair);
    }

    /// <summary>The reset button shows on every body with actions, and works only once that body's order is saved.</summary>
    [Test]
    public async Task ResetButtonFollowsTheBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var body = await Play(pair, Drone);
        Assert.That(await ResetButton(pair), Is.EqualTo((true, true)), "A caste without an order: shown, disabled.");
        await Rearrange(pair, bar => bar.Reverse());
        Assert.That(await ResetButton(pair), Is.EqualTo((true, false)), "A caste with an order: shown, enabled.");

        // No body, so no bar is linked after this one.
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player, null));
        await pair.RunTicksSync(10);
        Assert.That((await ResetButton(pair)).Visible, Is.False, "Without a body.");

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player, body));
        await pair.RunTicksSync(10);
        Assert.That(await ResetButton(pair), Is.EqualTo((true, false)));

        await server.WaitPost(() =>
        {
            var ghost = server.EntMan.SpawnAtPosition("MobObserver", server.EntMan.GetComponent<TransformComponent>(body).Coordinates);
            server.PlayerMan.SetAttachedEntity(pair.Player, ghost);
        });
        await pair.RunTicksSync(10);
        Assert.That(await ResetButton(pair), Is.EqualTo((true, true)), "A ghost, with no shared order saved: shown, disabled.");

        await Finish(pair);
    }

    /// <summary>
    /// Rows are read again on a reconnect in the round, and bad ones mean the default order. It needs a real round, as
    /// joining again is recorded with the round.
    /// </summary>
    [Test]
    public async Task ReconnectLoadsRowsAndSkipsBadOnes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, DummyTicker = false });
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
            await db.SaveActionLayoutAsync(user.UserId, Drone, WGActionLayoutStore.Serialize(new[] { "WGNoSuchAction", "ActionWolfmedLastWords", TailStab, Rest }));
            await db.SaveActionLayoutAsync(user.UserId, Larva, "not json");
            await db.SaveActionLayoutAsync(user.UserId, "WGNoSuchKey", WGActionLayoutStore.Serialize(new[] { Rest }));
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
            Assert.That(layouts.Get(user, Drone), Is.EqualTo(new[] { "WGActionWolfmedLastWords", TailStab, Rest }),
                "A removed action is dropped and one renamed in migration.yml keeps its place.");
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

        // An admin gets the Shipmaster action up to half a second after boarding a ship, which would change the bar mid-test.
        await server.WaitPost(() =>
        {
            var admins = server.ResolveDependency<IAdminManager>();
            if (admins.IsAdmin(pair.Player!))
                admins.DeAdmin(pair.Player!);
        });
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
        await WaitFor(pair, () => layouts.IsLoaded(pair.Player!.UserId), "The player's rows were never read.");
        await pair.RunTicksSync(5);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(Layouts(pair).Loaded, "The client never got its orders.");
            Layouts(pair).Reset(Drone);
            Layouts(pair).Reset(Larva);
            Layouts(pair).Reset(Shared);
        });

        EntityUid body = default;
        await server.WaitPost(() =>
        {
            var minds = server.System<SharedMindSystem>();
            body = server.EntMan.SpawnAttachedTo(proto, map.GridCoords);
            minds.TransferTo(minds.GetOrCreateMind(pair.Player!.UserId), body);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
            Assert.That(pair.Client.AttachedEntity, Is.EqualTo(pair.Client.EntMan.GetEntity(server.EntMan.GetNetEntity(body))), "The client doesn't control the body."));
        return body;
    }

    /// <summary>Puts the player in a new entity beside a body they had.</summary>
    private static async Task<EntityUid> Attach(TestPair pair, string proto, EntityUid beside)
    {
        var server = pair.Server;
        EntityUid entity = default;
        await server.WaitPost(() =>
        {
            entity = server.EntMan.SpawnAtPosition(proto, server.EntMan.GetComponent<TransformComponent>(beside).Coordinates);
            server.PlayerMan.SetAttachedEntity(pair.Player, entity);
        });
        await pair.RunTicksSync(10);
        return entity;
    }

    /// <summary>Forgets the test's orders, as the pair's database outlives it.</summary>
    private static async Task Finish(TestPair pair)
    {
        await pair.Client.WaitPost(() =>
        {
            Layouts(pair).Reset(Drone);
            Layouts(pair).Reset(Larva);
            Layouts(pair).Reset(Shared);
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

    /// <summary>Sends an order waiting on the client, so that one recorded by mistake reaches the server and shows.</summary>
    private static async Task Flush(TestPair pair)
    {
        await pair.Client.WaitPost(() => Layouts(pair).Flush());
        await pair.RunTicksSync(5);
    }

    private static async Task Give(TestPair pair, EntityUid body, string action)
    {
        await pair.Server.WaitPost(() => Assert.That(pair.Server.System<SharedActionsSystem>().AddAction(body, action), Is.Not.Null));
        await pair.RunTicksSync(10);
    }

    private static async Task Take(TestPair pair, EntityUid body, string action)
    {
        await pair.Server.WaitPost(() =>
        {
            var actions = pair.Server.System<SharedActionsSystem>();
            var found = actions.GetActions(body)
                .Single(a => pair.Server.EntMan.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == action);
            actions.RemoveAction(body, found.Id);
        });
        await pair.RunTicksSync(10);
    }

    /// <summary>Moves these actions to the front of the bar, in this order. Client thread only.</summary>
    private static void ToFront(TestPair pair, List<EntityUid?> bar, params string[] ids)
    {
        var moved = ids.Select(id => bar.Single(a => Id(pair, a) == id)).ToList();
        bar.RemoveAll(moved.Contains);
        bar.InsertRange(0, moved);
    }

    /// <summary>A button on the client's action bar.</summary>
    private static async Task<ActionButton> Button(TestPair pair, int index)
    {
        ActionButton button = default!;
        await pair.Client.WaitPost(() => button = pair.Client.ResolveDependency<IUserInterfaceManager>()
            .GetActiveUIWidgetOrNull<ActionsBar>()!.ActionsContainer[index]);
        return button;
    }

    private static async Task Mouse(TestPair pair, ActionButton button, BoundKeyFunction function, BoundKeyState state)
    {
        await pair.Client.DoGuiEvent(button, new GUIBoundKeyEventArgs(function, state, default, false, default, default));
        await pair.RunTicksSync(2);
    }

    /// <summary>Turns a held click into a drag. The headless mouse can't move, so the distance it takes is set below zero.</summary>
    private static async Task StartDrag(TestPair pair)
    {
        await pair.Client.WaitAssertion(() =>
        {
            var config = pair.Client.CfgMan;
            var distance = config.GetCVar(CCVars.DragDropDeadZone);
            config.SetCVar(CCVars.DragDropDeadZone, -1f);
            Controller(pair).FrameUpdate(new FrameEventArgs(0.01f));
            config.SetCVar(CCVars.DragDropDeadZone, distance);
            Assert.That(Controller(pair).IsDragging);
        });
    }

    /// <summary>Whether the reset button in the actions window is shown, and whether it is disabled.</summary>
    private static async Task<(bool Visible, bool Disabled)> ResetButton(TestPair pair)
    {
        var state = (false, false);
        await pair.Client.WaitPost(() =>
        {
            var window = (ActionsWindow) typeof(ActionUIController)
                .GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(Controller(pair))!;
            state = (window.WgResetLayout.Visible, window.WgResetLayout.Disabled);
        });
        return state;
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

    /// <summary>Waits in real time, which the pause before a save is counted in.</summary>
    private static async Task WaitForSend(TestPair pair, Func<bool> done, string message)
    {
        var met = false;
        var until = DateTime.UtcNow + WGActionLayoutClientSystem.SendDelay + TimeSpan.FromSeconds(20);
        while (!met && DateTime.UtcNow < until)
        {
            await Task.Delay(100);
            await pair.RunTicksSync(5);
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
