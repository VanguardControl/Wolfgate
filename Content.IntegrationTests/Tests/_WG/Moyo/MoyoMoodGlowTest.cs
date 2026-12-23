#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Moyo;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Shared._WG.DarkFlash;
using Content.Shared._WG.Moyo;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The moods of a Moyo's lights: no pattern pulses twice a second, the choice is refused to a body that is down and held
/// back when it is changed too fast, and a mood shows in words and light only while the lights are on and no cloak is.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMoyoMoodGlowSystem))]
public sealed class MoyoMoodGlowTest : WolfmedGameTest
{
    private static IEnumerable<WGMoyoMood> Moods => Enum.GetValues<WGMoyoMood>().Where(mood => mood != WGMoyoMood.Steady);

    [Test]
    public void PulsesStayUnderTwoASecondTest([ValueSource(nameof(Moods))] WGMoyoMood mood, [Values] bool soft)
    {
        const double step = 0.01;
        var levels = new List<float>();
        for (var time = 0.0; time < 60.0; time += step)
            levels.Add(WGMoyoMoodPattern.GetLevel(mood, time, soft));

        var middle = (levels.Min() + levels.Max()) / 2f;
        var last = double.NegativeInfinity;
        var pulses = 0;
        for (var i = 1; i < levels.Count; i++)
        {
            if (levels[i - 1] >= middle || levels[i] < middle)
                continue;

            pulses++;
            Assert.That(i * step - last, Is.GreaterThan(0.5), $"{mood} pulses twice within half a second.");
            last = i * step;
        }

        Assert.Multiple(() =>
        {
            Assert.That(pulses, Is.InRange(7, 119), $"{mood} should pulse, and less than twice a second.");
            Assert.That(levels.Min(), Is.GreaterThanOrEqualTo(0f));
            Assert.That(levels.Max(), Is.LessThanOrEqualTo(1.001f));
        });
    }

    [Test]
    public void SoftenedPulsesAreFaintTest([ValueSource(nameof(Moods))] WGMoyoMood mood)
    {
        float Swing(bool soft)
        {
            var levels = Enumerable.Range(0, 1000).Select(i => WGMoyoMoodPattern.GetLevel(mood, i * 0.02, soft)).ToList();
            return levels.Max() - levels.Min();
        }

        Assert.That(Swing(true), Is.LessThan(Swing(false) * 0.5f));
    }

