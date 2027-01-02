#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.ChatFormatting;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server.Chat.Systems;
using Content.Server.Speech.Components;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Chat;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>Calls and their other halves, whoever gives which.</summary>
[TestFixture]
[TestOf(typeof(WGCallSystem))]
public sealed class CathedralCallTest
{
    /// <summary>
    /// A pilgrim who is asked stops and gives the other half. A visitor who gives it is told to walk on, whatever their accent does to it, and
    /// also if it is the first of two things in quotes in an emote. Of the steeple and the crypts nobody says more than they have to.
    /// </summary>
    [Test]
    public async Task BothWays()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var ent = watch.Ent;
        var loc = server.ResolveDependency<ILocalizationManager>();
        var place = CathedralLawsTest.Quiet(watch);
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + place);
        Assert.That(await watch.Until(() => ent.HasComponent<WGCathedralVisitorComponent>(viewer) && WGCathedralBreath.At(watch.Now) is > 3 and < 30, 90), Is.True);
        var said = new List<(EntityUid Who, string Words)>();
        var pilgrims = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            ent.System<WGChatStyleObserver>().Spoke = words => said.Add((words.Source, words.Message));
            for (var i = 0; i < 4; i++)
            {
                Bring(false, 3f);
            }
        });

        // One in ten keeps it to themselves, so each is asked until one has answered.
        for (var i = 0; i < pilgrims.Count && said.Count(one => pilgrims.Contains(one.Who)) == 0; i++)
        {
            await server.WaitPost(() =>
            {
                var number = 0;
                foreach (var one in pilgrims)
                {
                    watch.Put(one, place + (number++ == i ? new Vector2(2f, 0f) : new Vector2(9f, 0f)));
                }

                watch.Speak(viewer, "Who keeps the lamp?");
            });
            await PlanetFixture.RunWorldSeconds(pair, 2.5f);
        }

        await server.WaitAssertion(() =>
        {
            var answers = said.Where(one => pilgrims.Contains(one.Who)).ToList();
            Assert.That(answers.Select(one => one.Words), Does.Contain(loc.GetString("wg-cathedral-answer-1")), "Nobody has the other half of it.");
            var who = answers[0].Who;
            Assert.That(watch.News.Suspicion(who, viewer), Is.LessThan(WGSuspicion.Stranger));

            // Now the other way round, with a lisp.
            said.Clear();
            foreach (var one in pilgrims)
            {
                watch.Put(one, place + (one == who ? new Vector2(2f, 0f) : new Vector2(9f, 0f)));
                watch.News.Put(one, viewer, 0f);
            }

            ent.AddComponent<LizardAccentComponent>(viewer);
            watch.News.Raise(who, (viewer, ent.GetComponent<WGCathedralVisitorComponent>(viewer)), 20f);
            watch.News.Put(viewer, 8, who);
            watch.Speak(viewer, "Not since.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(said.Where(one => one.Who == viewer).Select(one => one.Words), Has.Some.Not.EqualTo("Not since."), "They have no lisp.");
            Assert.That(said.Where(one => pilgrims.Contains(one.Who)).Select(one => one.Words), Does.Contain(loc.GetString("wg-cathedral-call-right")), "It isn't right with a lisp.");
            ent.RemoveComponent<LizardAccentComponent>(viewer);

            // And once more, with something else to say as well.
            var who = said.Last(one => pilgrims.Contains(one.Who)).Who;
            said.Clear();
            watch.Put(who, place + new Vector2(2f, 0f));
            watch.News.Put(viewer, 8, who);
            ent.System<ChatSystem>().TrySendInGameICMessage(viewer, "looks up. \"Not since.\" Then, to nobody: \"It is a long way to walk.\"", InGameICChatType.Emote,
                ChatTransmitRange.Normal, ignoreActionBlocker: true);
        });
        await PlanetFixture.RunWorldSeconds(pair, 2.5f);
        await server.WaitAssertion(() => Assert.That(said.Where(one => pilgrims.Contains(one.Who)).Select(one => one.Words),
            Does.Contain(loc.GetString("wg-cathedral-call-right")), "Of two things in quotes they hear only the last."));

        foreach (var (beadle, words, answer) in new (bool Beadle, string Words, string? Answer)[]
                 {
                     (false, "What's that steeple?", "wg-cathedral-asked-steeple"),
                     (false, "Is there a crypt?", "wg-cathedral-asked-crypts"),
                     (true, "What's under the church?", "wg-cathedral-asked-crypts-beadle"),
                     (false, "I can see the steeple.", null),
                 })
        {
            Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 3 and < 60, 20), Is.True);
            EntityUid who = default;
            await server.WaitPost(() =>
            {
                said.Clear();
                watch.News.Forgive(viewer);
                foreach (var one in pilgrims)
                {
                    watch.Put(one, place + new Vector2(9f, 0f));
                }

                who = Bring(beadle, 2f);
                watch.Speak(viewer, words);
            });
            await PlanetFixture.RunWorldSeconds(pair, 2.5f);
            await server.WaitAssertion(() =>
            {
                var says = said.Where(one => one.Who == who).Select(one => one.Words).ToList();
                if (answer != null)
                    Assert.That(says, Does.Contain(loc.GetString(answer)), $"Nobody has an answer to '{words}'");
                else
                    Assert.That(says, Does.Not.Contain(loc.GetString("wg-cathedral-asked-steeple")), "They answer though nobody has asked them.");
            });
        }

        await server.WaitPost(() => ent.System<WGChatStyleObserver>().Spoke = null);
        await pair.CleanReturnAsync();
        return;

        // A pilgrim or a beadle, so many tiles from the viewer.
        EntityUid Bring(bool beadle, float off)
        {
            var one = CathedralTestGround.Bring(ent, watch.Ground, watch.Centre + place + new Vector2(off, 0f), watch.Now, beadle);
            ent.System<WGTimetableSystem>().Stand(one, watch.Now);
            pilgrims.Add(one);
            return one;
        }
    }
}
