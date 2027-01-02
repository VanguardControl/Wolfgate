#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.ChatFormatting;
using Content.Client._WG.ChatInput;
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
using Robust.Shared.GameObjects;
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

    /// <summary>An import without a Private part leaves the notes, says so, and shows the languages of the new species.</summary>
    [Test]
    public async Task AnImportLeavesThePrivateNotes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var client = pair.Client;
        var (creator, tab) = await Open(pair);
        var files = client.System<Content.Client._WG.PersonalFiles.WGPersonalFileSystem>();
        await client.WaitPost(() => files.Save(Slot, "Ines Halloran",
            new WGPersonalFileData { Texts = new() { [WGFileKind.Medical] = "old", [WGFileKind.Private] = "my notes" } }));
        await Stored(pair, file => file.Texts.ContainsKey(WGFileKind.Private));

        async Task Import(WGPersonalFileData? file, string species)
        {
            Task<(WGPersonalFileData? File, string? Notice)>? merging = null;
            await client.WaitPost(() => merging = creator.MergeImportedFile(file));
            await Until(pair, () => merging!.IsCompleted, "the saved file");
            var merged = await merging!;
            await client.WaitPost(() =>
            {
                creator.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies(species).WithName("Ines Halloran"), Slot);
                creator.ShowImportedFile(merged);
            });
            await Until(pair, () => tab.Prompts[0].VisibleInTree, "the imported file");
        }

        var before = Field(tab, "WGFileLanguages").Text;
        await Import(new WGPersonalFileData { Texts = new() { [WGFileKind.Medical] = "new" } }, "Arachnid");
        await client.WaitAssertion(() =>
        {
            Assert.That(creator.PersonalFileDraft!.Texts[WGFileKind.Medical], Is.EqualTo("new"));
            Assert.That(creator.PersonalFileDraft.Texts[WGFileKind.Private], Is.EqualTo("my notes"), "The import emptied the private notes.");
            Assert.That(tab.Notice, Does.Contain(WGFileNames.Part(WGFileKind.Private)), "Nothing says that the notes stayed.");
            Assert.That(tab.Notice, Does.Not.Contain(WGFileNames.Part(WGFileKind.Medical)));
            Assert.That(Field(tab, "WGFileLanguages").Text, Is.Not.EqualTo(before).And.Not.Empty, "The languages are those of the old species.");
        });

        // What wasn't saved yet survives an import without a file.
        await Import(null, "Human");
        await client.WaitAssertion(() =>
        {
            Assert.That(creator.PersonalFileDraft?.Texts.GetValueOrDefault(WGFileKind.Medical), Is.EqualTo("new"));
            Assert.That(Field(tab, "WGFileLanguages").Text, Is.EqualTo(before));
            creator.ResetToDefault();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The box for the Private part is off again for the next character.</summary>
    [Test]
    public async Task TheExportBoxIsOffForTheNextCharacter()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var (creator, tab) = await Open(pair);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(creator.ExportPrivateNotes, Is.False);
            tab.ExportPrivate = true;
            Assert.That(creator.ExportPrivateNotes);
            creator.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), Slot + 1);
            Assert.That(creator.ExportPrivateNotes, Is.False);
            Assert.That(tab.ExportPrivate, Is.False, "The box is still ticked.");
            creator.ResetToDefault();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An export has the Private part if its player asked for it as it began, whatever is open by the time the file is here.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task AnExportKeepsTheChoiceItBeganWith(bool withPrivate)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var client = pair.Client;
        var (creator, tab) = await Open(pair);
        await client.WaitPost(() => client.System<Content.Client._WG.PersonalFiles.WGPersonalFileSystem>().Save(Slot, "Ines Halloran",
            new WGPersonalFileData { Texts = new() { [WGFileKind.Medical] = "old", [WGFileKind.Private] = "my notes" } }));
        await Stored(pair, file => file.Texts.ContainsKey(WGFileKind.Private));
        Task<(WGPersonalFileData? File, bool Ready)>? exporting = null;
        await client.WaitPost(() =>
        {
            tab.ExportPrivate = withPrivate;
            exporting = creator.ExportedPersonalFile();
            creator.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), Slot + 1);
            tab.ExportPrivate = !withPrivate;
        });
        await Until(pair, () => exporting!.IsCompleted, "the file to export");
        var (exported, ready) = await exporting!;
        Assert.That(ready);
        Assert.That(exported!.Texts[WGFileKind.Medical], Is.EqualTo("old"));
        Assert.That(exported.Texts.ContainsKey(WGFileKind.Private), Is.EqualTo(withPrivate));
        await client.WaitPost(creator.ResetToDefault);
        await pair.CleanReturnAsync();
    }

    /// <summary>Without an answer about the file nothing is exported, and a copy isn't taken for a whole one.</summary>
    [Test]
    public async Task NothingIsLostWithoutAWord()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var client = pair.Client;
        var server = pair.Server;
        var (creator, _) = await Open(pair);
        var files = client.System<Content.Client._WG.PersonalFiles.WGPersonalFileSystem>();
        Task<bool>? copying = null;
        Task<(WGPersonalFileData? File, bool Ready)>? exporting = null;
        await server.WaitPost(() =>
        {
            // More than anybody may ask in ten seconds.
            for (var i = 0; i < 20; i++)
            {
                _ = server.System<WGPersonalFileSystem>().OwnFile(pair.Player!, Slot);
            }
        });
        await client.WaitPost(() =>
        {
            exporting = creator.ExportedPersonalFile();
            copying = files.Copy(Slot, Slot + 1, "Ines Copy");
        });
        await Until(pair, () => exporting!.IsCompleted && copying!.IsCompleted, "both answers");
        Assert.That((await exporting!).Ready, Is.False, "An export without the file passes for a whole one.");
        Assert.That(await copying!, Is.False, "A copy without the file passes for a whole one.");
        await pair.CleanReturnAsync();
    }

    /// <summary>A color picker closes with the character whose text it was opened for.</summary>
    [Test]
    public async Task TheColorPickerClosesWithTheCharacter()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var client = pair.Client;
        var (creator, tab) = await Open(pair);
        WGFormatButton? ColorButton() => Children(tab).OfType<WGFormatButton>().Where(button => button.VisibleInTree).ElementAtOrDefault(3);
        await Until(pair, () => ColorButton() is { Width: > 0, Height: > 0 }, "the color button to be laid out");
        await client.WaitAssertion(() =>
        {
            int Pickers() => client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGStylePickerWindow>().Count();
            WGButtonTestInput.Click(ColorButton()!);
            Assert.That(Pickers(), Is.EqualTo(1), "The picker doesn't open.");
            creator.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human"), Slot + 1);
            Assert.That(Pickers(), Is.Zero, "The picker would write into the next character's file.");
            creator.ResetToDefault();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The name above the tabs can be changed while the tab is open. The preview has the new one, and what was typed stays.</summary>
    [Test]
    public async Task ThePreviewFollowsTheName()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var (creator, tab) = await Open(pair);
        await pair.Client.WaitAssertion(() =>
        {
            tab.FillIn();
            var draft = creator.PersonalFileDraft!.Clone();
            tab.Open(WGFilePage.Preview);
            tab.ReadAs(WGPersonalFileEditor.Viewer.Stranger);
            creator.FindControl<LineEdit>("NameEdit").SetText("Ines Vane", true);
            Assert.That(tab.PreviewRecords.Single().Lines, Has.Some.Contains("Ines Vane"));
            Assert.That(creator.PersonalFileDraft!.Matches(draft), "The draft changed with the name.");
            creator.ResetToDefault();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Show Clothing makes a new body for the preview. The photo on the tab is of that one, and what was typed stays.</summary>
    [Test]
    public async Task ThePhotoFollowsTheClothes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var (creator, tab) = await Open(pair);
        var clothes = creator.FindControl<Button>("ShowClothes");
        await Until(pair, () => clothes is { VisibleInTree: true, Width: > 0, Height: > 0 }, "the clothing button to be laid out");
        await pair.Client.WaitAssertion(() =>
        {
            EntityUid? Photo() => Children(tab.PreviewRecords.First()).OfType<SpriteView>().Single().Entity?.Owner;
            tab.FillIn();
            var draft = creator.PersonalFileDraft!.Clone();
            tab.Open(WGFilePage.Preview);
            var before = creator.PreviewDummy;
            Assert.That(Photo(), Is.EqualTo(before));
            WGButtonTestInput.Click(clothes);
            Assert.That(creator.PreviewDummy, Is.Not.EqualTo(before), "The body wasn't replaced, so this tests nothing.");
            Assert.That(Photo(), Is.EqualTo(creator.PreviewDummy), "The photo is still of the deleted body.");
            Assert.That(creator.PersonalFileDraft!.Matches(draft), "The draft changed with the clothes.");
            WGButtonTestInput.Click(clothes);
            creator.ResetToDefault();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A button leaves its group with the creator, so the tab keeps one lit by itself.</summary>
    [Test]
    public async Task OneButtonIsLitAfterTheCreatorWasClosed()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var client = pair.Client;
        var (creator, tab) = await Open(pair);
        async Task Reopen()
        {
            await client.WaitPost(() =>
            {
                var parent = tab.Parent!;
                parent.RemoveChild(tab);
                parent.AddChild(tab);
            });
            await pair.RunTicksSync(5);
        }

        await Reopen();
        await client.WaitAssertion(() =>
        {
            foreach (var page in new[] { WGFilePage.Security, WGFilePage.Medical, WGFilePage.Medical })
            {
                WGButtonTestInput.Click(tab.Tabs[page]);
                Assert.That(tab.Tabs.Where(entry => entry.Value.Pressed).Select(entry => entry.Key), Is.EqualTo(new[] { page }));
            }
        });

        // The statements about the first fact, and then the readers of the preview.
        await Reopen();
        await client.WaitAssertion(() => ClickEach(new[] { WGFactStatement.LeftOut, WGFactStatement.OnFile }.Select(WGFileNames.Statement).ToArray()));
        await client.WaitPost(() => tab.Open(WGFilePage.Preview));
        await Reopen();
        await client.WaitAssertion(() =>
        {
            ClickEach(Loc.GetString("wg-file-viewer-officer"), Loc.GetString("wg-file-viewer-stranger"));
            creator.ResetToDefault();
        });
        await pair.CleanReturnAsync();

        void ClickEach(params string[] texts)
        {
            foreach (var text in texts)
            {
                var button = Children(tab).OfType<Button>().First(shown => shown.VisibleInTree && shown.Text == text);
                WGButtonTestInput.Click(button);
                Assert.That(button.Parent!.Children.OfType<Button>().Where(other => other.Pressed), Is.EqualTo(new[] { button }), $"{text} isn't the only one lit.");
            }
        }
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
