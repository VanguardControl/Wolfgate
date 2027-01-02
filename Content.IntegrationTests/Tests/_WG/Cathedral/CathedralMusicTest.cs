using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Music;
using Content.Server._WG.Cathedral.News;
using Content.Server.Instruments;
using Content.Shared._WG.Boombox;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Music;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Robust.Client.Audio.Midi;
using Robust.Shared.Audio.Midi;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>Playing music gathers listeners, ending on the bell counts as a good end, and it plays again across the world.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralMusicSystem))]
public sealed class CathedralMusicTest
{
    [Test]
    public async Task TheyComeAndListen()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        // The test client has no folder of sound fonts to look in, and nobody to play to.
        await pair.Client.WaitPost(() =>
        {
            var midi = pair.Client.ResolveDependency<IMidiManager>();
            midi.GetType().GetField("_failedInitialize", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(midi, true);
        });
        var watch = await CathedralNewsTest.Build(pair, 3);
        var server = pair.Server;
        var ent = server.EntMan;
        var land = ent.GetComponent<WGCathedralLandComponent>(watch.Ground);
        var layer = ent.GetComponent<WGCathedralLayerComponent>(watch.Ground);
        var from = land.Origin + (Vector2) CathedralDissenterTest.Field(land.Plan!) - watch.Centre;
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + from);
        Assert.That(await watch.Until(() => ent.HasComponent<WGCathedralVisitorComponent>(viewer), 10), Is.True);

