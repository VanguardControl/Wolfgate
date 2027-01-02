#nullable enable
using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Music;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Numob;
using Content.Server.Instruments;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.Audio.Midi;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Midi;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What the Shard makes of what a crew brings: the lamp of what they ride, one they put down, one of them who is an animal, and a tune.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralLightSystem))]
public sealed class CathedralBroughtTest
{
    /// <summary>The lamp of what somebody rides or sits in goes over with the bell, and so does one that lies there. Where the song doesn't carry each is its own again.</summary>
    [Test]
    public async Task EveryLampGoesOver()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        await CathedralTestGround.NewTurn(pair, 50);
        var em = watch.Ent;
        var points = em.System<PointLightSystem>();
        var at = watch.Centre + CathedralLawsTest.Quiet(watch);
        var rider = await PlanetFixture.AttachViewer(pair, watch.Ground, at);
        var other = (await server.AddDummySessions(1)).Single();
        EntityUid bike = default, car = default, left = default, icon = default;
        await server.WaitAssertion(() =>
        {
            em.System<SharedGodmodeSystem>().EnableGodmode(rider);
            left = Lit("FlashlightLantern", 0f);
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(rider, left), Is.True, "Test setup: they can't hold it.");
            car = Lit("WGNpcTargetTestVehicle", -3f);
            var driver = em.SpawnAttachedTo("MobHuman", Beside(-1.5f));
            server.PlayerMan.SetAttachedEntity(other, driver);
            Assert.That(em.System<VehicleInteriorSystem>().TryNpcEnter(car, driver), Is.True, "Test setup: the door doesn't open.");
        });
        Assert.That(await watch.Until(() => em.HasComponent<WGCathedralVisitorComponent>(car) && em.HasComponent<WGAgreedLightComponent>(left), 10), Is.True,
            "Test setup: they never got in.");
        await server.WaitAssertion(() =>
        {
            Assert.That(em.System<SharedHandsSystem>().TryDrop(rider, left), Is.True, "Test setup: they can't put it down.");
            bike = Lit("VehicleATV", 2f);
            Assert.That(em.System<SharedBuckleSystem>().TryBuckle(rider, rider, bike), Is.True, "Test setup: they can't get on.");
            // They have been there for three bells.
            foreach (var one in new[] { rider, car })
            {
                typeof(WGCathedralVisitorComponent).GetField(nameof(WGCathedralVisitorComponent.Came))!
                    .SetValue(em.GetComponent<WGCathedralVisitorComponent>(one), watch.Now - TimeSpan.FromMinutes(6));
            }
        });
        Assert.That(await watch.Until(() => em.System<WGCathedralLightSystem>().Agrees(rider), 40), Is.True, "Nothing ever goes over.");
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(Colour(bike), Is.EqualTo(WGAgreedLightComponent.Amber), "Not the lamp of what they ride.");
            Assert.That(Colour(car), Is.EqualTo(WGAgreedLightComponent.Amber), "Not the lamp of what they sit in.");
            Assert.That(Colour(left), Is.EqualTo(WGAgreedLightComponent.Amber), "Not the lamp that lies there.");
        }));

        await server.WaitPost(() => icon = CathedralTestGround.Icon(em, Beside(4f)));
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() =>
        {
            foreach (var one in new[] { bike, car, left })
            {
                Assert.That(Colour(one), Is.Not.EqualTo(WGAgreedLightComponent.Amber), $"The song carries to {em.ToPrettyString(one)}.");
            }

            em.DeleteEntity(icon);
            em.System<SharedMapSystem>().CreateMap(out var elsewhere);
            watch.Transform.SetMapCoordinates(left, new MapCoordinates(Vector2.Zero, elsewhere));
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<WGAgreedLightComponent>(left), Is.False, "It is still one of theirs off the world."));
        await pair.CleanReturnAsync();
        return;

        Color Colour(EntityUid uid) => em.GetComponent<PointLightComponent>(uid).Color;

        EntityCoordinates Beside(float off) => new(watch.Ground, at + new Vector2(off, 0f));

        EntityUid Lit(string proto, float off)
        {
            var uid = em.SpawnAttachedTo(proto, Beside(off));
            points.EnsureLight(uid);
            points.SetEnabled(uid, true);
            return uid;
        }
    }

    /// <summary>Nobody asks a player who is an animal who walks, or minds how it goes and what it says, until it hurts somebody.</summary>
    [Test]
    public async Task NobodyAsksADog()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var em = watch.Ent;
        var (person, men, squad) = await watch.MeetSquad();
        EntityUid dog = default;
        await server.WaitPost(() =>
        {
            dog = em.SpawnAttachedTo("MobCorgi", em.GetComponent<TransformComponent>(person).Coordinates);
            em.System<SharedGodmodeSystem>().EnableGodmode(dog);
            server.PlayerMan.SetAttachedEntity(pair.Player!, dog);
            em.DeleteEntity(person);
        });
        var ran = false;
        for (var second = 0; second < 8; second++)
        {
            await server.WaitPost(() =>
            {
                CathedralTestGround.Hold(em, dog, new Vector2(second % 2 == 0 ? 1f : -1f, 0f));
                watch.Speak(dog, "Woof!");
            });
            await PlanetFixture.RunWorldSeconds(pair, 0.5f);
            await server.WaitPost(() => ran |= watch.News.Gait(dog) == WGConduct.Runs);
            await PlanetFixture.RunWorldSeconds(pair, 0.5f);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(ran, Is.True, "Test setup: it never runs.");
            Assert.That(em.HasComponent<WGCathedralVisitorComponent>(dog), Is.True, "Test setup: it isn't there for them.");
            Assert.That(watch.Garrison.Squads[squad].Question, Is.Null, "They ask a dog who walks.");
            Assert.That(men.Select(man => watch.News.Suspicion(man, dog)), Has.All.Zero, "They mind what a dog does.");
            em.System<DamageableSystem>().TryChangeDamage(men[0], new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Piercing"), 5), origin: dog);
            Assert.That(watch.News.Suspicion(men[0], dog), Is.GreaterThanOrEqualTo(WGSuspicion.Hunted), "It can bite them.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Beadles who wonder about somebody and have come to hear them play stay for the end, and only then ask who walks.</summary>
    [Test]
    public async Task TheyHearItOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        // The test client has no folder of sound fonts to look in, and nobody to play to.
        await client.WaitPost(() =>
        {
            var midi = client.ResolveDependency<IMidiManager>();
            midi.GetType().GetField("_failedInitialize", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(midi, true);
        });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var em = watch.Ent;
        var (viewer, men, squad) = await watch.MeetSquad();
        EntityUid guitar = default;
        await server.WaitPost(() =>
        {
            em.System<SharedGodmodeSystem>().EnableGodmode(viewer);
            guitar = em.SpawnAttachedTo("AcousticGuitarInstrument", em.GetComponent<TransformComponent>(viewer).Coordinates);
        });
        uint tick = 0;
        for (var second = 0; second < 10 && !Listens(); second++)
        {
            await Play();
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(Listens(), Is.True, "Test setup: none of them comes to listen.");
            var man = men.First(em.HasComponent<WGListeningComponent>);
            Assert.That(watch.Garrison.Squads[squad].Question, Is.Null, "Test setup: they have asked already.");
            watch.News.Put(man, viewer, WGSuspicion.Stranger + 1f);
            em.System<WGCathedralGarrisonSystem>().Notices(man, viewer, WGSuspicion.Stranger + 1f);
            Assert.That(watch.Garrison.Squads[squad].Order, Is.Not.Null, "Test setup: they don't wonder.");
        });
        // One that ends on the bell is well ended, and there is nothing to ask. This one goes on past it.
        for (var second = 0; second < 4 || WGCathedralBreath.At(watch.Now) is > 60 or < 2; second++)
        {
            await Play();
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(Listens(), Is.True, "They don't stay for the end.");
            Assert.That(men.Where(em.HasComponent<WGListeningComponent>).Select(em.System<MobCommandSystem>().MayFight), Has.All.False, "They would join a fight.");
            Assert.That(watch.Garrison.Squads[squad].Question, Is.Null, "They ask while it plays.");
        });
        // They think that it is coming round again, and wait for it where they stand.
        var strays = 0f;
        Assert.That(await watch.Until(() =>
        {
            foreach (var man in men)
            {
                if (em.TryGetComponent<WGListeningComponent>(man, out var listening) && listening.There)
                    strays = Math.Max(strays, (watch.At(man) - watch.At(viewer)).Length());
            }

            return !Listens();
        }, (int) WGCathedralBreath.Length * 2), Is.True, "They never stop listening.");
        Assert.That(strays, Is.LessThan(6f), "They walk about while they listen.");
        Assert.That(await watch.Until(() => watch.Garrison.Squads[squad].Question != null, 10), Is.True, "They never ask.");
        await pair.CleanReturnAsync();
        return;

        bool Listens() => men.Any(em.HasComponent<WGListeningComponent>);

        // Two notes in a second.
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
                    em.EventBus.RaiseEvent(EventSource.Local, ref played);
                });
                await PlanetFixture.RunWorldSeconds(pair, 0.5f);
            }
        }
    }
}