    [Test]
    public async Task MoodIsChosenAndReadTest()
    {
        await Server.WaitIdleAsync();
        var map = await CreateTestMap();
        var glow = Server.System<WGMoyoMoodGlowSystem>();
        var mood = Server.System<WGMoyoMoodSystem>();
        var torch = Server.System<UnpoweredFlashlightSystem>();
        EntityUid moyo = default, onlooker = default;
        await Server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            onlooker = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await Pair.RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Entity<WGMoyoMoodGlowComponent> lights = (moyo, SEntMan.GetComponent<WGMoyoMoodGlowComponent>(moyo));
            Assert.That(glow.TrySetMood(lights, WGMoyoMood.Calm), "The Moyo could not pick a mood.");
            Assert.That(mood.IsShowing(lights), Is.False, "A mood shows with the lights off.");
            Assert.That(Look(moyo, onlooker), Does.Not.Contain(Words(moyo)), "A close look reads lights that are off.");

            torch.SetLight(moyo, true, quiet: true);
            Assert.That(mood.IsShowing(lights), "The mood does not show with the lights on.");
            Assert.That(Look(moyo, onlooker), Does.Contain(Words(moyo)), "A close look does not read the mood.");

            var stealth = SEntMan.AddComponent<StealthComponent>(moyo);
            Assert.That(stealth.Enabled, "The cloak is not on.");
            Assert.That(mood.IsShowing(lights), Is.False, "The mood shows through a cloak.");
            SEntMan.RemoveComponent<StealthComponent>(moyo);

            Assert.That(glow.TrySetMood(lights, WGMoyoMood.Danger), Is.False, "The mood changed twice in a moment.");
            Assert.That(lights.Comp.Mood, Is.EqualTo(WGMoyoMood.Calm));
        });

        await Pair.RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Entity<WGMoyoMoodGlowComponent> lights = (moyo, SEntMan.GetComponent<WGMoyoMoodGlowComponent>(moyo));
            Assert.That(lights.Comp.Mood, Is.EqualTo(WGMoyoMood.Calm), "The mood did not stay.");
            Server.System<StandingStateSystem>().Down(moyo);
            Assert.That(glow.TrySetMood(lights, WGMoyoMood.Danger), Is.False, "A Moyo that is down changed its mood.");
        });
    }

    [Test]
    public async Task EveryMoodHasItsWordsTest()
    {
        await Server.WaitIdleAsync();
        await Server.WaitAssertion(() =>
        {
            var loc = Server.ResolveDependency<ILocalizationManager>();
            Assert.Multiple(() =>
            {
                foreach (var mood in Enum.GetValues<WGMoyoMood>())
                {
                    var key = $"wg-moyo-mood-{mood.ToString().ToLowerInvariant()}";
                    Assert.That(loc.HasString(key), $"{mood} has no name.");
                    Assert.That(loc.HasString($"{key}-set"), $"{mood} has no words for the Moyo.");
                    Assert.That(mood == WGMoyoMood.Steady || loc.HasString($"{key}-examine"), $"{mood} has no words for a close look.");
                }
            });
        });
    }

    /// <summary>The client pulses a lit torch, puts it back when the mood goes, and shows nothing under a cloak.</summary>
    [Test]
    public async Task ClientDrawsTheMoodTest()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        await Client.WaitAssertion(() =>
        {
            var visuals = Client.System<WGMoyoMoodGlowVisualsSystem>();
            var uid = CEntMan.Spawn(null, MapCoordinates.Nullspace);
            var light = CEntMan.AddComponent<PointLightComponent>(uid);
            var mood = CEntMan.AddComponent<WGMoyoMoodGlowComponent>(uid);
            mood.Mood = WGMoyoMood.Danger;
            try
            {
                visuals.Draw((uid, mood), light, 0.3);
                var bright = light.Energy;
                visuals.Draw((uid, mood), light, 2.0);
                var dark = light.Energy;
                Assert.That(bright, Is.EqualTo(mood.Energy).Within(0.01f), "The blink is not at full light.");
                Assert.That(dark, Is.LessThan(bright * 0.5f), "The torch does not go down between blinks.");

                config.SetCVar(DarkFlashCVars.Enabled, true);
                visuals.Draw((uid, mood), light, 0.3);
                Assert.That(light.Energy, Is.LessThan((bright + dark) / 2f), "Darken Bright Flashes did not soften the blink.");

                var stealth = CEntMan.AddComponent<StealthComponent>(uid);
                Assert.That(stealth.Enabled, "The cloak is not on.");
                visuals.Draw((uid, mood), light, 0.3);
                Assert.That(light.Energy, Is.Zero, "The torch shows through a cloak.");
                CEntMan.RemoveComponent<StealthComponent>(uid);

                mood.Mood = WGMoyoMood.Steady;
                visuals.Draw((uid, mood), light, 0.3);
                Assert.That(light.Energy, Is.EqualTo(mood.Energy).Within(0.001f), "The torch did not go back to burning evenly.");
            }
            finally
            {
                config.SetCVar(DarkFlashCVars.Enabled, false);
                CEntMan.DeleteEntity(uid);
            }
        });
    }

    private string Look(EntityUid moyo, EntityUid onlooker)
    {
        return Server.System<ExamineSystemShared>().GetExamineText(moyo, onlooker).ToString();
    }

    private string Words(EntityUid moyo)
    {
        var loc = Server.ResolveDependency<ILocalizationManager>();
        return FormattedMessage.RemoveMarkupOrThrow(loc.GetString("wg-moyo-mood-calm-examine", ("target", Identity.Entity(moyo, SEntMan))));
    }
}