        // It ends off the bell: they stand there until it, and then look.
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 5 and < 30, 80), Is.True);
        var pilgrims = new List<EntityUid>();
        EntityUid guitar = default;
        await server.WaitPost(() =>
        {
            // They are out in the cold for minutes, and a scream is heard as well as a tune.
            ent.System<SharedGodmodeSystem>().EnableGodmode(viewer);
            CathedralDissenterTest.Mow(ent, watch.Ground, land.Origin + CathedralDissenterTest.Field(land.Plan!));
            guitar = ent.SpawnAttachedTo("AcousticGuitarInstrument", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            for (var i = 0; i < 4; i++)
            {
                pilgrims.Add(ent.SpawnAttachedTo("WGMobPilgrim", new EntityCoordinates(watch.Ground, watch.Centre + from + new Angle(i * 1.5f).ToVec() * 8f)));
            }
        });

        uint tick = 0;
        for (var second = 0; second < 12; second++)
        {
            await Play();
        }

        var place = Vector2.Zero;
        await server.WaitAssertion(() =>
        {
            // Whoever else comes by may listen as well.
            Assert.That(Listening(), Is.SupersetOf(pilgrims), string.Join("\n", pilgrims.Select(one => watch.Doing(one, viewer))));
            foreach (var one in pilgrims)
            {
                Assert.That((watch.At(one) - watch.At(viewer)).Length(), Is.InRange(2.2f, 5.5f), watch.Doing(one, viewer));
                Assert.That(ent.GetComponent<WGPilgrimComponent>(one).EyesOpen, Is.False);
            }

            // They hear nothing else.
            watch.News.Heard(viewer, WGSuspicion.Word, WGSuspicion.StrokeReach);
            Assert.That(pilgrims.Select(one => watch.News.Suspicion(one, viewer)), Has.All.Zero);
            place = watch.At(viewer);
        });
        await PlanetFixture.RunWorldSeconds(pair, 4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Listening(), Is.SupersetOf(pilgrims), "They don't wait for the rest of it.");
            Assert.That(ent.GetComponent<WGMusicianComponent>(viewer).Waits, Is.Not.Null);
            Assert.That(ent.System<WGCathedralHintSystem>().Knows(viewer, WGCathedralHint.Tune), Is.True, "They aren't told what is waited for.");
        });
        Assert.That(await watch.Until(() => !Listening().Any(), (int) WGCathedralBreath.Length + 5), Is.True, "They never stop waiting.");
        await server.WaitAssertion(() =>
        {
            Assert.That(pilgrims.Select(one => watch.News.Suspicion(one, viewer)), Has.All.GreaterThan(25f));
            Assert.That(pilgrims.Select(one => ent.GetComponent<WGPilgrimComponent>(one).EyesOpen), Has.All.True);
        });

        // A breath after it was played it is played across the world, by nobody.
        await server.WaitAssertion(() =>
        {
            var echo = ent.GetComponent<WGCathedralMusicComponent>(watch.Ground).Echoes.Single();
            Assert.That((echo.At + place).Length(), Is.LessThan(1f));
            Assert.That((watch.At(echo.Instrument) + place).Length(), Is.LessThan(1f));
            Assert.That(ent.GetComponent<InstrumentComponent>(echo.Instrument).InstrumentProgram, Is.EqualTo(ent.GetComponent<InstrumentComponent>(guitar).InstrumentProgram));
        });
        Assert.That(await watch.Until(() => ent.GetComponent<WGCathedralMusicComponent>(watch.Ground).Echoes.All(echo => echo.Playing), 40), Is.True, "Nobody plays it again.");
        Assert.That(await watch.Until(() => ent.GetComponent<WGCathedralMusicComponent>(watch.Ground).Echoes.Count == 0, 40), Is.True, "It is played for ever.");

        // Those who know it don't come again. Others do, and one that ends on the bell is well ended.
        var fresh = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            foreach (var one in pilgrims)
            {
                watch.News.Put(one, viewer, 0f);
            }
        });
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 50 and < 60, 80), Is.True);
        await server.WaitPost(() =>
        {
            for (var i = 0; i < 2; i++)
            {
                fresh.Add(ent.SpawnAttachedTo("WGMobPilgrim", new EntityCoordinates(watch.Ground, watch.Centre + from + new Angle(i * 3f + 0.7f).ToVec() * 7f)));
                watch.News.Put(fresh[i], viewer, 25f);
            }
        });
        while (!WGCathedralBreath.Held(WGCathedralBreath.At(watch.Now)))
        {
            await Play();
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(Listening(), Is.SupersetOf(fresh), string.Join("\n", fresh.Select(one => watch.Doing(one, viewer))));
            Assert.That(Listening().Intersect(pilgrims), Is.Empty, "They come for one they know.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Listening(), Is.Empty, "They wait for more of it.");
            Assert.That(fresh.Select(one => watch.News.Suspicion(one, viewer)), Has.All.LessThan(5f));
            // Minutes near somebody, awake: with fewer organs than others they need no air.
            Assert.That(pilgrims.Concat(fresh).Where(one => !ent.System<MobStateSystem>().IsAlive(one)), Is.Empty, "They don't last.");
        });
        await pair.CleanReturnAsync();

        IEnumerable<EntityUid> Listening() => ent.AllEntities<WGListeningComponent>().Where(one => one.Comp.To == viewer).Select(one => one.Owner);

        // Two notes in a second, the second of them let go of.
        async Task Play()
        {
            for (var half = 0; half < 2; half++)
            {
                await server.WaitPost(() =>
                {
                    tick += 500;
                    var played = new WGNotesPlayedEvent(guitar, viewer, new[]
                    {
                        RobustMidiEvent.NoteOn(0, (byte) (60 + tick / 500 % 7), 90, tick),
                        RobustMidiEvent.NoteOff(0, (byte) (60 + tick / 500 % 7), tick + 300),
                    });
                    ent.EventBus.RaiseEvent(EventSource.Local, ref played);
                });
                await PlanetFixture.RunWorldSeconds(pair, 0.5f);
            }
        }
    }

    /// <summary>A boombox is a noise until the bell, and after it sings with everyone until it is off the world, or beside the Sultan's hymn.</summary>
    [Test]
    public async Task ItSingsAlong()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var watch = await CathedralNewsTest.Build(pair, 3);
        var server = pair.Server;
        var ent = server.EntMan;
        var land = ent.GetComponent<WGCathedralLandComponent>(watch.Ground);
        var map = await pair.CreateTestMap();
        EntityUid box = default, icon = default;
        await server.WaitAssertion(() =>
        {
            box = ent.SpawnAttachedTo("WGBoombox", new EntityCoordinates(watch.Ground, land.Origin + (Vector2) CathedralDissenterTest.Field(land.Plan!)));
            var comp = ent.GetComponent<WGBoomboxComponent>(box);
            comp.Links.Add(new WGBoomboxLink { Id = 1, Url = "https://example.org/a.ogg", Label = "a" });
            Hold();
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            var comp = ent.GetComponent<WGBoomboxComponent>(box);
            Assert.That(comp.Held, Is.True);
            Assert.That(comp.Links, Has.Count.EqualTo(1), "The queue went on.");
            Assert.That(ent.HasComponent<WGAgreedSpeakerComponent>(box), Is.True);
            comp.Links.Clear();
            icon = CathedralTestGround.Icon(ent, ent.GetComponent<TransformComponent>(box).Coordinates);
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            IsLetGo("It sings with them where the song doesn't carry.");
            ent.DeleteEntity(icon);
            Hold();
            watch.Transform.SetCoordinates(box, map.GridCoords);
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() => IsLetGo("It sings with them off the world."));
        await pair.CleanReturnAsync();
        return;

        void Hold()
        {
            ent.System<Content.Server._WG.Boombox.WGBoomboxSystem>().Hold((box, ent.GetComponent<WGBoomboxComponent>(box)));
            ent.EnsureComponent<WGAgreedSpeakerComponent>(box);
        }

        void IsLetGo(string or)
        {
            Assert.That(ent.GetComponent<WGBoomboxComponent>(box).Held, Is.False, or);
            Assert.That(ent.HasComponent<WGAgreedSpeakerComponent>(box), Is.False, or);
        }
    }
}
