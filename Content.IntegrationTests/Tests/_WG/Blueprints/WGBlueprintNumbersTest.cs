#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Content.Server._WG.Blueprints;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.Encounters;
using Content.Shared.Guidebook;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Research.Prototypes;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Blueprints;

/// <summary>The patterns' tiers and recipes, what a hunt sells for, and that the guidebook tells the same numbers as the game.</summary>
[TestFixture]
public sealed class WGBlueprintNumbersTest
{
    [Test]
    public async Task EveryTechnologyIsHuntedAndNoneIsEasierThanWhatItStandsBehind()
    {
        await using var pair = await PoolManager.GetServerClient();
        var proto = pair.Server.ResolveDependency<IPrototypeManager>();
        await pair.Server.WaitAssertion(() =>
        {
            var tiers = proto.EnumeratePrototypes<WGBlueprintPatternPrototype>().Where(p => p.Technology != null)
                .ToDictionary(p => p.Technology!.Value.Id, p => p.Tier);
            var missing = proto.EnumeratePrototypes<TechnologyPrototype>()
                .Where(t => t.Tier > 1 && !t.Hidden && !tiers.ContainsKey(t.ID)).Select(t => t.ID).ToList();
            Assert.That(missing, Is.Empty, "Technologies without a pattern; rerun Tools/_WG/Blueprints/gen_techweb_patterns.py.");

            Assert.Multiple(() =>
            {
                foreach (var (tech, tier) in tiers)
                {
                    foreach (var need in proto.Index<TechnologyPrototype>(tech).TechnologyPrerequisites)
                    {
                        Assert.That(tiers.GetValueOrDefault(need.Id, 1), Is.LessThanOrEqualTo(tier), $"{tech} stands behind {need}, which is a harder hunt.");
                    }
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Every relic recipe is on the protolathe's pack and in one pattern, and no other lathe prints its item.</summary>
    /// <summary>The tree draws a technology by an entity, and shows a stand-in for one without.</summary>
    [Test]
    public async Task EveryTechnologyHasAnIconTheTreeCanDraw()
    {
        await using var pair = await PoolManager.GetServerClient();
        var proto = pair.Server.ResolveDependency<IPrototypeManager>();
        await pair.Server.WaitAssertion(() =>
            Assert.That(proto.EnumeratePrototypes<TechnologyPrototype>().Where(t => !t.Hidden && t.EntityIcon == null).Select(t => t.ID), Is.Empty,
                "Technologies without an entityIcon."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RelicsArePrintedNowhereElse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var proto = pair.Server.ResolveDependency<IPrototypeManager>();
        await pair.Server.WaitAssertion(() =>
        {
            var relics = proto.EnumeratePrototypes<WGBlueprintPatternPrototype>().SelectMany(p => p.Recipes).Select(r => r.Id).ToList();
            Assert.That(relics, Is.Unique);
            Assert.That(proto.Index<LatheRecipePackPrototype>("WGBlueprintPatterns").Recipes.Select(r => r.Id), Is.EquivalentTo(relics));

            var results = relics.Select(id => proto.Index<LatheRecipePrototype>(id).Result!.Value.Id).ToHashSet();
            var packed = proto.EnumeratePrototypes<LatheRecipePackPrototype>().SelectMany(pack => pack.Recipes).Select(r => r.Id).ToHashSet();
            var elsewhere = proto.EnumeratePrototypes<LatheRecipePrototype>()
                .Where(r => !relics.Contains(r.ID) && packed.Contains(r.ID) && r.Result is { } result && results.Contains(result.Id))
                .Select(r => r.ID).ToList();
            Assert.That(elsewhere, Is.Empty, "A relic can be printed without its pattern.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Selling a full request's Constructs or shards brings in well under half of its fee.</summary>
    [Test]
    public void AHuntCantPayForItselfBySelling()
    {
        foreach (var fee in new[] { WGBlueprintCVars.FeeRecovered.DefaultValue, WGBlueprintCVars.FeeLost.DefaultValue, WGBlueprintCVars.FeeForgotten.DefaultValue })
        {
            Assert.That(WGBlueprintRules.ConstructPrice(fee) * WGBlueprintRules.MaxPatterns, Is.LessThan(fee / 2));
            Assert.That(WGBlueprintRules.ShardPrice(fee), Is.LessThan(WGBlueprintRules.ConstructPrice(fee)));
        }

        Assert.That(WGBlueprintRules.PointsLimit(1, 5000, 0.5f), Is.EqualTo(5000));
        Assert.That(WGBlueprintRules.PointsLimit(3, 40000, 0.5f), Is.EqualTo(20000));
        Assert.That(WGBlueprintRules.DecodeScale(0), Is.EqualTo(1f));
        Assert.That(WGBlueprintRules.DecodeScale(20), Is.EqualTo(0.4f));
        Assert.That(WGBlueprintSystem.ByTier(new[] { 1, 2 }, 3), Is.EqualTo(2));
        Assert.That(WGBlueprintSystem.ByTier(new int[0], 2), Is.Zero);
    }

    [Test]
    public async Task TheGuidebookTellsTheSameNumbers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var proto = pair.Server.ResolveDependency<IPrototypeManager>();
        var resources = pair.Server.ResolveDependency<IResourceManager>();
        await pair.Server.WaitAssertion(() =>
        {
            string Page(string path)
            {
                using var reader = new StreamReader(resources.ContentFileRead(new ResPath(path)));
                return reader.ReadToEnd();
            }

            var hunting = Page("/ServerInfo/_WG/Blueprints/PatternHunting.md");
            var fees = new[] { WGBlueprintCVars.FeeRecovered.DefaultValue, WGBlueprintCVars.FeeLost.DefaultValue, WGBlueprintCVars.FeeForgotten.DefaultValue };
            var locator = new WGBlueprintLocatorComponent();
            var facts = new List<string>
            {
                $"**{WGBlueprintRules.MaxPatterns} patterns**",
                $"**{WGBlueprintCVars.ArriveMinutes.DefaultValue:0} minutes** to arrive",
                $"**{WGBlueprintCVars.SearchMinutes.DefaultValue:0} minutes**",
                $"**{WGBlueprintCVars.ReturnMinutes.DefaultValue:0} more minutes**",
                $"After **{WGBlueprintCVars.SignalMinutes.DefaultValue:0} minutes**",
                $"waits {WGBlueprintCVars.WaitMinutes.DefaultValue:0} minutes",
                $"in the last {WGBlueprintSystem.SalvageRecovery.TotalMinutes:0} minutes",
                $"up to {WGBlueprintCVars.ArtifactShards.DefaultValue} times",
                $"**{WGBlueprintRules.RuledOutPerArray} squares**",
                $"up to {WGBlueprintRules.MaxRuledOut}",
                $"map of {WGBlueprintRules.SearchSide * WGBlueprintRules.SearchSide} squares",
            };
            facts.AddRange(fees.Select(fee => $">{fee.ToString("N0", CultureInfo.InvariantCulture)}<"));
            facts.AddRange(fees.Select(fee => $">{WGBlueprintRules.ConstructPrice(fee).ToString("N0", CultureInfo.InvariantCulture)}<"));
            facts.AddRange(locator.DecodeTimes.Select(time => $">{time:0} seconds<"));
            foreach (var (id, format) in new[] { ("Recovered", "{0} to {1} km out"), ("Lost", "{0} to {1} km out"), ("Forgotten", "past {0} km") })
            {
                var derelict = proto.Index<WGEncounterPrototype>($"WGEncounterPatternDerelict{id}");
                facts.Add(string.Format(format, derelict.MinDistance / 1000, derelict.MaxDistance / 1000));
            }

            Assert.Multiple(() =>
            {
                foreach (var fact in facts)
                {
                    Assert.That(hunting, Does.Contain(fact), "PatternHunting.md does not match the game.");
                }
            });

            // Every hunted technology is on the Technologies page, under one of its disciplines.
            var technologies = Page("/ServerInfo/_WG/Blueprints/Technologies.md");
            var lost = proto.EnumeratePrototypes<WGBlueprintPatternPrototype>().Where(p => p.Technology != null)
                .Where(p => !proto.Index(p.Technology!.Value).GetAllDisciplines().Any(d => technologies.Contains($"Discipline=\"{d.Id}\"")))
                .Select(p => p.ID).ToList();
            Assert.That(lost, Is.Empty, "Technologies the guidebook does not show.");
        });
        await pair.CleanReturnAsync();
    }
}
