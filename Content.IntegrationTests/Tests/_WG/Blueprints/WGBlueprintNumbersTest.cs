#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Content.Server._WG.Blueprints;
using Content.Server.Construction.Components;
using Content.Server.Research.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Construction.Components;
using Content.Shared.Guidebook;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.VendingMachines;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Blueprints;

/// <summary>The patterns' tiers and recipes, what a hunt sells for, and that the guidebook tells the same numbers as the game.</summary>
[TestFixture]
public sealed class WGBlueprintNumbersTest
{
    /// <summary>
    /// Every technology above tier 1 is either for sale or hunted, but for data farming. Nothing for sale stands behind
    /// something hunted, and no hunt is easier than one it stands behind.
    /// </summary>
    [Test]
    public async Task EveryTechnologyIsOnOneList()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();
        await server.WaitAssertion(() =>
        {
            var research = server.System<ResearchSystem>();
            // The pool's rounds have no worlds, so hunts are off.
            server.CfgMan.SetCVar(WGBlueprintCVars.SpaceOnly, true);
            Assert.That(research.WGHunting, Is.True);

            var patterns = proto.EnumeratePrototypes<WGBlueprintPatternPrototype>().Where(p => p.Technology != null).ToList();
            Assert.That(patterns.Select(p => p.Technology!.Value.Id), Is.Unique, "Two patterns recover one technology.");
            var hunted = patterns.ToDictionary(p => p.Technology!.Value.Id, p => p.Tier);
            var special = proto.EnumeratePrototypes<TechnologyPrototype>().Where(t => t.Tier > 1 && !t.Hidden).ToList();
            var forSale = special.Where(research.WGIsForSale).Select(t => t.ID).ToHashSet();

            Assert.Multiple(() =>
            {
                Assert.That(special.Where(t => !forSale.Contains(t.ID) && !hunted.ContainsKey(t.ID)).Select(t => t.ID), Is.EqualTo(new[] { "DataFarmingTechnology" }),
                    "Technologies on neither list; rerun Tools/_WG/Blueprints/gen_techweb_patterns.py.");
                Assert.That(forSale.Where(hunted.ContainsKey), Is.Empty, "Technologies that are both for sale and hunted.");
                Assert.That(hunted.Values, Has.All.InRange(2, 3), "A Recovered hunt finds relics only.");
                Assert.That(special.Where(t => t.Tier == 2 && hunted.ContainsKey(t.ID)).Select(t => t.ID), Is.Empty, "Tier 2 is for sale; rerun the generator.");
                foreach (var tech in special)
                {
                    foreach (var need in tech.TechnologyPrerequisites)
                    {
                        if (forSale.Contains(tech.ID))
                            Assert.That(hunted.ContainsKey(need.Id) || need.Id == "DataFarmingTechnology", Is.False, $"{tech.ID} is for sale, but stands behind {need}, which isn't.");
                        else
                            Assert.That(hunted.GetValueOrDefault(need.Id, 1), Is.LessThanOrEqualTo(hunted.GetValueOrDefault(tech.ID, 1)), $"{tech.ID} stands behind {need}, which is a harder hunt.");
                    }
                }
            });
            server.CfgMan.SetCVar(WGBlueprintCVars.SpaceOnly, WGBlueprintCVars.SpaceOnly.DefaultValue);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What a vendor sells without limit, as itself or as a flatpack of its machine, is never hunted for.</summary>
    [Test]
    public async Task NothingHuntedIsInAVendor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var proto = pair.Server.ResolveDependency<IPrototypeManager>();
        var factory = pair.Server.ResolveDependency<IComponentFactory>();
        await pair.Server.WaitAssertion(() =>
        {
            var sold = new HashSet<string>();
            foreach (var inventory in proto.EnumeratePrototypes<VendingMachineInventoryPrototype>())
            {
                foreach (var (item, amount) in inventory.StartingInventory)
                {
                    if (amount < 1000000 || !proto.TryIndex<EntityPrototype>(item, out var entity))
                        continue;

                    sold.Add(item);
                    // The board of the machine or computer in a flatpack is what a technology would unlock.
                    if (!entity.TryGetComponent<FlatpackComponent>(out var flatpack, factory) || flatpack.Entity is not { } machine
                        || !proto.TryIndex(machine, out var packed))
                        continue;

                    if (packed.TryGetComponent<MachineComponent>(out var parts, factory) && parts.Board is { } board)
                        sold.Add(board.Id);
                    if (packed.TryGetComponent<ComputerComponent>(out var computer, factory) && computer.BoardPrototype is { } computerBoard)
                        sold.Add(computerBoard);
                }
            }

            bool Sells(ProtoId<TechnologyPrototype> tech)
            {
                return proto.Index(tech).RecipeUnlocks.Any(recipe => proto.Index(recipe).Result is { } result && sold.Contains(result.Id));
            }

            Assert.That(Sells("MaterialSilo"), Is.True, "Test setup: the vendor's material silo was not found.");
            Assert.That(proto.EnumeratePrototypes<WGBlueprintPatternPrototype>().Where(p => p.Technology is { } tech && Sells(tech)).Select(p => p.ID), Is.Empty,
                "Hunted technologies a vendor sells without limit; add them to BOUGHT in the generator.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What a price comes to: the larger of the round's and the other buyers' cuts, the crew's on top, and never under a quarter.</summary>
    [TestCase(0f, 0, 12, 20000)]
    [TestCase(60f, 0, 12, 20000)]
    [TestCase(90f, 0, 12, 16000)]
    [TestCase(120f, 0, 12, 12000)]
    [TestCase(150f, 0, 12, 8000)]
    [TestCase(500f, 0, 12, 8000)]
    [TestCase(0f, 1, 12, 16000)]
    [TestCase(0f, 2, 12, 12000)]
    [TestCase(0f, 3, 12, 8000)]
    [TestCase(0f, 4, 12, 8000)]
    [TestCase(90f, 2, 12, 12000)]
    [TestCase(120f, 1, 12, 12000)]
    [TestCase(0f, 0, 0, 10000)]
    [TestCase(0f, 0, 4, 10000)]
    [TestCase(0f, 0, 8, 15000)]
    [TestCase(0f, 0, 40, 20000)]
    [TestCase(90f, 0, 4, 8000)]
    [TestCase(150f, 3, 4, 5000)]
    public void APriceFalls(float minutes, int buyers, int crew, int price)
    {
        var round = WGBlueprintRules.RoundShare(minutes, WGBlueprintCVars.PriceDropStart.DefaultValue, WGBlueprintCVars.PriceDropEnd.DefaultValue, WGBlueprintCVars.PriceRoundLowest.DefaultValue);
        var others = WGBlueprintRules.BuyersShare(buyers, WGBlueprintCVars.PriceBuyerCut.DefaultValue, WGBlueprintCVars.PriceBuyersLowest.DefaultValue);
        var members = WGBlueprintRules.CrewShare(crew, WGBlueprintCVars.CrewSmall.DefaultValue, WGBlueprintCVars.CrewFull.DefaultValue, WGBlueprintCVars.CrewLowest.DefaultValue);
        Assert.That(WGBlueprintRules.Price(20000, round, others, members, WGBlueprintCVars.PriceLowest.DefaultValue), Is.EqualTo(price));
    }

    [Test]
    public void AReducedPriceIsRounded()
    {
        Assert.That(WGBlueprintRules.Reduced(12345, 1f), Is.EqualTo(12345), "A full price was changed.");
        Assert.That(WGBlueprintRules.Reduced(17500, 0.75f), Is.EqualTo(13100));
        Assert.That(WGBlueprintRules.Reduced(120, 0.9f), Is.EqualTo(100));
        Assert.That(WGBlueprintRules.Reduced(60, 0.9f), Is.EqualTo(60), "Rounding made it dearer than the full price.");
    }

    /// <summary>Every discipline of a faction is known to be one, or its server would get no cut for a small crew.</summary>
    [Test]
    public async Task EveryFactionDisciplineHasItsFaction()
    {
        await using var pair = await PoolManager.GetServerClient();
        var proto = pair.Server.ResolveDependency<IPrototypeManager>();
        await pair.Server.WaitAssertion(() =>
        {
            var factory = pair.Server.ResolveDependency<IComponentFactory>();
            Assert.That(proto.Index<EntityPrototype>("ResearchAndDevelopmentServer").TryGetComponent<TechnologyDatabaseComponent>(out var ordinary, factory), Is.True);
            var common = ordinary!.SupportedDisciplines;
            var used = proto.EnumeratePrototypes<TechnologyPrototype>().Select(t => t.Discipline.Id).Distinct().Where(id => !common.Contains(id));
            Assert.That(used, Is.EquivalentTo(WGBlueprintSystem.DisciplineFactions.Keys));
            Assert.That(WGBlueprintSystem.DisciplineFactions.Values.Where(faction => !proto.HasIndex<CompanyPrototype>(faction)), Is.Empty);
            Assert.That(WGBlueprintSystem.DisciplineFactions.Values.Where(faction => WGCompanyFamily.Of(faction) != faction), Is.Empty);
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

    /// <summary>Selling a full request's Constructs or shards brings in less than the lowest fee anybody pays for it.</summary>
    [Test]
    public void AHuntCantPayForItselfBySelling()
    {
        foreach (var fee in new[] { WGBlueprintCVars.FeeRecovered.DefaultValue, WGBlueprintCVars.FeeLost.DefaultValue, WGBlueprintCVars.FeeForgotten.DefaultValue })
        {
            // The smallest faction crew pays the lowest share of the fee.
            var least = WGBlueprintRules.Reduced(fee, WGBlueprintCVars.CrewLowest.DefaultValue);
            Assert.That(WGBlueprintRules.ConstructPrice(fee) * WGBlueprintRules.MaxPatterns, Is.LessThan(least));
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

            var science = Page("/ServerInfo/_WG/Blueprints/Science.md");
            var prices = new List<string>
            {
                $"first **{WGBlueprintCVars.PriceDropStart.DefaultValue:0} minutes**",
                $"**{WGBlueprintCVars.PriceRoundLowest.DefaultValue * 100:0}%** after **{WGBlueprintCVars.PriceDropEnd.DefaultValue:0} minutes**",
                $"**{WGBlueprintCVars.PriceBuyerCut.DefaultValue * 100:0}%** off its price, down to {WGBlueprintCVars.PriceBuyersLowest.DefaultValue * 100:0}%",
                $"**{WGBlueprintCVars.CrewSmall.DefaultValue} members** or fewer",
                $"at **{WGBlueprintCVars.CrewFull.DefaultValue} members**",
                $"last **{WGBlueprintCVars.CrewMinutes.DefaultValue:0} minutes**",
                $"below **{WGBlueprintCVars.PriceLowest.DefaultValue * 100:0}%**",
                $"up to **{WGBlueprintCVars.AnomalyLimit.DefaultValue.ToString("N0", CultureInfo.InvariantCulture)} points**",
                "**35 points** a second",
            };
            Assert.Multiple(() =>
            {
                foreach (var fact in prices)
                {
                    Assert.That(science, Does.Contain(fact), "Science.md does not match the game.");
                }

                Assert.That(hunting, Does.Contain($"half of both with {WGBlueprintCVars.CrewSmall.DefaultValue} members or fewer, rising to all of it at {WGBlueprintCVars.CrewFull.DefaultValue}"));
                Assert.That(WGBlueprintCVars.CrewLowest.DefaultValue, Is.EqualTo(0.5f), "Both pages say half.");
                Assert.That(WGBlueprintCVars.PointsShare.DefaultValue, Is.EqualTo(1f), "PatternHunting.md says points pay the whole fee.");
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
