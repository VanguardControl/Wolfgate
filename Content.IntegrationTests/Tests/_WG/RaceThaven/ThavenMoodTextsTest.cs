using System.Collections.Generic;
using System.Linq;
using Content.Server._Impstation.Thaven;
using Content.Shared._Impstation.Thaven;
using Content.Shared.Dataset;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceThaven;

/// <summary>Every Mood has its text, names no numbers, and only rules out others that rule it out too.</summary>
[TestFixture]
[TestOf(typeof(ThavenMoodPrototype))]
public sealed class ThavenMoodTextsTest
{
    private const string Shared = "ThavenMoodsShared";
    private static readonly string[] Lists = { Shared, "ThavenMoodsYesAnd", "ThavenMoodsNoAnd", "ThavenMoodsWildcard" };

    [Test]
    public async Task EveryMoodReads()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var moods = server.System<ThavenMoodsSystem>();

        await server.WaitAssertion(() =>
        {
            var loc = server.ResolveDependency<ILocalizationManager>();
            var seen = new HashSet<string>();
            var shared = proto.Index<DatasetPrototype>(Shared).Values;
            Assert.Multiple(() =>
            {
                foreach (var list in Lists)
                {
                    foreach (var id in proto.Index<DatasetPrototype>(list).Values)
                    {
                        Assert.That(seen.Add(id), Is.True, $"{id} is listed twice.");
                        var mood = proto.Index<ThavenMoodPrototype>(id);
                        Assert.That(loc.HasString(mood.MoodName) && loc.HasString(mood.MoodDesc), Is.True, $"{id} has no text.");

                        var rolled = moods.RollMood(mood);
                        var text = rolled.GetLocName() + " " + rolled.GetLocDesc();
                        Assert.That(text.Any(char.IsDigit), Is.False, $"{id} has a number in it: {text}");
                        Assert.That(text, Does.Not.Contain("wg-thaven").And.Not.Contain("{"), $"{id} is missing a word: {text}");

                        foreach (var other in mood.Conflicts)
                        {
                            Assert.That(proto.Index<ThavenMoodPrototype>(other).Conflicts, Does.Contain(id), $"{id} rules out {other}, but not the other way round.");
                            Assert.That(shared, Does.Not.Contain(other), $"{id} can't be had while everyone shares {other}.");
                        }
                    }
                }

                Assert.That(seen, Has.Count.EqualTo(60));
            });
        });

        await pair.CleanReturnAsync();
    }
}
