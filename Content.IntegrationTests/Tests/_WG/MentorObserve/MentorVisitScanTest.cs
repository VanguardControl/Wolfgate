#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.MentorHelp;
using Content.Client.HealthAnalyzer.UI;
using Content.Client.Popups;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.IntegrationTests.Tests._WG.MentorHelp;
using Content.Server._WG.MentorHelp;
using Content.Server._WG.MentorObserve;
using Content.Server._WG.Mentors;
using Content.Server.Administration.Managers;
using Content.Server.Medical;
using Content.Shared._WG.MentorObserve;
using Content.Shared._WG.Mentors;
using Content.Shared.MedicalScanner;
using Content.Shared.Mind;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.MentorObserve;

/// <summary>
/// A visiting mentor's medical scan (suggestion 2795): trainees and mentors, watching or as a critter, on spoiler-safe
/// questions too; for them alone, only during the visit, and the asker is told.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMentorVisitSystem))]
public sealed class MentorVisitScanTest
{
    [TestCase(MentorTier.Trainee, "MobObserver", MentorVisitKind.Watch, false)]
    [TestCase(MentorTier.Trainee, "MobObserver", MentorVisitKind.Watch, true)]
    [TestCase(MentorTier.Mentor, "MobHuman", MentorVisitKind.Watch, false)]
    [TestCase(MentorTier.Mentor, "MobHuman", MentorVisitKind.Critter, false)]
    [TestCase(MentorTier.Mentor, "MobObserver", MentorVisitKind.Critter, true)]
    public async Task VisitingMentorScansTheAsker(MentorTier tier, string body, MentorVisitKind kind, bool secret)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var visits = server.System<WGMentorVisitSystem>();
        var analyzer = server.System<HealthAnalyzerSystem>();
        var ui = server.System<UserInterfaceSystem>();
        var (mentor, _, asker, askerBody, ticket) = await MentorObserveTest.Setup(pair, tier, body, secret);

        EntityUid vessel = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(visits.Scan(mentor), Is.False, "A mentor scanned without visiting.");
            StartVisit(visits, mentor, asker, ticket, kind);
            vessel = mentor.AttachedEntity!.Value;

            Assert.That(visits.Scan(mentor), "The visiting mentor can't scan.");
            Assert.That(analyzer.IsGhostScanning(vessel, askerBody));

