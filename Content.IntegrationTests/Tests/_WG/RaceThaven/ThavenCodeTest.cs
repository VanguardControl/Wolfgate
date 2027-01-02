#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Traits.UI;
using Content.Server._Impstation.Thaven;
using Content.Server.Traits;
using Content.Shared._Impstation.Thaven;
using Content.Shared._Impstation.Thaven.Components;
using Content.Shared._WG.RaceThaven.Moods;
using Content.Shared.Dataset;
using Content.Shared.Emag.Systems;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests._WG.RaceThaven;

/// <summary>A Thaven's chosen Moods: two at most, none that contradict, saved as traits and kept through cloning.</summary>
[TestFixture]
[TestOf(typeof(WGChosenMoodEffect))]
public sealed class ThavenCodeTest
{
    private const string Category = "WGThavenCode";
    private const string Shared = "ThavenMoodsShared";

    [Test]
    public async Task TraitsMatchTheirMoods()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            var chosen = new Dictionary<string, TraitPrototype>();
            foreach (var trait in proto.EnumeratePrototypes<TraitPrototype>().Where(trait => trait.Category?.Id == Category))
            {
                var mood = trait.Effects.OfType<WGChosenMoodEffect>().Single().Mood;
                Assert.That(chosen.TryAdd(mood.Id, trait), Is.True, $"{mood} is offered twice.");
            }

