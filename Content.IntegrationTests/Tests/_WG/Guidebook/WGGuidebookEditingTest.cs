#nullable enable
using System.Linq;
using System.Text;
using Content.Client._WG.Guidebook;
using Content.Client._WG.Guidebook.Editing;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Guidebook;
using Content.Server._WG.Guidebook.Editing;
using Content.Server._WG.UploadCache;
using Content.Server.Database;
using Content.Shared._WG.Guidebook.Editing;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>
/// Suggested page edits: who may send one, what a valid one is, the hash both sides share, when an edit goes stale, the
/// review diff, and a suggestion going live, being replaced and being rejected.
/// </summary>
[TestFixture]
public sealed class WGGuidebookEditingTest
{
    private const string Page = "WGGuideWriting";

    [Test]
    public void EligibilityFollowsPlaytimeAndLimit()
    {
        var hours = TimeSpan.FromHours(20);
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideEditRules.Eligibility(false, true, hours, 600, 0, 5), Is.EqualTo(WGGuideEditBlock.Disabled));
            Assert.That(WGGuideEditRules.Eligibility(true, false, null, 600, 0, 5), Is.EqualTo(WGGuideEditBlock.Loading));
            Assert.That(WGGuideEditRules.Eligibility(true, false, TimeSpan.FromMinutes(599), 600, 0, 5), Is.EqualTo(WGGuideEditBlock.Playtime));
            Assert.That(WGGuideEditRules.Eligibility(true, false, TimeSpan.FromMinutes(600), 600, 4, 5), Is.EqualTo(WGGuideEditBlock.None));
            Assert.That(WGGuideEditRules.Eligibility(true, false, hours, 600, 5, 5), Is.EqualTo(WGGuideEditBlock.DailyLimit));
            Assert.That(WGGuideEditRules.Eligibility(true, true, TimeSpan.Zero, 600, 50, 5), Is.EqualTo(WGGuideEditBlock.None),
                "Reviewers skip the floor and the limit.");
            Assert.That(WGGuideEditRules.MinutesLeft(TimeSpan.FromMinutes(599.5), 600), Is.EqualTo(1));
            Assert.That(WGGuideEditRules.MinutesLeft(hours, 600), Is.Zero);
        });
    }

    [Test]
    public void ValidationChecksTextAndSummary()
    {
        const string original = "<Document>\n# Page\nText.\n</Document>\n";
        const string edited = "<Document>\n# Page\nBetter text.\n</Document>\n";
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideEditRules.Validate(edited, original, "Clearer wording"), Is.Null);
            Assert.That(WGGuideEditRules.Validate(original.Replace("\n", "\r\n"), original, "x"),
                Is.EqualTo("wg-guidebook-edit-error-unchanged"), "Line endings alone are no change.");
            Assert.That(WGGuideEditRules.Validate(edited, original, "  "), Is.EqualTo("wg-guidebook-edit-error-no-summary"));
            Assert.That(WGGuideEditRules.Validate(edited, original, new string('a', WGGuideEditRules.MaxSummary + 1)),
                Is.EqualTo("wg-guidebook-edit-error-summary-long"));
            Assert.That(WGGuideEditRules.Validate(" \n", original, "x"), Is.EqualTo("wg-guidebook-edit-error-empty"));
            Assert.That(WGGuideEditRules.Validate(new string('é', WGGuideEditRules.MaxTextBytes / 2 + 1), original, "x"),
                Is.EqualTo("wg-guidebook-edit-error-too-long"), "The cap counts UTF-8 bytes.");
        });
    }

    [Test]
    public void HashMatchesTheClient()
    {
        var samples = new[]
        {
            string.Empty,
            "<Document>\n# Writing guide pages\n</Document>\n",
            "Plain [bold]text[/bold] with ünïcode and a surrogate 🛰.",
        };

        foreach (var sample in samples)
        {
            Assert.That(WGGuideTextHash.Hash(sample), Is.EqualTo(WGGuidePageText.Hash(sample)), $"Hash of {sample}");
        }

        const string lf = "<Document>\nA\nB\n</Document>\n";
        var crlf = lf.Replace("\n", "\r\n");
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideTextHash.ContentHash(crlf), Is.EqualTo(WGGuideTextHash.ContentHash(lf)));
            Assert.That(WGGuideTextHash.ContentHash("\uFEFF" + lf), Is.EqualTo(WGGuideTextHash.ContentHash(lf)));
            Assert.That(WGGuideTextHash.ContentHash(lf), Is.EqualTo(WGGuidePageText.Hash(lf).ToString("x16")),
                "LF text hashes as the client hashes an uploaded page.");
            Assert.That(WGGuideTextHash.IsHash(WGGuideTextHash.ContentHash(lf)));
            Assert.That(WGGuideTextHash.IsHash("not a hash"), Is.False);
        });
    }

    [Test]
    public void StaleDecision()
    {
        const string base1 = "000000000000000a";
        const string base2 = "000000000000000b";
        const string text = "000000000000000c";
        Assert.Multiple(() =>
        {
            Assert.That(WGGuideEditRules.CheckLive("approved", base1, text, null), Is.EqualTo(WGGuideRevisionCheck.Keep),
                "Nothing is decided without the shipped page.");
            Assert.That(WGGuideEditRules.CheckLive("approved", base1, text, base1), Is.EqualTo(WGGuideRevisionCheck.Keep));
            Assert.That(WGGuideEditRules.CheckLive("approved", base1, text, base2), Is.EqualTo(WGGuideRevisionCheck.Stale));
            Assert.That(WGGuideEditRules.CheckLive("merged", base1, text, base2), Is.EqualTo(WGGuideRevisionCheck.Retire));
            Assert.That(WGGuideEditRules.CheckLive("merged", base1, text, text), Is.EqualTo(WGGuideRevisionCheck.Retire));
            Assert.That(WGGuideEditRules.CheckLive("approved", base1, text, text), Is.EqualTo(WGGuideRevisionCheck.Retire));
            Assert.That(WGGuideEditRules.PendingIsStale(base1, base1), Is.False);
            Assert.That(WGGuideEditRules.PendingIsStale(base1, base2));
            Assert.That(WGGuideEditRules.PendingIsStale(base1, null), Is.False);
        });
    }

    [Test]
    public void LineDiffMarksChanges()
    {
        var diff = WGGuideLineDiff.Diff("a\nb\nc\nd", "a\nc\nx\nd");
        Assert.That(diff, Is.EqualTo(new[]
        {
            new WGGuideDiffLine(WGGuideDiffKind.Same, "a"),
            new WGGuideDiffLine(WGGuideDiffKind.Removed, "b"),
            new WGGuideDiffLine(WGGuideDiffKind.Same, "c"),
            new WGGuideDiffLine(WGGuideDiffKind.Added, "x"),
            new WGGuideDiffLine(WGGuideDiffKind.Same, "d"),
        }));

        Assert.Multiple(() =>
        {
            Assert.That(WGGuideLineDiff.Diff("a\r\nb", "a\nb").All(l => l.Kind == WGGuideDiffKind.Same));
            Assert.That(WGGuideLineDiff.Diff(string.Empty, "a\nb").Select(l => l.Kind),
                Is.EqualTo(new[] { WGGuideDiffKind.Added, WGGuideDiffKind.Added }));
        });
    }

    [Test]
    public void LinkSuggestionsSkipMarkup()
    {
        const string text =
            "<Document>\n# Glossary heading\n" +
            "<GuideEntityEmbed Entity=\"X\" Caption=\"Glossary\"/>\n" +
            "See the [textlink=\"Shipyard\" link=\"Shipyard\"] and the glossary for words.\n" +
            "</Document>\n";
        var pages = new[] { ("WGGlossary", "Glossary"), ("Shipyard", "Shipyard"), ("Self", "Words") };

        var found = WGGuideEditorMarkup.LinkSuggestions(text, pages, "Self", new[] { "Shipyard" });
        Assert.That(found, Has.Count.EqualTo(1));
        Assert.That(text.Substring(found[0].Start, found[0].Length), Is.EqualTo("glossary"),
            "Only the plain-text use is offered, not the heading or the caption.");

        var linked = WGGuideEditorMarkup.AcceptSuggestion(text, found[0]);
        Assert.That(linked, Does.Contain("the [textlink=\"glossary\" link=\"WGGlossary\"] for words"));
    }

    [Test]
    public async Task SuggestionGoesLiveIsReplacedAndRejected()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var edits = server.System<WGGuideEditSystem>();
        var uploads = server.System<WGUploadCacheSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var res = server.ResolveDependency<IResourceManager>();
        var author = Guid.NewGuid();
        var reviewer = Guid.NewGuid();
        var upload = new ResPath("/Uploaded/guidebook/" + Page + ".xml");

        await Await(pair, () => edits.Ready);
        Assert.That(edits.CanReadShipped, "A dev server reads Resources/ServerInfo.");
        Assert.That(edits.IsLocked(Page), Is.False);

        var first = "<Document>\n# Writing guide pages\nFirst suggestion.\n</Document>\n";
        var second = "<Document>\n# Writing guide pages\nSecond suggestion.\n</Document>\n";

        var (a, error) = await Await(pair, () => edits.StoreSuggestionAsync(author, "Tess", Page, first.Replace("\n", "\r\n"), "First", null));
        Assert.That(error, Is.Null);
        var stored = await db.GetGuidebookRevisionAsync(a);
        Assert.Multiple(() =>
        {
            Assert.That(stored!.Status, Is.EqualTo(WGGuideRevisionStatus.Pending));
            Assert.That(stored.Text, Is.EqualTo(first), "Stored with LF line endings.");
            Assert.That(stored.BaseHash, Is.EqualTo(edits.ShippedHash(Page)));
        });

        var (_, again) = await Await(pair, () => edits.StoreSuggestionAsync(author, "Tess", Page, first, "Again", null));
        Assert.That(again, Is.Null, "A second suggestion from the same text is still a suggestion.");

        var approved = await Await(pair, () => edits.DecideAsync(a, true, reviewer, "Mod", "Thanks"));
        Assert.That(approved.Outcome, Is.EqualTo(WGGuideDecideOutcome.Done));
        Assert.Multiple(async () =>
        {
            Assert.That((await db.GetGuidebookLiveRevisionsAsync()).Where(r => r.Page == Page).Select(r => r.Id), Is.EqualTo(new[] { a }));
            Assert.That(edits.LiveRevision(Page), Is.EqualTo(a));
            Assert.That(uploads.Files, Does.Contain(WGGuideEditSystem.UploadPath(Page)));
            Assert.That(Read(res, upload), Is.EqualTo(first));
        });

        var (b, _) = await Await(pair, () => edits.StoreSuggestionAsync(Guid.NewGuid(), "Rook", Page, second, "Second", null));
        Assert.That((await Await(pair, () => edits.DecideAsync(b, true, reviewer, "Mod", null))).Outcome, Is.EqualTo(WGGuideDecideOutcome.Done));
        Assert.Multiple(async () =>
        {
            Assert.That((await db.GetGuidebookLiveRevisionsAsync()).Where(r => r.Page == Page).Select(r => r.Id), Is.EqualTo(new[] { b }));
            Assert.That((await db.GetGuidebookRevisionAsync(a))!.Status, Is.EqualTo(WGGuideRevisionStatus.Superseded));
            Assert.That(Read(res, upload), Is.EqualTo(second));
        });

        var contributors = await Await(pair, () => edits.ContributorsAsync(Page));
        Assert.That(contributors.Select(c => c.Name), Is.SupersetOf(new[] { "Tess", "Rook" }), "A superseded edit still credits its writer.");

        Assert.That((await Await(pair, () => edits.DecideAsync(a, true, reviewer, "Mod", null))).Outcome,
            Is.EqualTo(WGGuideDecideOutcome.WrongStatus));

        var rejected = await Await(pair, () => edits.DecideAsync(b, false, reviewer, "Mod", "Reverted"));
        Assert.That(rejected.Outcome, Is.EqualTo(WGGuideDecideOutcome.Done));
        Assert.Multiple(async () =>
        {
            Assert.That((await db.GetGuidebookLiveRevisionsAsync()).Where(r => r.Page == Page), Is.Empty);
            Assert.That(edits.LiveRevision(Page), Is.Null);
            Assert.That(uploads.Files, Does.Not.Contain(WGGuideEditSystem.UploadPath(Page)));
            Assert.That(res.ContentFileExists(upload), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static string Read(IResourceManager res, ResPath path)
    {
        using var stream = res.ContentFileRead(path);
        using var reader = new System.IO.StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static async Task Await(TestPair pair, Func<Task> start)
    {
        await Await(pair, async () =>
        {
            await start();
            return true;
        });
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
