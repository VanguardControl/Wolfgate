#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.PersonalFiles.UI;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.Server._WG.PersonalFiles;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.PersonalFiles;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.PersonalFiles;

/// <summary>The Records tab of the creator gets the file, edits it, saves it with the character and previews what the server sends.</summary>
[TestFixture]
[TestOf(typeof(WGPersonalFileEditor))]
public sealed class WGPersonalFileTabTest
{
    private const int Slot = 0;

    private static IEnumerable<Control> Children(Control parent)
    {
        return parent.Children.SelectMany(child => new[] { child }.Concat(Children(child)));
    }

    /// <summary>A marine with an empty file in the first slot, open in the creator on the Records tab.</summary>
    private static async Task<(HumanoidProfileEditor Creator, WGPersonalFileEditor Tab)> Open(TestPair pair)
    {
        var server = pair.Server;
        var client = pair.Client;
        var user = pair.Player!.UserId;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var states = client.ResolveDependency<IStateManager>();
        await Until(pair, () => states.CurrentState is LobbyState, "the lobby");
        await server.ResolveDependency<IServerDbManager>().SaveCharacterSlotAsync(user, null, Slot);

        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithName("Ines Halloran")
            .WithJobPriorities(new Dictionary<ProtoId<JobPrototype>, JobPriority> { ["Deputy"] = JobPriority.High });
        Task? saving = null;
        await server.WaitPost(() => saving = prefs.SetProfile(user, Slot, profile));
        await Until(pair, () => saving!.IsCompleted, "the character to be saved");
        await server.WaitPost(() => prefs.ResendPreferences(user));
        await pair.RunTicksSync(20);

        HumanoidProfileEditor creator = default!;
        WGPersonalFileEditor tab = default!;
        await client.WaitAssertion(() =>
        {
            var lobby = ((LobbyState) states.CurrentState).Lobby!;
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            creator = Children(lobby).OfType<HumanoidProfileEditor>().Single();
            tab = Children(creator).OfType<WGPersonalFileEditor>().Single();
            Assert.That(creator.PersonalFileDraft, Is.Null);
            creator.FindControl<TabContainer>("TabContainer").CurrentTab = creator.FindControl<BoxContainer>("PersonalFileTab").GetPositionInParent();
        });
        await Until(pair, () => tab.Prompts[0].VisibleInTree, "the file");
        return (creator, tab);
    }

    private static async Task Until(TestPair pair, Func<bool> condition, string what)
    {
        for (var tick = 0; tick < 900 && !condition(); tick++)
            await pair.RunTicksSync(1);

        Assert.That(condition(), $"Waited 900 ticks for {what}.");
    }

    private static async Task<WGPersonalFileData> Stored(TestPair pair, Func<WGPersonalFileData, bool> fits, int slot = Slot)
    {
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        for (var tick = 0; tick < 900; tick++)
        {
            var file = WGPersonalFileRows.FromRow((await db.GetPersonalFileAsync(pair.Player!.UserId.UserId, slot))?.File);
            if (fits(file))
                return file;

            await pair.RunTicksSync(1);
        }

        Assert.Fail("The database never got the file.");
        return default!;
    }

    private static WGFilePromptField Field(WGPersonalFileEditor tab, string prompt)
    {
        return tab.Prompts.Single(field => field.Prompt.ID == prompt);
    }

    [Test]
    public async Task TheTabEditsAndSaves()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var client = pair.Client;
        var (creator, tab) = await Open(pair);
        var save = creator.FindControl<Button>("SaveButton");

        await client.WaitAssertion(() =>
        {
            Assert.That(save.Disabled, "An untouched file counts as a change.");
            Assert.That(Field(tab, "WGFileLanguages").Text, Is.Not.Empty, "The character's languages aren't filled in.");

            // The list has what fits a Human marine, closest first.
            var birthplace = Field(tab, "WGFileBirthplace");
            birthplace.OpenList();
            var rows = birthplace.Rows.OfType<Button>().ToList();
            Assert.That(rows[0].Text, Is.EqualTo(Loc.GetString("wg-file-birthplace-un-1")));
            Assert.That(rows.Select(row => row.Text), Does.Not.Contain(Loc.GetString("wg-file-birthplace-dyn-1")));
            Assert.That(rows.Select(row => row.Text), Does.Not.Contain(Loc.GetString("wg-file-birthplace-ipc-1")));
        });

        // The list was only just opened, and is laid out with the next frame.
        WGFilePromptField Birthplace() => Field(tab, "WGFileBirthplace");
        await Until(pair, () => Birthplace().Rows.OfType<Button>().First().Width > 0, "the list of suggestions to be laid out");
        await client.WaitAssertion(() =>
        {
            var birthplace = Birthplace();
            WGButtonTestInput.Click(birthplace.Rows.OfType<Button>().First());
            Assert.That(birthplace.Text, Is.EqualTo(Loc.GetString("wg-file-birthplace-un-1")));
            Assert.That(save.Disabled, Is.False, "An answer can't be saved.");

            tab.FillIn();
            Assert.That(birthplace.Text, Is.EqualTo(Loc.GetString("wg-file-birthplace-un-1")), "Fill In for Me changed what the player picked.");
            Assert.That(tab.Prompts.Where(field => field.Prompt.File == WGFileKind.Personnel).Select(field => field.Text), Has.None.Empty);
            Assert.That(tab.Prompts.Where(field => field.Prompt.File == WGFileKind.Medical).Select(field => field.Text), Is.All.Empty, "It fills the open page only.");
            WGButtonTestInput.Click(save);
        });
        var stored = await Stored(pair, file => file.Answers.Count > 0);
        Assert.That(stored.Answers["WGFileBirthplace"], Is.EqualTo("Luna"));
        Assert.That(stored.Answers.ContainsKey("WGFileLanguages"), Is.False, "The languages are stored though nobody changed them.");