            Assert.That(chosen, Has.Count.EqualTo(30));
            var shared = proto.Index<DatasetPrototype>(Shared).Values;
            var own = proto.Index<DatasetPrototype>("ThavenMoodsYesAnd").Values.Concat(proto.Index<DatasetPrototype>("ThavenMoodsNoAnd").Values).ToHashSet();
            Assert.Multiple(() =>
            {
                foreach (var (id, trait) in chosen)
                {
                    var mood = proto.Index<ThavenMoodPrototype>(id);
                    Assert.That(own, Does.Contain(id));
                    Assert.That(mood.MoodVarDatasets, Is.Empty, $"{id} has a random word in it.");
                    Assert.That(trait.Cost, Is.EqualTo(1), $"{trait.ID} doesn't take one of the two places.");
                    Assert.That(trait.MutuallyExclusiveTraits.Select(other => other.Id),
                        Is.EquivalentTo(mood.Conflicts.Where(chosen.ContainsKey).Select(other => chosen[other].ID)), $"{trait.ID} excludes other traits than its Mood does.");
                    Assert.That(shared.Any(mood.Conflicts.Contains), Is.False, $"{id} clashes with a shared Mood.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TwoAtMostAndNoContradiction()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var moods = server.System<ThavenMoodsSystem>();

        await server.WaitAssertion(() =>
        {
            var thaven = HumanoidCharacterProfile.DefaultWithSpecies("Thaven");
            var three = new ProtoId<TraitPrototype>[] { "WGThavenCodeLyingBad", "WGThavenCodeHaunted", "WGThavenCodeStory" };
            Assert.That(thaven.GetValidTraits(three, server.ProtoMan), Has.Count.EqualTo(2));
            Assert.That(thaven.GetValidTraits(new ProtoId<TraitPrototype>[] { "WGThavenCodeHugBad", "WGThavenCodeBothHands" }, server.ProtoMan), Has.Count.EqualTo(1));
            Assert.That(HumanoidCharacterProfile.DefaultWithSpecies().GetValidTraits(three, server.ProtoMan), Is.Empty, "a Human has a Thaven's code");

            var one = thaven.WithTraitPreference("WGThavenCodeLyingBad", server.ProtoMan);
            var mob = entMan.SpawnAttachedTo("MobThaven", map.GridCoords);
            entMan.System<TraitSystem>().WgApplyProfileTraits(mob, pair.Player!, one);
            moods.FillOwnMoods(mob);
            Assert.That(moods.GetMoods(mob, ThavenMoodSource.Chosen).Select(mood => mood.ProtoId.Id), Is.EqualTo(new[] { "LyingBad" }));
            Assert.That(moods.GetMoods(mob, ThavenMoodSource.Rolled), Has.Count.EqualTo(1));

            // An old save with a pair the traits would refuse now.
            var odd = entMan.SpawnAttachedTo("MobThaven", map.GridCoords);
            foreach (var id in new[] { "HugBad", "WGMoodBothHands", "Haunted", "WGMoodStory" })
            {
                var ev = new WGMoodChosenEvent(id);
                entMan.EventBus.RaiseLocalEvent(odd, ref ev);
            }

            Assert.That(moods.GetMoods(odd, ThavenMoodSource.Chosen).Select(mood => mood.ProtoId.Id), Is.EqualTo(new[] { "HugBad", "Haunted" }));

            // What the cloner does with a body's component.
            moods.TryAddRandomMood(odd, "ThavenMoodsWildcard", source: ThavenMoodSource.Wild);
            moods.AddMood(odd, moods.RollMood(server.ProtoMan.Index<ThavenMoodPrototype>("WordBad")));
            var words = moods.GetMoods(odd, ThavenMoodSource.Rolled).Single().GetLocDesc();
            var copy = server.ResolveDependency<ISerializationManager>()
                .CreateCopy(entMan.GetComponent<ThavenMoodsBoundComponent>(odd), notNullableOverride: true);
            var clone = entMan.SpawnAttachedTo("MobThaven", map.GridCoords);
            var old = copy.Moods.First();
            old.Id += 1000; // as if it came from before a restart
            entMan.AddComponent(clone, copy, true);

            var ownAction = entMan.GetComponent<ThavenMoodsBoundComponent>(odd).Action;
            var cloneAction = entMan.GetComponent<ThavenMoodsBoundComponent>(clone).Action;
            Assert.That(entMan.EntityExists(cloneAction), "the clone has no button for its Moods");
            Assert.That(cloneAction, Is.Not.EqualTo(ownAction), "the clone took the button of the body it came from");
            Assert.That(entMan.GetComponent<TransformComponent>(cloneAction!.Value).ParentUid, Is.EqualTo(clone));
            Assert.That(moods.GetMoods(clone, ThavenMoodSource.Chosen), Has.Count.EqualTo(2));
            Assert.That(moods.GetMoods(clone, ThavenMoodSource.Rolled).Single().GetLocDesc(), Is.EqualTo(words), "the clone's Mood lost its word");

            Assert.That(moods.GetMoods(clone, ThavenMoodSource.Wild), Has.Count.EqualTo(1));
            var emags = server.System<EmagSystem>();
            var emag = entMan.SpawnAttachedTo("Emag", map.GridCoords);
            var demag = entMan.SpawnAttachedTo("Demag", map.GridCoords);
            Assert.That(emags.TryEmagEffect(emag, odd, clone), Is.False, "the clone takes a second wild Mood");
            Assert.That(emags.TryUnemagEffect(demag, odd, clone), Is.True, "the clone's wild Mood can't be undone");
            Assert.That(moods.GetMoods(clone, ThavenMoodSource.Wild), Is.Empty);

            moods.AddMood(clone, moods.RollMood(server.ProtoMan.Index<ThavenMoodPrototype>("WGMoodStory")));
            Assert.That(moods.GetMoods(clone, ThavenMoodSource.Rolled).Max(mood => mood.Id), Is.GreaterThan(old.Id));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyThavenSeeTheList()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });

        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(Shows("Thaven"), Is.True);
            Assert.That(Shows("Human"), Is.False);
        });

        await pair.CleanReturnAsync();
        return;

        static bool Shows(string species)
        {
            var tab = new TraitsTab();
            tab.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies(species));
            var categories = Descend(tab).OfType<TraitCategory>().ToList();
            Assert.That(categories, Is.Not.Empty);
            return categories.Any(category => category.CategoryId == Category);
        }
    }

    private static IEnumerable<Control> Descend(Control control)
    {
        yield return control;
        foreach (var child in control.Children)
        {
            foreach (var descendant in Descend(child))
                yield return descendant;
        }
    }
}
