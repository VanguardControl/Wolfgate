#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client._WG.Cathedral.People;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Lattice;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Lattice;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using ClientEdge = Content.Client._WG.Cathedral.Laws.WGPastTheEdgeSystem;
using ServerEdge = Content.Server._WG.Cathedral.Laws.WGPastTheEdgeSystem;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What is heard on the Shard from past the edge of the screen, and what it does with a visitor's own steps.</summary>
[TestFixture]
[TestOf(typeof(ServerEdge))]
public sealed class CathedralEdgeTest
{
    /// <summary>Clients are told of staves they can't see, before they come down. A pack is called by a name one of its hounds has.</summary>
    [Test]
    public async Task StavesAndNames()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var (viewer, hounds) = await CathedralHoundTest.Meet(watch);
        var edge = client.System<ClientEdge>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var calls = new List<string>();
        await server.WaitPost(() =>
        {
            foreach (var name in hounds.Select(hound => watch.Ent.GetComponent<WGHoundComponent>(hound).Name))
            {
                calls.AddRange(Enumerable.Range(1, 3).Select(way => loc.GetString($"wg-cathedral-hound-called-{way}", ("name", name))));
            }
        });
        Assert.That(calls, Has.None.Contains("wg-cathedral"));
        var heard = new List<string>();
        Assert.That(await watch.Until(() =>
        {
            // They go on, and whoever listens goes along beside them.
            if (hounds.Where(watch.Ent.EntityExists).Select(watch.At).Cast<Vector2?>().FirstOrDefault() is { } at && (at - watch.At(viewer)).Length() > 17f)
                watch.Put(viewer, at + Vector2.Normalize(watch.At(viewer) - at) * 15f);
            watch.News.Forgive(viewer);
            heard.AddRange(edge.Said.Where(words => words.Who == null).Select(words => words.Text));
            return heard.Count > 0;
        }, 60), Is.True, "Nobody ever calls them.");
        Assert.That(heard, Is.SubsetOf(calls));

        // A beadle who walks by, too far off to be seen. Squads that do the same are heard as well.
        var steps = client.System<WGPilgrimStepsSystem>();
        var far = (List<Vector2>) typeof(WGPilgrimStepsSystem).GetField("_far", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(steps)!;
        var told = typeof(WGPilgrimStepsSystem).GetField("_farTap", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var beadle = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            far.Clear();
            var place = CathedralLawsTest.Quiet(watch);
            watch.Put(viewer, place);
            beadle = watch.Ent.SpawnAttachedTo("WGMobPilgrim", new EntityCoordinates(watch.Ground, watch.Centre + place + new Vector2(15f, 0f)));
            watch.Ent.GetComponent<WGPilgrimComponent>(beadle).Stave = true;
        });
        var physics = watch.Ent.System<Robust.Shared.Physics.Systems.SharedPhysicsSystem>();
        var heardOf = false;
        for (var tick = 0; tick < 240 && !heardOf; tick++)
        {
            await server.WaitPost(() =>
            {
                heardOf = far.Exists(at => (at - watch.Centre - watch.At(beadle)).Length() < 1.5f);
                physics.SetLinearVelocity(beadle, new Vector2(0f, tick % 20 < 10 ? 2f : -2f));
            });
            if (!heardOf)
                await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(heardOf, Is.True, "Their taps aren't heard.");
            var tap = (long) told.GetValue(steps)!;
            Assert.That(tap * WGFarStavesEvent.Every - watch.Now.TotalSeconds, Is.InRange(-0.3, 0.6), "They are told of it too late, or for another tap.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>On the stroke a step is louder and carries. With enough Drift in their head somebody's steps wait for the beat, and only here.</summary>
    [Test]
    public async Task TheirOwnSteps()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var place = CathedralLawsTest.Quiet(watch);
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + place);
        var falls = watch.Ent.System<WGFootfallSystem>();
        var sound = new SoundPathSpecifier("/Audio/Effects/Footsteps/asteroid1.ogg");
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 5 and < 40, 80), Is.True);
        await server.WaitAssertion(() =>
        {
            var audio = AudioParams.Default.WithVolume(-10f).WithMaxDistance(8f);
            Assert.That(falls.Holds(viewer, sound, ref audio), Is.False, "A clear head's steps are held back.");
            Assert.That(audio.Volume, Is.EqualTo(-10f));
            watch.Ent.System<WGDriftMindSystem>().Add(viewer, 60f, WGDriftFlavour.Unmooring);
            Assert.That(watch.Ent.GetComponent<WGDriftComponent>(viewer).MindLevel * WGDriftComponent.LevelStep, Is.GreaterThanOrEqualTo(45f));
            Assert.That(falls.Holds(viewer, sound, ref audio), Is.True, "Their steps fall as they like.");
            Assert.That(audio.Volume, Is.EqualTo(-10f));
        });
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) > WGCathedralBreath.Stroke - 2, 80), Is.True);
        for (var tick = 0; tick < 120 && !WGCathedralBreath.Held(WGCathedralBreath.At(watch.Now)); tick++)
        {
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            var audio = AudioParams.Default.WithVolume(-10f).WithMaxDistance(8f);
            Assert.That(falls.Holds(viewer, sound, ref audio), Is.False);
            Assert.That(audio.Volume, Is.EqualTo(-4f).Within(0.01f), "On the stroke it is as quiet as ever.");
            Assert.That(audio.MaxDistance, Is.EqualTo(14f));
        });
        await pair.CleanReturnAsync();
    }
}
