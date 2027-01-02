using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.ChatFormatting;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Crypts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Strange;
using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The way that somebody walked and died on is walked again by eight, to its end.</summary>
[TestFixture]
[TestOf(typeof(WGKeptWalkSystem))]
public sealed class CathedralKeptWalkTest
{
    [Test]
    public async Task TheyWalkItAgain()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var watch = await CathedralNewsTest.Build(pair, 3);
        var server = pair.Server;
        var ent = server.EntMan;
        var walks = ent.System<WGKeptWalkSystem>();
        var land = ent.GetComponent<WGCathedralLandComponent>(watch.Ground);
        var from = land.Origin + (Vector2) CathedralDissenterTest.Field(land.Plan!) - watch.Centre;
        await server.WaitPost(() => CathedralDissenterTest.Mow(ent, watch.Ground, land.Origin + CathedralDissenterTest.Field(land.Plan!)));
        // Round a square in an empty field, more than once, and dead in a corner of it.
        var corners = new[] { new Vector2(-7f, -7f), new Vector2(7f, -7f), new Vector2(7f, 7f), new Vector2(-7f, 7f) };
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + from + corners[0]);
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        for (var i = 1; i <= 5; i++)
        {
            var (a, b) = (corners[(i - 1) % 4], corners[i % 4]);
            for (var part = 1; part <= 4; part++)
            {
                await server.WaitPost(() => watch.Put(viewer, from + Vector2.Lerp(a, b, part / 4f)));
                await PlanetFixture.RunWorldSeconds(pair, 1.05f);
            }

            if (i == 2)
            {
                // What only some of them would understand isn't noted.
                await server.WaitPost(() =>
                {
                    ent.EventBus.RaiseLocalEvent(viewer, new EntitySpokeEvent(viewer, "Not for them.", null, false, server.ProtoMan.Index<LanguagePrototype>("SolCommon")), true);
                    watch.Speak(viewer, "We wait here.");
                });
                await PlanetFixture.RunWorldSeconds(pair, 12f);
            }
        }

        WGKeptWalk walk = default!;
        await server.WaitAssertion(() =>
        {
            walk = walks.Of(viewer)!;
            Assert.That(walk, Is.Not.Null, "Nobody notes where they go.");
            Assert.That(walk.Length, Is.GreaterThan(WGKeptWalk.Least));
            Assert.That(walk.Steps.Count(step => step.Stood >= WGKeptWalk.Kneels), Is.EqualTo(1));
            Assert.That(walk.Steps.Single(step => step.Said != null).Said, Is.EqualTo("We wait here."));
            ent.System<MobStateSystem>().ChangeMobState(viewer, MobState.Dead);
            Assert.That(walk.End, Is.EqualTo(WGWalkEnd.Died));
            Assert.That(walks.Of(viewer), Is.Null);
            Assert.That(WGKeptWalk.Best(ent.GetComponent<WGKeptWalksComponent>(watch.Ground).Now), Is.SameAs(walk));
        });

        // Something stands in their way that wasn't there before.
        await server.WaitPost(() => ent.SpawnAttachedTo("WallSolid", new EntityCoordinates(watch.Ground, (watch.Centre + from + new Vector2(7f, 0f)).Floored() + new Vector2(0.5f, 0.5f))));

        // They come where nobody sees them come, and all eight of them.
        var died = walk.Steps[^1].At;
        await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + from + new Vector2(0f, 20f));
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() => Assert.That(walks.Begin(walk), Is.True));
        var said = new List<EntityUid>();
        await server.WaitPost(() => ent.System<WGChatStyleObserver>().Spoke = line =>
        {
            if (line.Message == "We wait here.")
                said.Add(line.Source);
        });
        var comp = ent.GetComponent<WGKeptWalksComponent>(watch.Ground);
        EntityUid[] Bodies() => comp.Bodies.Where(body => body != null).Select(body => body!.Value).ToArray();
        Assert.That(await watch.Until(() => Bodies().Length == WGKeptWalkSystem.Walkers, 40), Is.True, $"{Bodies().Length} of them have come, {comp.Walked:0} s in.");
        Assert.That(await watch.Until(() => comp.Walked > walk.Seconds() - 1f, (int) (walk.Seconds() + WGCathedralBreath.Length)), Is.True);
        await server.WaitAssertion(() =>
        {
            Assert.That(Bodies().All(body => ent.GetComponent<WGPilgrimComponent>(body).Candle), Is.True, "They carry no candles.");
            Assert.That(comp.Gone, Has.None.True, "Some of them lost their way.");
            Assert.That(said, Is.EqualTo(new[] { Bodies()[0] }), "The first of them says it, once.");
            foreach (var body in Bodies())
            {
                Assert.That((watch.At(body) - died).Length(), Is.LessThan(WGKeptWalkSystem.Walkers * WGKeptWalk.Behind + 3f));
            }
        });

        // One lies down where they died, and gets up again.
        var first = Bodies()[0];
        Assert.That(await watch.Until(() => ent.System<StandingStateSystem>().IsDown(first), 14), Is.True, "Nobody lies down.");
        await server.WaitAssertion(() => Assert.That((watch.At(first) - died).Length(), Is.LessThan(1f)));
        // The last of them have further to go.
        float[] Off() => Bodies().Skip(1).Select(body => (watch.At(body) - died).Length()).ToArray();
        Assert.That(await watch.Until(() => Off().All(off => off is > 0.9f and < 3f), 10), Is.True, $"They don't stand round them: {string.Join(", ", Off())}.");
        Assert.That(await watch.Until(() => comp.Walk == null, 40), Is.True, "It never ends.");
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.System<StandingStateSystem>().IsDown(first), Is.False);
            Assert.That(ent.HasComponent<WGKeptWalkerComponent>(first), Is.False);
            // Staff can take it back.
            ent.System<WGCryptBoxSystem>().Clear(walk.Name);
            Assert.That(walk.Steps.Select(step => step.Said), Has.All.Null);
            ent.System<WGChatStyleObserver>().Spoke = null;
        });
        await pair.CleanReturnAsync();
    }
}
