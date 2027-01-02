#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._FarHorizons.StarSystem;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Choir;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server._WG.Planets;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._WG.Cathedral.Choir;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Planets;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What a player of the Choir can do on the Shard, and nobody else.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralPulpitSystem))]
public sealed class CathedralChoirTest
{
    /// <summary>One of the Choir has pilgrims and a squad of beadles walk with them, no more than there is room for. A visitor has nobody.</summary>
    [Test]
    public async Task TheyLead()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var entMan = server.EntMan;
        var files = entMan.System<WGCathedralProcessionSystem>();
        var garrison = entMan.System<WGCathedralGarrisonSystem>();
        var (viewer, men, squad) = await watch.MeetSquad();
        await server.WaitAssertion(() =>
        {
            Assert.That(garrison.SquadNumber(men[0]), Is.EqualTo(squad));
            entMan.System<WGChoirSystem>().Join(viewer);
            Assert.That(files.Room(viewer), Is.EqualTo(WGCathedralProcessionSystem.File));
            garrison.Lead(squad, viewer, false);
            Assert.That(garrison.Leader(squad), Is.EqualTo(viewer));
            Assert.That(files.Room(viewer), Is.EqualTo(WGCathedralProcessionSystem.File - men.Count));
        });

        // Out on the road from the porch, the squad comes along.
        var from = watch.At(viewer);
        for (var step = 1; step <= 24; step++)
        {
            var at = from * (1f - 0.02f * step);
            await server.WaitPost(() => watch.Put(viewer, at));
            await PlanetFixture.RunWorldSeconds(pair, 0.4f);
        }

        Assert.That(await watch.Until(() => men.All(man => (watch.At(man) - watch.At(viewer)).Length() < 7f), 40), Is.True,
            $"They don't come along: {string.Join("; ", men.Select(man => watch.Doing(man, viewer)))}.");
        await server.WaitAssertion(() =>
        {
            garrison.Dismiss(squad);
            Assert.That(garrison.Leader(squad), Is.Null);
            Assert.That(files.Room(viewer), Is.EqualTo(WGCathedralProcessionSystem.File));

            // Nine pilgrims by the porch, and all of them asked.
            var start = new Vector2(0.5f, -58.5f);
            watch.Put(viewer, start);
            var people = entMan.System<WGTimetableSystem>();
            EntityUid? first = null;
            for (var (i, brought) = (0, 0); i < watch.Table.Table!.Beadles && brought < 9; i++)
            {
                if (watch.Table.Gone[i] || people.Bring((watch.Ground, watch.Table), i, new EntityCoordinates(watch.Ground, watch.Centre + start + new Vector2(brought % 3 - 1f, -2f - brought / 3))) is not { } body)
                    continue;

                first ??= body;
                brought++;
            }

            Assert.That(files.Beckon(viewer, first!.Value, true), Is.EqualTo(WGCathedralProcessionSystem.File), "More go with them than there is room for.");
            Assert.That(files.Beckon(viewer, first.Value, true), Is.Zero);
        });
        for (var step = 1; step <= 24; step++)
        {
            var at = new Vector2(0.5f, -58.5f - 0.6f * step);
            await server.WaitPost(() => watch.Put(viewer, at));
            await PlanetFixture.RunWorldSeconds(pair, 0.35f);
        }

        await PlanetFixture.RunWorldSeconds(pair, 6f);
        await server.WaitAssertion(() =>
        {
            var file = entMan.GetComponent<WGProcessionComponent>(viewer).Followers;
            Assert.That(file, Has.Count.EqualTo(WGCathedralProcessionSystem.File));
            Assert.That(file.Select(one => (watch.At(one) - watch.At(viewer)).Length()), Has.All.LessThan(9f), "They fall behind.");
            Assert.That(file.Select(one => entMan.GetComponent<WGPilgrimComponent>(one).Kneeling), Has.None.True, "They kneel to somebody.");
            Assert.That(files.Covers(viewer), Is.False, "It counts as the Sultan's hymn.");
        });

