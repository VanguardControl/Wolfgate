#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.IntegrationTests.Pair;
using Content.Server._WG.PlayerPanel;
using Content.Server._WG.PlayerPanel.Sections;
using Content.Server.Administration.Managers;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Content.Shared.Mind;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.PlayerPanel;

/// <summary>
/// The Player Panel's frame: an action refuses without its flag, a player who disconnected can still be opened and
/// acted on, a viewer who loses their rights gets nothing, and the right-click menu offers the panel on players' bodies.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPlayerPanelSystem))]
public sealed class PlayerPanelTest
{
    private const string Human = "MobHuman";

    [Test]
    public async Task EveryActionRefusesWithoutItsFlag()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var panels = server.System<WGPlayerPanelSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var map = await pair.CreateTestMap();
        var session = await Promote(pair);

        await server.WaitAssertion(() =>
        {
            var body = server.EntMan.SpawnAttachedTo(Human, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, body);
            var data = admins.GetAdminData(session)!;
            var all = data.Flags;
            var refused = Words(server, "wg-player-panel-result-no-permission");

            Assert.Multiple(() =>
            {
                foreach (var section in panels.Sections)
                {
                    foreach (var action in section.Actions)
                    {
                        foreach (var flag in Bits(WGPlayerPanelIds.Base | section.Flags | action.Flags))
                        {
                            data.Flags = all & ~flag & ~action.Or;
                            var result = panels.Run(session, session.UserId, null, section.Id, action.Id, confirmed: true).GetAwaiter().GetResult();
                            data.Flags = all;
                            Assert.That(result.Done, Is.False, $"{section.Id}/{action.Id} ran without {flag}.");
                            Assert.That(result.Text, Is.EqualTo(refused), $"{section.Id}/{action.Id} without {flag}");
                        }
                    }
                }
            });

            // A section isn't listed without its flag either.
            data.Flags = AdminFlags.Admin;
            var view = panels.BuildView(panels.Request(session, session.UserId)!);
            data.Flags = all;
            Assert.That(view.Sections.Any(section => section.Id == "Assist"), Is.False, "Assist needs the AHelp flag as well.");
            Assert.That(view.Sections.Any(section => section.Id == WGPlayerPanelIds.Overview), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADisconnectedPlayerCanBeOpened()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var panels = server.System<WGPlayerPanelSystem>();
        var minds = server.System<SharedMindSystem>();
        var map = await pair.CreateTestMap();
        var session = await Promote(pair);
        var left = await server.AddDummySession("WGLeftBehind");
        var user = left.UserId;
        EntityUid body = default;

        await server.WaitPost(() =>
        {
            body = entMan.SpawnAttachedTo(Human, map.GridCoords);
            server.System<MetaDataSystem>().SetEntityName(body, "Tamsin Vale");
            minds.TransferTo(minds.GetOrCreateMind(user), body);
            Assert.That(left.AttachedEntity, Is.EqualTo(body), "Precondition: the player is in the body.");
        });
        await server.RemoveDummySession(left);

        await server.WaitAssertion(() =>
        {
            var subject = panels.Subject(user);
            Assert.That(subject, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(subject!.Session, Is.Null);
                Assert.That(subject.Username, Is.EqualTo("WGLeftBehind"));
                Assert.That(subject.Body, Is.EqualTo(body));
                Assert.That(panels.Row(subject).Flags.HasFlag(WGPlayerPanelRowFlags.Disconnected), Is.True);
            });

            Assert.That(panels.TryOpen(session, body), Is.True, "The empty body leads to the player's panel.");
            Assert.That(panels.Panels.Single().User, Is.EqualTo(user));

            var frozen = panels.Run(session, user, null, WGPlayerPanelIds.Header, WGHeaderSection.Freeze).GetAwaiter().GetResult();
            Assert.That(frozen.Done, Is.True, frozen.Text);
            Assert.That(entMan.HasComponent<AdminFrozenComponent>(body), Is.True);

            // What needs the player themselves says so instead of failing.
            var kick = panels.Run(session, user, null, WGPlayerPanelIds.Record, WGRecordSection.Kick, confirmed: true).GetAwaiter().GetResult();
            Assert.That(kick.Done, Is.False);
        });

        var ui = client.ResolveDependency<IUserInterfaceManager>();
        WGPlayerPanelWindow? window = null;
        await WaitFor(pair, () =>
        {
            window ??= ui.WindowRoot.Children.OfType<WGPlayerPanelWindow>().FirstOrDefault();
            return window != null && window.TabIds.Any() && window.Players.Shown.Contains(user);
        }, "The window never showed the player who left.");

        await client.WaitAssertion(() =>
        {
            Assert.That(window!.TabIds, Is.SupersetOf(new[] { WGPlayerPanelIds.Overview, WGPlayerPanelIds.Record, WGPlayerPanelIds.Tools }));
            window.Players.SetFilter(WGPlayerPanelFilter.Disconnected);
            Assert.That(window.Players.Shown, Does.Contain(user).And.Not.Contain(session.UserId));
            window.Players.SetFilter(null);
            window.Players.Search("tamsin");
            Assert.That(window.Players.Shown, Is.EqualTo(new[] { user }), "The search finds a character by name.");
        });

        await server.WaitPost(() => panels.Panels.Single().Close());
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ADeadminnedViewerGetsNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var panels = server.System<WGPlayerPanelSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var session = await Promote(pair);

        await server.WaitAssertion(() =>
        {
            panels.Open(session, session.UserId);
            panels.Open(session, session.UserId, tab: WGPlayerPanelIds.Record);
            Assert.That(panels.Panels, Has.Count.EqualTo(1), "A second open turns the panel that is there.");
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() => admins.DeAdmin(session));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(panels.Panels, Is.Empty, "Losing the admin rights closes the panel.");
            Assert.That(panels.Request(session, session.UserId), Is.Null);
            Assert.That(panels.Run(session, session.UserId, null, WGPlayerPanelIds.Record, WGRecordSection.OpenNotes).GetAwaiter().GetResult().Done, Is.False);
            panels.Open(session, session.UserId);
            Assert.That(panels.Panels, Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The Tools tab lists the staff verbs by name, asks before the ones that hurt, runs them through the verb system
    /// and leaves a line on the player's timeline.
    /// </summary>
    [Test]
    public async Task ToolsListAndRunStaffVerbs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var panels = server.System<WGPlayerPanelSystem>();
        var history = server.System<WGPlayerPanelHistorySystem>();
        var minds = server.System<SharedMindSystem>();
        var admins = server.ResolveDependency<IAdminManager>();
        var map = await pair.CreateTestMap();
        var session = await Promote(pair);
        var player = await server.AddDummySession("WGToolTarget");

        await server.WaitAssertion(() =>
        {
            var viewer = entMan.SpawnAttachedTo(Human, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, viewer);
            var body = entMan.SpawnAttachedTo(Human, map.GridCoords);
            minds.TransferTo(minds.GetOrCreateMind(player.UserId), body);

            var section = panels.Section(WGPlayerPanelIds.Tools)!;
            var tools = ((WGPlayerPanelToolsData) section.GetData(panels.Request(session, player.UserId)!, null)!).Tools;
            var smites = Words(server, "verb-categories-smite");
            Assert.Multiple(() =>
            {
                Assert.That(tools.Select(tool => tool.Key), Is.Unique);
                Assert.That(tools.Where(tool => tool.Name.StartsWith("admin-smite")).Select(tool => tool.Name), Is.Empty, "A smite shows the key of its name.");
                Assert.That(tools.Any(tool => tool.Group == smites), Is.True);
                Assert.That(tools.Where(tool => tool.Group == smites).All(tool => tool.Warns), Is.True);
            });

            var smite = tools.First(tool => tool.Group == smites);
            var unconfirmed = panels.Run(session, player.UserId, null, WGPlayerPanelIds.Tools, WGToolsSection.Use, new WGPlayerPanelTextArgs(smite.Key)).GetAwaiter().GetResult();
            Assert.That(unconfirmed.Done, Is.False);
            Assert.That(entMan.Deleted(body), Is.False);

            var freeze = tools.First(tool => tool.Name == Words(server, "admin-verbs-freeze"));
            var used = panels.Run(session, player.UserId, null, WGPlayerPanelIds.Tools, WGToolsSection.Use, new WGPlayerPanelTextArgs(freeze.Key)).GetAwaiter().GetResult();
            Assert.That(used.Done, Is.True, used.Text);
            Assert.That(entMan.HasComponent<AdminFrozenComponent>(body), Is.True);
            Assert.That(history.Timeline(player.UserId).Count(entry => entry.Kind == WGPlayerPanelMoment.Staff), Is.EqualTo(1),
                "The verb is on the timeline once.");

            // Smites are for the Fun flag, and the verbs check that themselves.
            var data = admins.GetAdminData(session)!;
            var all = data.Flags;
            data.Flags = all & ~AdminFlags.Fun;
            var fewer = ((WGPlayerPanelToolsData) section.GetData(panels.Request(session, player.UserId)!, null)!).Tools;
            data.Flags = all;
            Assert.That(fewer.Any(tool => tool.Group == smites), Is.False);
        });

        await server.RemoveDummySession(player);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TimelineAndHandoverKeepTheirLimits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var history = server.System<WGPlayerPanelHistorySystem>();
        var user = new NetUserId(Guid.NewGuid());

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i <= WGPlayerPanelHistorySystem.MaxEntries; i++)
            {
                history.Add(user, WGPlayerPanelMoment.Ship, i.ToString());
            }

            Assert.That(history.Timeline(user), Has.Count.EqualTo(WGPlayerPanelHistorySystem.MaxEntries));
            Assert.That(history.Timeline(user)[0].Text, Is.EqualTo("1"), "The oldest entry goes first.");

            Assert.That(history.Handover(user), Is.Null);
            history.SetHandover(user, new string('a', WGPlayerPanelHistorySystem.MaxHandover + 50), "Staff");
            Assert.That(history.Handover(user)!.Text, Has.Length.EqualTo(WGPlayerPanelHistorySystem.MaxHandover));
            Assert.That(history.Handover(user)!.By, Is.EqualTo("Staff"));
            history.SetHandover(user, "  ", "Staff");
            Assert.That(history.Handover(user), Is.Null, "An empty note takes it off.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The list changes rows in place, and only pins and names move them.</summary>
    [Test]
    public async Task TheListKeepsItsRows()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var memory = client.System<WGPlayerPanelClientSystem>();
            var list = new WGPlayerPanelList(memory);
            var anna = Row("anna", "Anna");
            var bert = Row("bert", "Bert");
            var carl = Row("carl", "Carl");
            list.Update(new WGPlayerPanelRosterMessage(true, new List<WGPlayerPanelRow> { carl, anna, bert }, new List<NetUserId>()));
            Assert.That(list.Shown, Is.EqualTo(new[] { anna.User, bert.User, carl.User }));

            list.Update(new WGPlayerPanelRosterMessage(false, new List<WGPlayerPanelRow> { bert with { State = WGPlayerPanelState.Critical } }, new List<NetUserId>()));
            Assert.That(list.Shown, Is.EqualTo(new[] { anna.User, bert.User, carl.User }));
            list.SetFilter(WGPlayerPanelFilter.Hurt);
            Assert.That(list.Shown, Is.EqualTo(new[] { bert.User }));
            list.SetFilter(null);

            memory.TogglePin(carl.User);
            list.Arrange();
            Assert.That(list.Shown, Is.EqualTo(new[] { carl.User, anna.User, bert.User }), "Pinned players come first.");
            memory.TogglePin(carl.User);

            list.Update(new WGPlayerPanelRosterMessage(false, new List<WGPlayerPanelRow>(), new List<NetUserId> { anna.User }));
            Assert.That(list.Shown, Is.EqualTo(new[] { bert.User, carl.User }));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A player's body has Player Panel where another entity has View Variables.</summary>
    [Test]
    public async Task TheRightClickMenuOffersThePanel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var session = await Promote(pair);
        EntityUid body = default, other = default;

        await server.WaitPost(() =>
        {
            body = server.EntMan.SpawnAttachedTo(Human, map.GridCoords);
            other = server.EntMan.SpawnAttachedTo(Human, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, body);
        });
        await pair.RunTicksSync(15);

        await client.WaitAssertion(() =>
        {
            var verbs = client.System<SharedVerbSystem>();
            var me = pair.ToClientUid(body);
            var mine = verbs.GetLocalVerbs(me, me, typeof(Verb)).OfType<VvVerb>().Select(verb => verb.Text).ToList();
            var theirs = verbs.GetLocalVerbs(pair.ToClientUid(other), me, typeof(Verb)).OfType<VvVerb>().Select(verb => verb.Text).ToList();
            var loc = client.ResolveDependency<ILocalizationManager>();
            Assert.Multiple(() =>
            {
                Assert.That(mine, Is.EqualTo(new[] { loc.GetString("wg-player-panel-verb") }));
                Assert.That(theirs, Is.EqualTo(new[] { loc.GetString("view-variables") }));
            });
        });

        await pair.CleanReturnAsync();
    }

    private static async Task<ICommonSession> Promote(TestPair pair)
    {
        var server = pair.Server;
        var admins = server.ResolveDependency<IAdminManager>();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        await server.WaitPost(() =>
        {
            if (admins.IsAdmin(session, includeDeAdmin: true))
                admins.ReAdmin(session);
            else
                admins.PromoteHost(session);
        });
        await pair.RunTicksSync(5);
        Assert.That(admins.HasAdminFlag(session, AdminFlags.Admin), Is.True, "Precondition: the player is an admin.");
        return session;
    }

    private static async Task WaitFor(TestPair pair, Func<bool> done, string message)
    {
        var met = false;
        for (var i = 0; i < 300 && !met; i++)
        {
            await pair.RunTicksSync(2);
            await Task.Delay(5);
            await pair.Client.WaitPost(() => met = done());
        }

        Assert.That(met, message);
    }

    private static string Words(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server, string id)
    {
        return server.ResolveDependency<ILocalizationManager>().GetString(id);
    }

    private static IEnumerable<AdminFlags> Bits(AdminFlags flags)
    {
        for (var i = 0; i < 32; i++)
        {
            var flag = (AdminFlags) (1u << i);
            if ((flags & flag) != 0)
                yield return flag;
        }
    }

    private static WGPlayerPanelRow Row(string username, string character)
    {
        return new WGPlayerPanelRow(new NetUserId(Guid.NewGuid()), username, character, string.Empty, string.Empty, string.Empty, null,
            WGPlayerPanelState.Alive, WGPlayerPanelRowFlags.None);
    }
}
