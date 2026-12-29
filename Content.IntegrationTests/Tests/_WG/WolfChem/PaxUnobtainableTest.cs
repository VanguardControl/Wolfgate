using System.Collections.Generic;
using System.Text.RegularExpressions;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.WolfChem;

/// <summary>
/// Pax is out of play: no reaction, plant, vendor, loot table or random chemical list gives it. The reagent and the three
/// prototypes made of it stay for admins, and nothing may hand those out either.
/// </summary>
[TestFixture]
public sealed class PaxUnobtainableTest
{
    private static readonly ProtoId<ReagentPrototype> Pax = "Pax";

    private const string Names = "(?:Pax|PaxChemistryBottle|CigarettePax|ReagentSlimePax)";

    /// <summary>A list entry, a dictionary key, or a field naming Pax or something made of it.</summary>
    private static readonly Regex Source = new(
        $@"^\s*(?:-\s*{Names}|{Names}\s*:.*|(?:-\s*)?(?:ReagentId|reagent|bloodReagent|proto|prototype)\s*:\s*{Names}|-\s*id\s*:\s*{Names})\s*$");

    /// <summary>The one line in each file that fills an admin-only prototype.</summary>
    private static readonly Dictionary<string, string> Allowed = new()
    {
        ["/Prototypes/Entities/Objects/Specific/chemistry-bottles.yml"] = "- ReagentId: Pax",
        ["/Prototypes/Entities/Objects/Consumable/Smokeables/Cigarettes/cigarette.yml"] = "- ReagentId: Pax",
        ["/Prototypes/Entities/Mobs/NPCs/elemental.yml"] = "bloodReagent: Pax",
    };

    [Test]
    public async Task NothingGivesPax()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var resources = server.ResolveDependency<IResourceManager>();

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.HasIndex(Pax), Is.True, "the reagent itself stays, for admins and old saves.");

            var sources = new List<string>();
            foreach (var reaction in server.ProtoMan.EnumeratePrototypes<ReactionPrototype>())
            {
                if (reaction.Products.ContainsKey(Pax))
                    sources.Add($"reaction {reaction.ID}");
            }

            var allowed = 0;
            foreach (var path in resources.ContentFindFiles(new ResPath("/Prototypes/")))
            {
                if (path.Extension != "yml")
                    continue;

                var number = 0;
                foreach (var raw in resources.ContentFileReadAllText(path).Split('\n'))
                {
                    number++;
                    var line = raw.Split('#')[0].Trim();
                    if (!Source.IsMatch(line))
                        continue;

                    if (Allowed.TryGetValue(path.ToString(), out var fill) && fill == line)
                        allowed++;
                    else
                        sources.Add($"{path}:{number} {line}");
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(sources, Is.Empty, "players can still get Pax");
                Assert.That(allowed, Is.EqualTo(Allowed.Count), "the search no longer finds the lines it should know.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