        // Nobody comes with a stranger.
        await server.WaitAssertion(() =>
        {
            var stranger = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer)));
            var one = entMan.GetComponent<WGProcessionComponent>(viewer).Followers.First();
            Assert.That(files.Beckon(stranger, one, true), Is.Zero);
            entMan.DeleteEntity(stranger);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Once none of its chapels is left anybody can lead them, twelve and no more. When one is taken back they turn round.</summary>
    [Test]
    public async Task AnybodyLeadsOnceItIsQuiet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var entMan = server.EntMan;
        var files = entMan.System<WGCathedralProcessionSystem>();
        var people = entMan.System<WGTimetableSystem>();
        var chapels = entMan.GetComponent<WGCathedralChapelsComponent>(watch.Ground);
        var start = new Vector2(0.5f, -58.5f);
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + start);
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(files.Beckon(viewer, Bring(1), false), Is.Zero, "They go with anybody while it is sung.");
            foreach (var chapel in chapels.Chapels)
                chapel.State = WGChapelState.Broken;
        });
        Assert.That(await watch.Until(() => chapels.Still, (int) WGCathedralBreath.Length + 5), Is.True, "It is sung without a chapel.");
        await server.WaitAssertion(() =>
        {
            Assert.That(files.Beckon(viewer, Bring(14), true), Is.EqualTo(WGCathedralProcessionSystem.WithCrew));
            Assert.That(files.Room(viewer), Is.Zero);
        });
        for (var step = 1; step <= 24; step++)
        {
            var at = start - new Vector2(0f, 0.6f * step);
            await server.WaitPost(() => watch.Put(viewer, at));
            await PlanetFixture.RunWorldSeconds(pair, 0.35f);
        }

        await PlanetFixture.RunWorldSeconds(pair, 6f);
        await server.WaitAssertion(() =>
        {
            var file = entMan.GetComponent<WGProcessionComponent>(viewer).Followers;
            Assert.That(file, Has.Count.EqualTo(WGCathedralProcessionSystem.WithCrew));
            Assert.That(file.Select(one => (watch.At(one) - watch.At(viewer)).Length()), Has.All.LessThan(14f), "They fall behind.");
            var mended = chapels.Chapels[0];
            mended.State = WGChapelState.Stands;
        });
        Assert.That(await watch.Until(() => !entMan.HasComponent<WGLeadsFileComponent>(viewer), (int) WGCathedralBreath.Length + 5), Is.True, "They go on after it with the song back.");
        await pair.CleanReturnAsync();
        return;

        // So many of those who walk the roads, in front of whoever leads them.
        EntityUid Bring(int count)
        {
            var brought = new List<EntityUid>();
            for (var i = 0; i < watch.Table.Table!.Beadles && brought.Count < count; i++)
            {
                if (!watch.Table.Gone[i] && people.Bring((watch.Ground, watch.Table), i, new EntityCoordinates(watch.Ground, watch.Centre + start + new Vector2(brought.Count % 4 - 1.5f, -2f - brought.Count / 4))) is { } body)
                    brought.Add(body);
            }

            Assert.That(brought, Has.Count.EqualTo(count));
            return brought[0];
        }
    }

    /// <summary>Called in, everybody leaves the roads and robes stop hiding visitors. Half the squads search round a place.</summary>
    [Test]
    public async Task CalledInAndSearched()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var tables = watch.Ent.System<WGTimetableSystem>();
        var garrison = watch.Ent.System<WGCathedralGarrisonSystem>();
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + new Vector2(0.5f, -52.5f));
        int Out() => Enumerable.Range(0, watch.Table.Table!.Beadles).Count(line => watch.Table.Bodies[line] is { } body && watch.Ent.EntityExists(body)
            && watch.Ent.GetComponent<TransformComponent>(body).MapUid == watch.Ground);
        Assert.That(await watch.Until(() => Out() >= 3, (int) WGTimetableLine.Turn), Is.True, "Nobody comes by.");
        await server.WaitAssertion(() =>
        {
            tables.CallIn((watch.Ground, watch.Table), watch.Now + TimeSpan.FromMinutes(5));
            Assert.That(tables.CalledIn(watch.Table), Is.True);
        });
        var most = 0;
        await server.WaitPost(() => most = Out());
        Assert.That(await watch.Until(() => Out() == 0, 150), Is.True, $"Of {most} there are {Out()} still about: {string.Join("; ", watch.Table.Bodies.Take(watch.Table.Table!.Beadles)
            .Where(body => body is { } uid && watch.Ent.GetComponent<TransformComponent>(uid).MapUid == watch.Ground).Select(body => watch.Doing(body!.Value, viewer)))}.");

        await server.WaitPost(() => tables.CallIn((watch.Ground, watch.Table), watch.Now));
        Assert.That(await watch.Until(() => Out() >= 2, (int) WGTimetableLine.Turn), Is.True, "They stay in.");

        // Half of those who are free go, and go on from the middle.
        var squads = 0;
        await server.WaitAssertion(() =>
        {
            squads = garrison.Search(watch.Centre + new Vector2(0.5f, -52.5f));
            Assert.That(squads, Is.InRange(1, (watch.Garrison.Squads.Count + 1) / 2));
            Assert.That(watch.Garrison.Squads.Count(squad => squad.Errand?.Search != null), Is.EqualTo(squads));
        });
        Assert.That(await watch.Until(() => watch.Garrison.Squads.Any(squad => squad.Errand?.Search is { Leg: >= 2 }), 180), Is.True, "They stop at the first place.");
        await pair.CleanReturnAsync();
    }

    /// <summary>One sermon in each rising, a prayer that brings the next one nearer, and a plan for it that takes two.</summary>
    [Test]
    public async Task SermonPrayerAndPlan()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        await PlanetFixture.EnableFeature(pair);
        await server.WaitPost(() => server.CfgMan.SetCVar(CavernCVars.Caverns, true));
        var map = await pair.CreateTestMap();
        var worlds = server.System<WGCathedralWorldSystem>();
        Entity<WGCathedralWorldComponent> world = default;
        var ground = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            server.System<StarSystemMapSystem>().SetSystem((map.MapUid, em.EnsureComponent<StarSystemMapComponent>(map.MapUid)), "WGSystemPallor");
            server.System<WGLatticeSystem>().Setup(map.MapUid);
            world = worlds.OpenGate(map.MapUid, new Vector2(110000f, 0f));
            Assert.That(worlds.EnsureGround(world), Is.True);
            ground = em.GetComponent<WGPlanetNetworkComponent>(world.Comp.Network!.Value).GroundMap;
        });
        var centre = em.GetComponent<WGPlanetNetworkComponent>(world.Comp!.Network!.Value).Centre;
        var viewer = await PlanetFixture.AttachViewer(pair, ground, centre + new Vector2(0.5f, 0.5f));
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            var at = new EntityCoordinates(ground, centre + new Vector2(1.5f, 0.5f));
            var pulpitUid = em.SpawnAttachedTo("WGCathedralPulpit", at);
            Entity<WGCathedralPulpitComponent> pulpit = (pulpitUid, em.GetComponent<WGCathedralPulpitComponent>(pulpitUid));
            var tableUid = em.SpawnAttachedTo("WGCathedralChapterTable", at);
            Entity<WGChapterTableComponent> table = (tableUid, em.GetComponent<WGChapterTableComponent>(tableUid));
            var preaches = em.System<WGCathedralPulpitSystem>();
            var plans = em.System<WGChapterTableSystem>();
            var prays = em.System<WGCathedralAltarPrayerSystem>();
            var choir = em.System<WGChoirSystem>();
            var name = worlds.Worlds(world).First().Name;
            var plan = new WGChapterPlan(name, "WGFeastMasks");

            Assert.That(plans.PutForward(table, viewer, plan), Is.False, "A visitor plans it.");
            Assert.That(table.Comp.Proposed, Is.Null);
            choir.Join(viewer);

            // Prayer: nothing for nothing, five minutes for each, and never more than twenty.
            var nave = em.EnsureComponent<WGCathedralNaveComponent>(ground);
            var pews = em.System<WGCathedralPewSystem>();
            for (var i = 0; i < 8; i++)
            {
                var seat = em.SpawnAttachedTo("WGCathedralPew", new EntityCoordinates(ground, centre + new Vector2(i + 3.5f, 3.5f)));
                var pew = em.EnsureComponent<WGCathedralPewComponent>(seat);
                typeof(WGCathedralPewComponent).GetField(nameof(pew.Body))!.SetValue(pew, em.System<SharedContainerSystem>().EnsureContainer<ContainerSlot>(seat, "test-body"));
                nave.Seats.Add(seat);
            }

            Assert.That(prays.Pray(pulpitUid, viewer), Is.EqualTo(TimeSpan.Zero));
            var next = world.Comp.Next;
            Assert.That(pews.Seat((ground, nave), WGPewKind.Old, "A"), Is.Not.Null);
            Assert.That(prays.Pray(pulpitUid, viewer), Is.EqualTo(TimeSpan.Zero), "Those who always sat there count.");
            Assert.That(pews.Seat((ground, nave), WGPewKind.Taken, "Nobody"), Is.Not.Null);
            Assert.That(prays.Brought(), Is.Zero, "Somebody who was never a player counts.");
            Assert.That(pews.Seat((ground, nave), WGPewKind.Taken, "B", played: true), Is.Not.Null);
            Assert.That(prays.Brought(), Is.EqualTo(1));
            Assert.That(prays.Pray(pulpitUid, viewer).TotalMinutes, Is.EqualTo(5).Within(1.3));
            Assert.That(world.Comp.Next, Is.LessThan(next));
            Assert.That(prays.Brought(), Is.Zero, "They count twice.");

            // A body that has been prayed over is worth nothing however often it is lifted out and set down.
            var since = typeof(WGCathedralAltarPrayerSystem).GetField("_prayed", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var body = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, centre + new Vector2(6.5f, 5.5f)));
            em.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            Assert.That(pews.TakeIn(body), Is.False, "Any body at all will do.");
            em.EnsureComponent<WGCathedralVisitorComponent>(body);
            Assert.That(pews.TakeIn((ground, nave), null, body), Is.True);
            since.SetValue(prays, TimeSpan.Zero);
            Assert.That(prays.Brought(), Is.EqualTo(2));
            prays.Pray(pulpitUid, viewer);
            since.SetValue(prays, TimeSpan.Zero);
            Assert.That(prays.Brought(), Is.EqualTo(1), "One body will do for ever.");

            // The plan: one is enough while there is only one, and with two it takes both.
            Assert.That(plans.PutForward(table, viewer, plan), Is.True, "One alone can't settle it.");
            Assert.That(world.Comp.Chosen, Is.Not.Null);
            Assert.That(worlds.Foretell(world), Is.EqualTo(world.Comp.Chosen), "The Cartographer would have it wrong.");
            Assert.That(world.Comp.AskedFor?.Id, Is.EqualTo("WGFeastMasks"));

            Assert.That(preaches.Preach(pulpit, viewer), Is.False, "There is nobody to hear it while the world is under.");
            Rise();
            Assert.That(world.Comp.Feast?.Id, Is.EqualTo("WGFeastMasks"), "It keeps another feast.");
            Assert.That(table.Comp.Plan, Is.EqualTo(default(WGChapterPlan)), "The plan isn't spent.");
            var chosen = worlds.Worlds(world).First(place => place.Name == name).At;
            Assert.That((world.Comp.Spot!.Value - chosen).Length(), Is.LessThan(25000f), "It rises nowhere near the world that was chosen.");

            Assert.That(preaches.Preach(pulpit, viewer), Is.True, "They may not preach.");
            Assert.That(pulpit.Comp.Preacher, Is.EqualTo(viewer));
            Assert.That(preaches.Preach(pulpit, viewer), Is.False, "There are two sermons in one rising.");
            Assert.That(plans.PutForward(table, viewer, plan), Is.False, "It is planned while it is up.");

            // Torn up while it is up, it is the next rising that nobody plans.
            plans.Tear(table, viewer);
            Sink();
            Assert.That(plans.PutForward(table, viewer, plan), Is.False, "It is whole again before it has cost them anything.");
            Rise();
            Sink();
            Assert.That(plans.PutForward(table, viewer, plan), Is.True, "Nobody puts it together.");
            plans.Tear(table, viewer);
            Assert.That(world.Comp.Chosen, Is.Null);
            Assert.That(world.Comp.AskedFor, Is.Null);
            Assert.That(plans.PutForward(table, viewer, plan), Is.False, "A torn chart is still planned on.");
            Rise();
            Sink();

            // Whoever has been told where it rises was told right, unless the Choir settle on a world.
            var told = worlds.Foretell(world);
            Assert.That(told, Is.Not.Null);
            Assert.That(plans.PutForward(table, viewer, new WGChapterPlan(null, "WGFeastMasks")), Is.True);
            Assert.That(world.Comp.Chosen, Is.EqualTo(told), "It rises elsewhere because of a feast.");
            Assert.That(plans.PutForward(table, viewer, plan), Is.True);
            Assert.That(world.Comp.Chosen, Is.Not.EqualTo(told));
            plans.Tear(table, viewer);
            Assert.That(world.Comp.Chosen, Is.Null);
        });
        await pair.CleanReturnAsync();
        return;

        void Rise()
        {
            Assert.That(worlds.TryToll(world, world.Comp.Next), Is.True);
            for (var bell = 1; bell <= 4; bell++)
            {
                worlds.Step(world, world.Comp.Next);
            }

            Assert.That(world.Comp.Phase, Is.EqualTo(WGCathedralPhase.Up));
        }

        void Sink()
        {
            worlds.Step(world, world.Comp.Next);
            worlds.Step(world, world.Comp.Next);
            Assert.That(world.Comp.Phase, Is.EqualTo(WGCathedralPhase.Under));
        }
    }
}