            ui.OpenUi(vessel, HealthAnalyzerUiKey.Key, askerBody);
            Assert.That(ui.IsUiOpen(vessel, HealthAnalyzerUiKey.Key, askerBody), Is.False, "Someone else opened the mentor's scan.");
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(analyzer.IsGhostScanning(vessel, askerBody), "The scan ended by itself.");
            visits.Return(mentor);
            Assert.That(visits.Scan(mentor), Is.False, "The scan outlived the visit.");
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(analyzer.IsGhostScanning(vessel, askerBody), Is.False,
            "The scan stayed open after the visit."));

        await Finish(pair, asker);
    }

    /// <summary>The button is in the window only during a visit, and opens the analyzer with a report.</summary>
    [Test]
    public async Task ButtonOpensTheAnalyzer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var visits = server.System<WGMentorVisitSystem>();
        var help = server.System<WGMentorHelpSystem>();
        var mentors = server.System<WGMentorSystem>();
        var loc = client.ResolveDependency<ILocalizationManager>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var map = await MentorObserveTest.BreathableMap(pair);
        var (asker, _) = await MentorObserveTest.Embodied(pair, "asker", map);
        var me = await EmbodyClient(pair, map, "MobObserver");

        await MentorHelpTicketTest.Run(pair, async () =>
        {
            await mentors.GrantAsync(me.UserId, MentorTier.Trainee, null, MentorRows.SourceStaff);
            return true;
        });
        await MentorHelpTicketTest.WaitFor(pair, () => mentors.IsOnDuty(me.UserId), "I never went on duty.");

        var ticket = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(help.Open(asker, "Why am I hurt?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            ticket = help.GetOpenTicket(asker.UserId)!.Id;
            Assert.That(help.Claim(me, ticket));
        });
        await pair.RunTicksSync(10);

        await client.WaitPost(() => ui.GetUIController<MentorHelpUIController>().Open());
        await pair.RunTicksSync(5);
        await client.WaitPost(() => ui.GetUIController<MentorHelpUIController>().OpenTicket(ticket));
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() => Assert.That(ScanButton(ui, loc), Is.Null, "The scan is offered without a visit."));

        await server.WaitAssertion(() => StartVisit(visits, me, asker, ticket, MentorVisitKind.Watch));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var button = ScanButton(ui, loc);
            Assert.That(button, Is.Not.Null, "No scan button during the visit.");
            Assert.That(button!.Disabled, Is.False);
            WGButtonTestInput.Click(button);
        });
        await pair.RunSeconds(2);

        await client.WaitAssertion(() =>
        {
            var window = ui.WindowRoot.Children.OfType<HealthAnalyzerWindow>().SingleOrDefault();
            Assert.That(window, Is.Not.Null, "The button opened no analyzer.");
            Assert.That(window!.FindControl<Label>("NoPatientDataText").Visible, Is.False, "The analyzer got no report.");
        });

        await server.WaitPost(() => visits.Return(me));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(ScanButton(ui, loc), Is.Null, "The scan is offered after the visit.");
            Assert.That(ui.WindowRoot.Children.OfType<HealthAnalyzerWindow>(), Is.Empty, "The analyzer stayed open after the visit.");
        });

        await Finish(pair, asker);
    }

    /// <summary>The asker gets a popup when the scan opens, and not again while it is open.</summary>
    [Test]
    public async Task AskerIsTold()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var visits = server.System<WGMentorVisitSystem>();
        var help = server.System<WGMentorHelpSystem>();
        var text = client.ResolveDependency<ILocalizationManager>().GetString("wg-mentor-visit-scanned");
        var (mentor, _, other, _, _) = await MentorObserveTest.Setup(pair, MentorTier.Mentor);
        var map = await MentorObserveTest.BreathableMap(pair);
        var me = await EmbodyClient(pair, map, "MobHuman");

        await server.WaitAssertion(() =>
        {
            Assert.That(help.Open(me, "What is wrong with me?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened));
            var ticket = help.GetOpenTicket(me.UserId)!.Id;
            Assert.That(help.Claim(mentor, ticket));
            StartVisit(visits, mentor, me, ticket, MentorVisitKind.Watch);
            Assert.That(visits.Scan(mentor));
            Assert.That(visits.Scan(mentor));
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var told = client.System<PopupSystem>().WorldLabels.Where(l => l.Text.StartsWith(text)).ToList();
            Assert.That(told, Has.Count.EqualTo(1), "The asker wasn't told of the scan.");
            Assert.That(told[0].Text, Is.EqualTo(text), "A second press while it was open told them again.");
        });

        await server.WaitPost(() => help.End(me));
        await Finish(pair, other);
    }

    private static void StartVisit(WGMentorVisitSystem visits, ICommonSession mentor, ICommonSession asker, int ticket, MentorVisitKind kind)
    {
        var request = new WGMentorVisitRequestEvent
        {
            TicketId = ticket,
            Kind = kind,
            Critter = kind == MentorVisitKind.Critter ? "WGMentorCritterMouse" : null,
        };
        Assert.That(visits.RequestVisit(mentor, request), Is.Null);
        visits.AnswerVisit(asker, ticket, true);
        Assert.That(visits.VisitOf(mentor.UserId)?.Kind, Is.EqualTo(kind));
    }

    /// <summary>Puts the test client, as a plain player, in a new body.</summary>
    private static async Task<ICommonSession> EmbodyClient(TestPair pair, MapId map, string prototype)
    {
        var server = pair.Server;
        var me = server.ResolveDependency<IPlayerManager>().Sessions.Single(s => s.UserId == pair.Client.User);
        await server.WaitPost(() =>
        {
            server.ResolveDependency<IAdminManager>().DeAdmin(me);
            var minds = server.System<SharedMindSystem>();
            var body = server.EntMan.Spawn(prototype, new MapCoordinates(0, 0, map));
            var mind = minds.CreateMind(me.UserId, "me");
            minds.TransferTo(mind.Owner, body, mind: mind.Comp);
        });
        await pair.RunTicksSync(10);
        return me;
    }

    private static Button? ScanButton(IUserInterfaceManager ui, ILocalizationManager loc)
    {
        var text = loc.GetString("wg-mentor-visit-scan");
        return Buttons(ui.WindowRoot).FirstOrDefault(b => b.VisibleInTree && b.Text == text);
    }

    private static IEnumerable<Button> Buttons(Control root)
    {
        return root.Children.SelectMany(c => c is Button button ? new[] { button } : Buttons(c));
    }

    private static async Task Finish(TestPair pair, ICommonSession asker)
    {
        await pair.Server.WaitPost(() => pair.Server.System<WGMentorHelpSystem>().End(asker));
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }
}
