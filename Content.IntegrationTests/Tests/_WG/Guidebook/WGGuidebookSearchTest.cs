#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Guidebook;
using Content.Client._WG.Guidebook.Search;
using Content.Client._WG.LoreBook;
using Content.Shared.Guidebook;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>Heading slugs match the web guide, search finds pages by their text and items, and anchored links resolve.</summary>
[TestFixture]
public sealed class WGGuidebookSearchTest
{
    // A Wolfgate page, a phrase from its text and an entity it embeds.
    private const string PhrasePage = "WGBlackGoo";
    private const string Phrase = "wild hive cores harden";
    private const string EmbeddedEntity = "WGXenoRoyalJellyJar";

    [Test]
    public void SlugsFollowTheWebRule()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGGuidePageText.Slug("[color=red]Fire![/color] Safety"), Is.EqualTo("fire-safety"));
            Assert.That(WGGuidePageText.Slug("Café Über"), Is.EqualTo("caf-ber"));
            Assert.That(WGGuidePageText.Slug("  --Core Rules--  "), Is.EqualTo("core-rules"));
            Assert.That(WGGuidePageText.Slug("!!!"), Is.EqualTo("section"));
            Assert.That(WGGuidePageText.Slug(""), Is.EqualTo("section"));

            var headings = WGGuidePageText.Headings("# Tools\n## tools\n## TOOLS\n### Tools 2\n");
            Assert.That(headings.Select(h => h.Slug), Is.EqualTo(new[] { "tools", "tools-2", "tools-3", "tools-2-2" }));
        });
    }

    [Test]
    public void SnippetEscapesAndMarks()
    {
        var entry = new GuideEntry { Id = "Sample", Name = "Sample", Text = new ResPath("/Sample.xml") };
        var page = new WGGuidePage("Sample", "<Document>\n# Fire\nKeep a \\[spare\\] extinguisher near the fire.\n</Document>", new ResPath("/Sample.xml"));
        var doc = new WGGuideSearchDoc(entry, page, "Sample", new List<string>(), new List<string>());

        var at = doc.BodyLower.IndexOf("extinguisher", StringComparison.Ordinal);
        var snippet = WGGuideSearchIndex.Snippet(doc, at, WGGuideSearchIndex.Words("Extinguisher"));

        Assert.Multiple(() =>
        {
            Assert.That(snippet, Does.Contain("\\[spare]"));
            Assert.That(snippet, Does.Contain("[bold]extinguisher[/bold]"));
            Assert.That(FormattedMessage.TryFromMarkup(snippet, out _), Is.True, snippet);
            Assert.That(doc.HeadingBefore(at), Is.EqualTo(0));
        });
    }

    [Test]
    public void BodyMatchSitsUnderItsOwnHeading()
    {
        // "Tools" is in the first paragraph too; the second heading still starts where its own line does.
        var entry = new GuideEntry { Id = "Sample", Name = "Sample", Text = new ResPath("/Sample.xml") };
        var page = new WGGuidePage(
            "Sample",
            "<Document>\n# Overview\n\nTools are available. Quartz belongs here.\n\n## Tools\n\nUse a wrench.\n</Document>",
            new ResPath("/Sample.xml"));
        var doc = new WGGuideSearchDoc(entry, page, "Sample", new List<string>(), new List<string>());

        Assert.Multiple(() =>
        {
            Assert.That(doc.HeadingBefore(doc.BodyLower.IndexOf("quartz", StringComparison.Ordinal)), Is.EqualTo(0));
            Assert.That(doc.HeadingBefore(doc.BodyLower.IndexOf("wrench", StringComparison.Ordinal)), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task SearchFindsPages()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var lore = client.System<WGLoreBookSystem>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            var entries = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
                .Where(e => !lore.IsLore(e.ID))
                .Cast<GuideEntry>()
                .ToList();

            var index = new WGGuideSearchIndex();
            Assert.DoesNotThrow(() => index.Build(entries));
            Assert.That(index.Docs, Has.Count.EqualTo(entries.Count));

            var doc = index.Docs.Single(d => d.Id.Id == PhrasePage);
            Assert.That(doc.BodyLower, Does.Contain(Phrase), $"{PhrasePage} no longer says \"{Phrase}\"; pick another phrase.");

            var byPhrase = index.Search(Phrase).Select(r => r.Doc.Id.Id).ToList();
            Assert.That(byPhrase.Take(5), Does.Contain(PhrasePage), $"Results for \"{Phrase}\": {string.Join(", ", byPhrase.Take(10))}");

            Assert.That(doc.Page.EmbeddedEntities, Does.Contain(EmbeddedEntity));
            var name = prototypes.Index<EntityPrototype>(EmbeddedEntity).Name;
            var byItem = index.Search(name);
            Assert.That(byItem.Select(r => r.Doc.Id.Id), Does.Contain(PhrasePage), $"Searching \"{name}\" missed {PhrasePage}.");

            var top = index.Search(Loc.GetString(doc.Entry.Name)).FirstOrDefault();
            Assert.That(top?.Field, Is.EqualTo(WGGuideSearchField.Title));

            Assert.That(index.Search("zzqxv nothingmatchesthis"), Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnchoredLinksResolve()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var lore = client.System<WGLoreBookSystem>();
        var pages = client.System<WGGuidebookPages>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var entry in prototypes.EnumeratePrototypes<GuideEntryPrototype>().Where(e => !lore.IsLore(e.ID)))
                {
                    foreach (var link in pages.Get(entry).Links)
                    {
                        if (link.Lore)
                            continue;

                        var mark = link.Target.IndexOf('#');
                        if (mark < 0)
                            continue;

                        var id = mark == 0 ? entry.ID : link.Target.Substring(0, mark);
                        var anchor = link.Target.Substring(mark + 1);
                        Assert.That(pages.TryGet(id, out var target), $"{entry.ID} links to {link.Target}, but there is no entry {id}.");
                        if (target == null)
                            continue;

                        Assert.That(target.Headings.Select(h => h.Slug), Does.Contain(anchor),
                            $"{entry.ID} links to {link.Target}, but {id} has no heading with that slug.");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
