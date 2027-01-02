#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._Impstation.Thaven;
using Content.Server._Impstation.Thaven;
using Content.Shared._Impstation.Thaven;
using Content.Shared._Impstation.Thaven.Components;
using Content.Shared.Charges.Components;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Mindshield.Components;
using Content.Shared.Random;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceThaven;

/// <summary>Moods know where they came from, fill up to two, and an emag adds one wild Mood that can be undone.</summary>
[TestFixture]
[TestOf(typeof(ThavenMoodsSystem))]
public sealed class ThavenMoodsTest
{
    private const string Thaven = "MobThaven";

    [Test]
    public async Task EmagAddsOneWildMood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var moods = server.System<ThavenMoodsSystem>();
        var emags = server.System<EmagSystem>();

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var thaven = entMan.SpawnAttachedTo(Thaven, map.GridCoords);
            var emag = entMan.SpawnAttachedTo("Emag", map.GridCoords);
            var breaker = entMan.SpawnAttachedTo("AccessBreaker", map.GridCoords);
            var demag = entMan.SpawnAttachedTo("Demag", map.GridCoords);

            Assert.That(emags.TryEmagEffect(breaker, user, thaven), Is.False, "a tool for locks works on a Thaven");

            var charges = entMan.GetComponent<LimitedChargesComponent>(emag).Charges;
            Assert.That(emags.TryEmagEffect(emag, user, thaven), Is.True);
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Wild), Has.Count.EqualTo(1));
            Assert.That(entMan.GetComponent<LimitedChargesComponent>(emag).Charges, Is.EqualTo(charges - 1));

            Assert.That(emags.TryEmagEffect(emag, user, thaven), Is.False, "a second wild Mood");
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Wild), Has.Count.EqualTo(1));
            Assert.That(entMan.GetComponent<LimitedChargesComponent>(emag).Charges, Is.EqualTo(charges - 1), "a charge spent on nothing");

            Assert.That(emags.TryUnemagEffect(demag, user, thaven), Is.True, "it can't be undone");
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Wild), Is.Empty);
            Assert.That(entMan.HasComponent<EmaggedComponent>(thaven), Is.False);

            entMan.AddComponent<MindShieldComponent>(thaven);
            Assert.That(emags.TryEmagEffect(emag, user, thaven), Is.False, "a mindshield let it through");
            Assert.That(entMan.GetComponent<LimitedChargesComponent>(emag).Charges, Is.EqualTo(charges - 1));

            var steady = entMan.SpawnAttachedTo(Thaven, map.GridCoords);
            moods.ToggleEmaggable((steady, entMan.GetComponent<ThavenMoodsBoundComponent>(steady)));
            Assert.That(emags.TryEmagEffect(emag, user, steady), Is.False, "the switch that turns it off does nothing");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RollsWhatIsMissing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var moods = server.System<ThavenMoodsSystem>();

        await server.WaitAssertion(() =>
        {
            var plain = entMan.SpawnAttachedTo(Thaven, map.GridCoords);
            moods.FillOwnMoods(plain);
            moods.FillOwnMoods(plain);
            Assert.That(moods.GetMoods(plain, ThavenMoodSource.Rolled), Has.Count.EqualTo(2));

            foreach (var id in new[] { "HugBad", "DinnerEtiquette" })
            {
                var chooser = entMan.SpawnAttachedTo(Thaven, map.GridCoords);
                moods.AddMood(chooser, moods.RollMood(server.ProtoMan.Index<ThavenMoodPrototype>(id), ThavenMoodSource.Chosen));
                moods.FillOwnMoods(chooser);
                Assert.That(moods.GetMoods(chooser, ThavenMoodSource.Chosen), Has.Count.EqualTo(1));
                Assert.That(moods.GetMoods(chooser, ThavenMoodSource.Rolled), Has.Count.EqualTo(1), $"{id} leaves room for one roll");
            }

            var one = moods.GetMoods(plain, ThavenMoodSource.Rolled);
            Assert.That(moods.RemoveMood(plain, one[0].Id), Is.True);
            Assert.That(moods.RemoveMood(plain, one[0].Id), Is.False);
            Assert.That(moods.GetMoods(plain, ThavenMoodSource.Rolled).Select(mood => mood.Id), Is.EqualTo(new[] { one[1].Id }));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NoAdultMoodWithoutOptIn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var moods = server.System<ThavenMoodsSystem>();

        await server.WaitAssertion(() =>
        {
            var table = server.ProtoMan.Index<WeightedRandomPrototype>("RandomThavenMoodDataset");
            Assert.That(table.Weights.Keys, Is.EquivalentTo(new[] { "ThavenMoodsYesAnd", "ThavenMoodsNoAnd", "ThavenMoodsWildcard" }));

            // The mark alone isn't enough: the player's own setting decides, and this body has no player.
            var thaven = entMan.SpawnAttachedTo(Thaven, map.GridCoords);
            entMan.AddComponent<HornyMoodsTargetComponent>(thaven);
            Assert.That(moods.TryAddRandomMood(thaven, "ThavenMoodsHorny"), Is.False);
            Assert.That(moods.TryAddRandomMood(thaven, "ThavenMoodsHornyEmag"), Is.False);
            Assert.That(moods.TryAddRandomMood(thaven, "ThavenMoodsYesAnd"), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StaffEditKeepsTheRest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var moods = server.System<ThavenMoodsSystem>();

        await server.WaitAssertion(() =>
        {
            var thaven = entMan.SpawnAttachedTo(Thaven, map.GridCoords);
            moods.FillOwnMoods(thaven);
            var start = moods.GetMoods(thaven, ThavenMoodSource.Rolled);
            var kept = start[0];
            moods.TryAddRandomMood(thaven, "ThavenMoodsWildcard", source: ThavenMoodSource.Wild);
            var gone = moods.GetMoods(thaven, ThavenMoodSource.Wild).Single();
            var shown = new List<int> { start[0].Id, start[1].Id, gone.Id };

            // Since the editor opened, the wild Mood was undone and an oath was sworn.
            Assert.That(moods.RemoveMood(thaven, gone.Id), Is.True);
            var oath = new ThavenMood { MoodName = "An oath", MoodDesc = "You promised.", Source = ThavenMoodSource.Oath };
            moods.AddMood(thaven, oath);

            var edited = new List<ThavenMood>
            {
                new() { Id = kept.Id, MoodName = kept.MoodName, MoodDesc = "Hum. [ quietly" },
                new() { MoodName = "Hop", MoodDesc = "You hop." },
                new() { Id = gone.Id, MoodName = gone.MoodName, MoodDesc = gone.MoodDesc },
            };
            moods.SaveEdited(thaven, edited, shown, pair.Player!);
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Wild), Is.Empty, "a Mood that went came back");
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Oath).Select(mood => mood.Id), Is.EqualTo(new[] { oath.Id }), "an oath sworn meanwhile is lost");

            var rolled = moods.GetMoods(thaven, ThavenMoodSource.Rolled);
            Assert.That(rolled.Select(mood => mood.Id), Is.EqualTo(new[] { kept.Id }), "the one left out stayed");
            Assert.That(rolled[0].GetLocDesc(), Is.EqualTo("Hum. [ quietly"));
            var written = moods.GetMoods(thaven, ThavenMoodSource.Staff);
            Assert.That(written, Has.Count.EqualTo(1));
            Assert.That(written[0].Id, Is.Not.Zero);
        });

        await pair.Client.WaitAssertion(() =>
        {
            var broken = new ThavenMood { MoodName = "[bold", MoodDesc = "One [ too many, and a [/color] too." };
            Assert.DoesNotThrow(() => _ = new MoodDisplay(broken, true));
            Assert.DoesNotThrow(() => _ = new MoodDisplay(broken, false));
        });

        await pair.CleanReturnAsync();
    }
}