        // Saving loads the character again, and the file with it.
        await Until(pair, () => creator.PersonalFileDraft == null && Field(tab, "WGFileBirthplace") is { VisibleInTree: true, Text: "Luna" }, "the saved file");
        await client.WaitAssertion(() => Assert.That(save.Disabled, "The saved file still counts as a change."));
        await pair.CleanReturnAsync();
    }

    /// <summary>What a reader sees on the preview is what the server sends that reader.</summary>
    [Test]
    public async Task ThePreviewIsWhatTheServerSends()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var (creator, tab) = await Open(pair);
        await pair.Client.WaitAssertion(() =>
        {
            tab.FillIn();
            tab.Open(WGFilePage.Medical);
            tab.FillIn();
            tab.Open(WGFilePage.Security);
            tab.FillIn();
            tab.File.Texts[WGFileKind.Private] = "a secret";
            tab.File.State(WGFileFact.Allergies, WGFactStatement.False, "None at all");
            tab.Open(WGFilePage.Preview);
        });

        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan;
            var profile = (HumanoidCharacterProfile) server.ResolveDependency<IServerPreferencesManager>().GetPreferences(pair.Player!.UserId).Characters[Slot];
            var written = WGPersonalFileRules.Clean(tab.File, proto, 4000);
            WGPersonalFileRules.TakePrivate(written, proto);
            var side = new ProtoId<WGFileSidePrototype>("WGFileSideFederation");
            var subject = WGFileSubject.Of(profile, 0, profile.Name, "", new() { side }, Field(tab, "WGFileLanguages").Text, proto);
            foreach (var (viewer, role) in new[]
                     {
                         (WGPersonalFileEditor.Viewer.Stranger, WGFileRole.Stranger), (WGPersonalFileEditor.Viewer.Doctor, WGFileRole.Doctor),
                         (WGPersonalFileEditor.Viewer.Officer, WGFileRole.Officer), (WGPersonalFileEditor.Viewer.OtherOfficer, WGFileRole.Stranger),
                     })
            {
                var shown = tab.Views(viewer);
                var kinds = WGPersonalFileRules.Kinds.Where(kind => WGFileReaders.Reading(role, kind) == WGFileReading.Yes).ToList();
                Assert.That(shown.Select(view => view.Kind), Is.EqualTo(kinds), $"{viewer} is shown the wrong parts.");
                foreach (var view in shown)
                {
                    var sent = WGFileViews.Build(subject, written, view.Kind, side, WGFileReading.Yes, new(), proto);
                    Assert.That(view.Answers, Is.EqualTo(sent.Answers).And.Not.Empty);
                    Assert.That(view.Facts, Is.EqualTo(sent.Facts));
                    Assert.That(view.Text, Is.EqualTo(sent.Text));
                    Assert.That(view.FileNumber, Is.EqualTo(sent.FileNumber));
                }
            }
        });

        await pair.Client.WaitAssertion(() =>
        {
            tab.ReadAs(WGPersonalFileEditor.Viewer.Doctor);
            var lines = tab.PreviewRecords.SelectMany(record => record.Lines).ToList();
            Assert.That(lines, Does.Contain($"{Loc.GetString("wg-file-fact-name-allergies")}: None at all"));
            Assert.That(lines, Has.None.Contains("a secret"));
            tab.ReadAs(WGPersonalFileEditor.Viewer.Stranger);
            Assert.That(tab.PreviewRecords.Count(), Is.EqualTo(1), "A stranger sees more than the public entry.");
            creator.ResetToDefault();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Nothing on any page is wider than the tab, down to the narrowest creator.</summary>
    [TestCase(420f)]
    [TestCase(640f)]
    public async Task EveryPageFits(float width)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var (_, tab) = await Open(pair);
        await pair.Client.WaitAssertion(() =>
        {
            foreach (var page in Enum.GetValues<WGFilePage>())
            {
                tab.Open(page);
                tab.InvalidateMeasure();
                tab.Measure(new Vector2(width, 700));
                tab.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(width, 700)));
                foreach (var control in Children(tab).Where(control => control.VisibleInTree && control.Parent is not ScrollContainer))
                {
                    Assert.That(control.Position.X + control.Width, Is.LessThanOrEqualTo(control.Parent!.Width + 1), $"{page}: {control.GetType().Name} is cut at {width}.");
                }
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ACopiedCharacterGetsTheFile()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        await Open(pair);
        var files = pair.Client.System<Content.Client._WG.PersonalFiles.WGPersonalFileSystem>();
        var prefs = pair.Server.ResolveDependency<IServerPreferencesManager>();
        var user = pair.Player!.UserId;
        var to = Enumerable.Range(1, 29).First(slot => !prefs.GetPreferences(user).Characters.ContainsKey(slot));
        await pair.Client.WaitPost(() =>
        {
            files.Save(Slot, "Ines Halloran", new WGPersonalFileData { Texts = new() { [WGFileKind.Medical] = "copied" } });
            files.Copy(Slot, to, "Ines Copy");
        });
        await pair.RunTicksSync(30);
        Task? saving = null;
        await pair.Server.WaitPost(() => saving = prefs.SetProfile(user, to, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithName("Ines Copy")));
        await Until(pair, () => saving!.IsCompleted, "the copy to be saved");
        await Stored(pair, file => file.Texts.GetValueOrDefault(WGFileKind.Medical) == "copied", to);
        await pair.CleanReturnAsync();
    }
}
