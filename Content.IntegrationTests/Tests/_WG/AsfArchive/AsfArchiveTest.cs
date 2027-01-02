#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.AsfArchive;
using Content.Client._WG.UserInterface.Controls;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.Server._WG.AsfArchive;
using Content.Server.Database;
using Content.Server.Power.Components;
using Content.Shared._Mono.Company;
using Content.Shared._WG.AsfArchive;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.AsfArchive;

/// <summary>
/// The ASF archive: one report a character a round, kept only when another player from the ASF accepts it, gone at round
/// end otherwise, and read, filed and judged through its window.
/// </summary>
[TestFixture]
[TestOf(typeof(WGAsfArchiveSystem))]
public sealed class AsfArchiveTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: WGTestArchiveShelf
          components:
          - type: Transform
            anchored: true
          - type: WGAsfArchive
        """;

    [Test]
    public async Task ReportsAreKeptOnlyWhenSomebodyElseAcceptsThem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var ent = server.EntMan;
        var archive = ent.System<WGAsfArchiveSystem>();
        var ui = ent.System<UserInterfaceSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var map = await pair.CreateTestMap();
        var writerSession = await server.AddDummySession("WGArchiveWriter");
        var warden = pair.Player!;

        EntityUid writer = default, member = default;
        Entity<WGAsfArchiveComponent> desk = default, shelf = default;
        await server.WaitPost(() =>
        {
            var maps = ent.System<SharedMapSystem>();
            for (var x = -3; x <= 3; x++)
            for (var y = -3; y <= 3; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);

            var minds = ent.System<SharedMindSystem>();
            EntityUid Somebody(ICommonSession player, string name, float x)
            {
                var body = ent.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid.Owner, x, 0.5f));
                ent.System<MetaDataSystem>().SetEntityName(body, name);
                minds.TransferTo(minds.CreateMind(player.UserId, name).Owner, body);
                ent.System<SharedGodmodeSystem>().EnableGodmode(body);
                return body;
            }

            member = Somebody(warden, "Ilse Marr", 0.5f);
            writer = Somebody(writerSession, "Tobin Reyes", 1.5f);
            Join(ent, member);
            var uid = ent.SpawnAttachedTo("WGAsfArchiveConsole", new EntityCoordinates(map.Grid.Owner, 0.5f, 1.5f));
            ent.GetComponent<ApcPowerReceiverComponent>(uid).NeedsPower = false;
            desk = (uid, ent.GetComponent<WGAsfArchiveComponent>(uid));
            uid = ent.SpawnAttachedTo("WGTestArchiveShelf", new EntityCoordinates(map.Grid.Owner, 1.5f, 1.5f));
            shelf = (uid, ent.GetComponent<WGAsfArchiveComponent>(uid));
        });
        await PoolManager.WaitUntil(server, () => ent.GetComponent<ApcPowerReceiverComponent>(desk).Powered);

        List<WGArchiveReport> Staff(Guid user)
        {
            var task = archive.GetStaffReports(user);
            return task.GetAwaiter().GetResult();
        }

        var first = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(archive.TryFile(writer, desk, "  ", "words"), Is.False, "a report without a title was taken");
            Assert.That(archive.TryFile(writer, desk, "Title", " \n "), Is.False, "an empty report was taken");
            Assert.That(archive.TryFile(writer, desk, "Title", new string('a', WGArchiveRules.MaxText + 1)), Is.False, "too long a report was taken");
            Assert.That(archive.TryFile(writer, desk, "Lights in the Trench", "We counted nine [color=red]lamps[/color]."), Is.True);
            Assert.That(archive.TryFile(writer, shelf, "Another", "One too many."), Is.False, "two reports in one round");
            Assert.That(archive.TryFile(member, shelf, "Watch Notes", "A quiet night."), Is.True);

            // The bare object has a verb of its own; the terminal opens by activating it.
            var verb = Loc.GetString("wg-asf-archive-verb");
            Assert.That(Verbs(ent, member, shelf).Count(v => v.Text == verb), Is.EqualTo(1));
            Assert.That(Verbs(ent, member, desk).Any(v => v.Text == verb), Is.False);
            Assert.That(ui.TryOpenUi(desk.Owner, WGAsfArchiveUiKey.Key, member), Is.True);
        });
        await pair.RunTicksSync(15);

        await server.WaitPost(() => first = Staff(writerSession.UserId).Single().Id);
        var own = 0;
        await server.WaitPost(() => own = Staff(warden.UserId).Single().Id);
        await server.WaitAssertion(() =>
        {
            Assert.That(first, Is.Negative);
            Assert.That(archive.Accept(member, own).GetAwaiter().GetResult(), Is.False, "an author accepted their own report");
            Assert.That(archive.Accept(writer, own).GetAwaiter().GetResult(), Is.False, "somebody outside the ASF accepted a report");
            Assert.That(archive.TurnDown(writer, own), Is.False);
            Assert.That(archive.Pick(), Is.Null);
        });

        // The member turns the first report down in the window, and its author files again.
        WGAsfArchiveWindow window = default!;
        await client.WaitPost(() =>
            window = client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGAsfArchiveWindow>().Single());
        await PoolManager.WaitUntil(client, () => window.Lore.Visible, 300);
        await client.WaitAssertion(() =>
        {
            Assert.That(window.FileKey.Disabled, Is.True, "somebody who filed can file again");
            Assert.That(Words(window), Does.Contain("We counted nine [color=red]lamps[/color]."), "a report's text was read as markup");
            window.Tabs.CurrentTab = 1;
        });
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() => Press(window, "wg-asf-archive-turn-down"));
        await PoolManager.WaitUntil(server, () => archive.TryFile(writer, desk, "Lights in the Trench", "We counted ten lamps."));
        await pair.RunTicksSync(15);
        await client.WaitAssertion(() => Press(window, "wg-asf-archive-accept"));
        await PoolManager.WaitUntil(server, () => archive.Pick() != null);
        await pair.RunTicksSync(15);

        var stored = await db.GetArchiveReportsAsync(10);
        Assert.That(stored, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(stored[0].Author, Is.EqualTo("Tobin Reyes"));
            Assert.That(stored[0].Text, Is.EqualTo("We counted ten lamps."));
            Assert.That(stored[0].UserId, Is.EqualTo(writerSession.UserId.UserId));
            Assert.That(stored[0].AcceptedById, Is.EqualTo(warden.UserId.UserId));
        });

        // Searching, by a word nobody wrote and by author.
        await client.WaitPost(() => window.Tabs.CurrentTab = 0);
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            Assert.That(Words(window), Does.Contain("We counted ten lamps."));
            window.Search.Text = "nobody wrote this";
            Press(window, "wg-asf-archive-find");
        });
        await pair.RunTicksSync(15);
        await client.WaitAssertion(() =>
        {
            Assert.That(Words(window), Does.Not.Contain("We counted ten lamps."));
            window.Search.Text = "tobin";
            Press(window, "wg-asf-archive-find");
        });
        await pair.RunTicksSync(15);
        await client.WaitAssertion(() => Assert.That(Words(window), Does.Contain("We counted ten lamps.")));

        // No power, no records.
        await server.WaitPost(() => ent.GetComponent<ApcPowerReceiverComponent>(desk).NeedsPower = true);
        await PoolManager.WaitUntil(server, () => !ui.IsUiOpen(desk.Owner, WGAsfArchiveUiKey.Key));

        // What nobody accepted ends with the round; what was kept doesn't.
        await server.WaitPost(() => ent.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent()));
        await pair.RunTicksSync(10);
        Assert.That(await archive.GetStaffReports(warden.UserId), Is.Empty, "a waiting report outlived its round");
        Assert.That(await archive.GetStaffReports(writerSession.UserId), Has.Count.EqualTo(1));
        await server.WaitAssertion(() => Assert.That(archive.Pick()?.Title, Is.EqualTo("Lights in the Trench")));

        Assert.That(await archive.Remove(stored[0].Id, "test"), Is.True);
        Assert.That(await archive.Remove(stored[0].Id, "test"), Is.False);
        Assert.That(archive.Pick(), Is.Null, "a removed report can still be read");
        await pair.CleanReturnAsync();
    }

    [Test]
    public void AnExcerptEndsAtAWord()
    {
        Assert.That(WGAsfArchiveSystem.Excerpt("Two\n\nlines", 40), Is.EqualTo("Two lines"));
        var cut = WGAsfArchiveSystem.Excerpt("The mast at the ridge went dark before we came", 30);
        Assert.That(cut, Is.EqualTo("The mast at the ridge went…"));
        Assert.That(WGAsfArchiveSystem.Excerpt(new string('a', 200), 30), Has.Length.EqualTo(30));
    }

    private static void Join(IEntityManager ent, EntityUid body)
    {
        var company = ent.EnsureComponent<CompanyComponent>(body);
        company.CompanyName = "WGAsf";
        ent.Dirty(body, company);
    }

    private static IEnumerable<Verb> Verbs(IEntityManager ent, EntityUid user, EntityUid target)
    {
        var ev = new GetVerbsEvent<ActivationVerb>(user, target, null, null, true, true, true, new List<VerbCategory>());
        ent.EventBus.RaiseLocalEvent(target, ev);
        return ev.Verbs;
    }

    /// <summary>Everything the window's text lines say, whatever tab they are on.</summary>
    private static List<string> Words(Control root) =>
        All(root).OfType<RichTextLabel>().Select(l => l.GetFormattedMessage()?.ToString() ?? "").ToList();

    /// <summary>Presses the one key with these words.</summary>
    private static void Press(Control root, string key)
    {
        var button = All(root).OfType<Button>().Single(b => b.Text == Loc.GetString(key));
        Assert.That(button.Disabled, Is.False, $"{key} can't be pressed");
        if (button is WGWarnButton warn)
        {
            warn.CooldownTime = TimeSpan.Zero;
            WGButtonTestInput.Click(warn);
        }

        WGButtonTestInput.Click(button);
    }

    private static IEnumerable<Control> All(Control root) => root.Children.SelectMany(c => All(c).Prepend(c));
}
