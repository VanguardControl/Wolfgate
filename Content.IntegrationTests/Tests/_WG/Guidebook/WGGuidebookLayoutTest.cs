#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Guidebook;
using Content.Client._WG.Guidebook.Layout;
using Content.Client._WG.Guidebook.UI;
using Content.Client._WG.LoreBook;
using Content.Client.UserInterface.Controls.FancyTree;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Guidebook;

/// <summary>The guide layout names real entries once each, and the shaped tree lists every page once.</summary>
[TestFixture]
public sealed class WGGuidebookLayoutTest
{
    private static readonly ProtoId<WGGuideLayoutPrototype> DefaultLayout = "WGGuideLayoutDefault";

    // Placed under Reference by the layout, but added by the glossary and guide-writing work; a branch without them
    // must still pass, and the layout skips an ID with no entry.
    private static readonly HashSet<string> NotYetAdded = new() { "WGGlossary", "WGGuideWriting" };

    [Test]
    public async Task LayoutNamesEntriesOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var prototypes = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                var placed = new HashSet<string>();
                foreach (var layout in prototypes.EnumeratePrototypes<WGGuideLayoutPrototype>())
                {
                    var ids = layout.Roots
                        .Concat(layout.Place.Keys)
                        .Concat(layout.Place.Values.SelectMany(c => c))
                        .Concat(layout.Hide)
                        .Concat(layout.Icons.Keys);
                    foreach (var id in ids.Where(id => !NotYetAdded.Contains(id)))
                    {
                        Assert.That(prototypes.HasIndex<GuideEntryPrototype>(id), $"{layout.ID} names {id}, which is no guide entry.");
                    }

                    foreach (var id in layout.Roots.Concat(layout.Place.Values.SelectMany(c => c)))
                    {
                        Assert.That(placed.Add(id), $"{id} is placed twice, or both placed and a root.");
                    }

                    foreach (var id in layout.Hide)
                    {
                        Assert.That(placed, Does.Not.Contain(id), $"{id} is both hidden and placed.");
                    }
                }

                Assert.That(prototypes.HasIndex<WGGuideLayoutPrototype>(DefaultLayout), $"{DefaultLayout} is missing.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShapedTreeListsEachPageOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var lore = client.System<WGLoreBookSystem>();
        var layouts = client.System<WGGuideLayoutSystem>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();

        await client.WaitAssertion(() =>
        {
            var entries = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
                .Where(e => !lore.IsLore(e.ID))
                .ToDictionary(e => new ProtoId<GuideEntryPrototype>(e.ID), e => (GuideEntry) e);
            var hidden = layouts.Layouts().SelectMany(l => l.Hide).ToHashSet();

            var fancy = new FancyTree();
            var tree = new WGGuidebookTree(fancy);
            tree.AddShaper(shape => layouts.Apply(shape, true));
            var visible = layouts.WithRules(tree.StockVisible);
            tree.Visibility = visible;
            tree.Build(entries);

            var rows = fancy.Items.Select(i => ((GuideEntry) i.Metadata!).Id).ToList();
            var expected = entries.Values.Where(e => visible(e) && !hidden.Contains(e.Id)).Select(e => e.Id).ToList();
            var roots = prototypes.Index<WGGuideLayoutPrototype>(DefaultLayout).Roots
                .Where(id => entries.ContainsKey(new ProtoId<GuideEntryPrototype>(id)))
                .ToList();

            Assert.Multiple(() =>
            {
                Assert.That(rows, Is.Unique, "an entry has two rows.");
                Assert.That(rows, Is.EquivalentTo(expected), "a page has no row, or a hidden page has one.");
                Assert.That(tree.Shape!.Roots.Select(r => r.Id), Is.EqualTo(roots), "the top level isn't the layout's roots.");
                Assert.That(rows, Does.Contain("MonolithRuleCoreOneCommonSense"), "single rules have no rows.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NamesAndSectionPagesResolve()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitIdleAsync();
        var lore = client.System<WGLoreBookSystem>();
        var pages = client.System<WGGuidebookPages>();
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var loc = client.ResolveDependency<ILocalizationManager>();

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                // A name with no spaces and a hyphen is a Fluent key; plain English names stay as written.
                foreach (var entry in prototypes.EnumeratePrototypes<GuideEntryPrototype>().Where(e => !lore.IsLore(e.ID)))
                {
                    if (entry.Name.Contains(' ') || !entry.Name.Contains('-'))
                        continue;

                    Assert.That(loc.HasString(entry.Name), $"{entry.ID} is named {entry.Name}, which no locale file defines.");
                }

                foreach (var entry in prototypes.EnumeratePrototypes<GuideEntryPrototype>().Where(e => e.ID.StartsWith("WGGuideSection")))
                {
                    var page = pages.Get(entry);
                    Assert.That(page.Missing, Is.False, $"{entry.ID} has no page at {entry.Text}.");
                    Assert.That(entry.Icon, Is.Not.Null, $"{entry.ID} has no icon.");
                    foreach (var target in page.LinkTargets)
                    {
                        Assert.That(prototypes.HasIndex<GuideEntryPrototype>(target), $"{entry.ID} links to {target}, which is no guide entry.");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
