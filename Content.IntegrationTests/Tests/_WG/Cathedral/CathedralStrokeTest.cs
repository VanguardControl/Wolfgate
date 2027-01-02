#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Numob;
using Content.Server._WG.Planets.Hop;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Rotation;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What a visitor can do without a fight: stand through a stroke, hand something over, get in somebody's way; and what becomes of the dead.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralStrokeSystem))]
public sealed class CathedralStrokeTest
{
    /// <summary>One of the Shard's people who has lost their place, stands where they are put and thinks nothing.</summary>
    internal static EntityUid Stand(CathedralNewsTest.Watch watch, Vector2 at, bool beadle = false)
    {
        var people = watch.Ent.System<WGTimetableSystem>();
        var pilgrims = watch.Table.Table!.Beadles;
        var lines = beadle ? Enumerable.Range(pilgrims, WGCathedralTimetable.SquadSize * watch.Table.Mustered) : Enumerable.Range(0, pilgrims);
        var line = lines.First(one => !watch.Table.Gone[one] && watch.Table.Bodies[one] == null);
        var uid = people.Bring((watch.Ground, watch.Table), line, new EntityCoordinates(watch.Ground, watch.Centre + at))!.Value;
        var walker = watch.Ent.GetComponent<WGTimetableWalkerComponent>(uid);
        people.Lose((uid, walker));
        people.Trouble((uid, walker), TimeSpan.FromMinutes(10));
        watch.Ent.System<HTNSystem>().SetHTNEnabled((uid, watch.Ent.GetComponent<HTNComponent>(uid)), false);
        return uid;
    }

    /// <summary>Runs until so many seconds into the breath.</summary>
    internal static async Task Until(CathedralNewsTest.Watch watch, double into)
    {
        var wait = 0.0;
        await watch.Pair.Server.WaitPost(() => wait = (into - WGCathedralBreath.At(watch.Now) + WGCathedralBreath.Length) % WGCathedralBreath.Length);
        await PlanetFixture.RunWorldSeconds(watch.Pair, (float) wait);
    }

    private static void Hurt(CathedralNewsTest.Watch watch, EntityUid whom, EntityUid by, int amount = 5)
    {
        var blunt = watch.Pair.Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
        watch.Ent.System<DamageableSystem>().TryChangeDamage(whom, new DamageSpecifier(blunt, amount), ignoreResistances: true, origin: by);
    }

    /// <summary>On the stroke a word counts as a step does, once. Whoever stands through it is thought the better of, and one who is hurt ends it for those near.</summary>
    [Test]
    public async Task WhatItCosts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var stroke = watch.Ent.System<WGCathedralStrokeSystem>();
        var spot = Vector2.Zero;
        await server.WaitPost(() => spot = CathedralLawsTest.Quiet(watch));
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + spot);
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        EntityUid near = default, hurt = default, far = default;
        await server.WaitPost(() =>
        {
            watch.Ent.System<SharedGodmodeSystem>().EnableGodmode(viewer);
            near = Stand(watch, spot + new Vector2(0f, 3f));
            hurt = Stand(watch, spot + new Vector2(0f, -4f));
            far = Stand(watch, spot + new Vector2(0f, -4f - WGCathedralStrokeSystem.Breaks - 3f));
        });

        await Until(watch, WGCathedralBreath.Stroke + 1);
        await server.WaitAssertion(() =>
        {
            Assert.That(stroke.Held, Is.True);
            watch.News.Put(near, viewer, 0f);
            watch.Speak(viewer, "Is anybody there");
            Assert.That(watch.News.Suspicion(near, viewer), Is.EqualTo(WGSuspicion.OnTheStroke).Within(0.1f), "A word isn't as good as a step.");
            watch.Speak(viewer, "Anybody at all");
            Assert.That(watch.News.Suspicion(near, viewer), Is.EqualTo(WGSuspicion.OnTheStroke).Within(0.1f), "It counts twice.");
        });

        // The next one they stand through.
        await Until(watch, 5);
        await Until(watch, WGCathedralBreath.Length - 0.6);
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer).Stroke, Is.Not.EqualTo(WGCathedralBreath.Count(watch.Now)), "They are taken to have moved.");
            watch.News.Put(near, viewer, 29f);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1.6f);
        await server.WaitAssertion(() => Assert.That(watch.News.Suspicion(near, viewer), Is.InRange(5f, 29f + WGSuspicion.StoodStill), "Nobody thinks the better of them."));

        // Rung by hand, a second before the nave's own clock turns: it is one stroke all the same, and what happened in it stays so.
        await Until(watch, WGCathedralNave.Third * 2 - WGCathedralBreath.Lasts - 1);
        EntityUid statue = default;
        await server.WaitPost(() =>
        {
            watch.Put(viewer, spot);
            watch.Transform.SetWorldRotation(viewer, Angle.Zero);
            statue = watch.Ent.SpawnAttachedTo("WGCathedralStrokeWatcherLeft", new EntityCoordinates(watch.Ground, watch.Centre + spot + new Vector2(0f, 1.2f)));
            stroke.Ring();
        });
        await PlanetFixture.RunWorldSeconds(pair, 0.4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Ent.GetComponent<WGStrokeWatcherComponent>(statue).Struck, Is.True, "Nobody is struck from behind.");
            Assert.That(stroke.HeldAt(near), Is.True);
            Hurt(watch, hurt, viewer);
            Assert.That(stroke.HeldAt(near), Is.False);
        });
        await Until(watch, WGCathedralNave.Third * 2 - WGCathedralBreath.Lasts + 1);
        await server.WaitAssertion(() =>
        {
            Assert.That(stroke.Held && WGCathedralNave.Held(watch.Now), Is.True, "The two don't overlap.");
            Assert.That(stroke.HeldAt(near), Is.False, "They stand still again beside somebody who was struck.");
            Assert.That(watch.Ent.GetComponent<WGStrokeWatcherComponent>(statue).Struck, Is.True, "It could strike twice in one stroke.");
            watch.Ent.DeleteEntity(statue);
            watch.Put(viewer, spot);
        });

        await Until(watch, WGCathedralBreath.Stroke + 1);
        await server.WaitAssertion(() =>
        {
            Assert.That(new[] { near, hurt, far }.Select(stroke.HeldAt), Has.All.True);
            Hurt(watch, hurt, viewer);
            Assert.That(stroke.HeldAt(hurt), Is.False, "They stand there and are struck.");
            Assert.That(stroke.HeldAt(near), Is.False, "Those beside them stand and look on.");
            Assert.That(stroke.HeldAt(far), Is.True, "All the world knows of it.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 0.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Ent.HasComponent<WGHeldComponent>(near), Is.False);
            Assert.That(watch.Ent.HasComponent<WGHeldComponent>(far), Is.True);
        });

        await Until(watch, WGCathedralBreath.Stroke + 1);
        await server.WaitAssertion(() => Assert.That(stroke.HeldAt(near), Is.True, "They never stand still again."));
        await pair.CleanReturnAsync();
    }

    /// <summary>They take one thing from each visitor. A runner who is given something forgets, and one who is stood in front of gives up.</summary>
    [Test]
    public async Task GivenAndStopped()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 5);
        var ent = watch.Ent;
        var hands = ent.System<SharedHandsSystem>();
        var spot = Vector2.Zero;
        await server.WaitPost(() => spot = CathedralLawsTest.Quiet(watch));
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + spot);
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await Until(watch, 5);
        EntityUid first = default, second = default, blocked = default;
        await server.WaitAssertion(() =>
        {
            var visitor = ent.GetComponent<WGCathedralVisitorComponent>(viewer);
            first = Stand(watch, spot + new Vector2(0f, 1.5f));
            watch.News.Put(first, viewer, 45f);
            var candle = Offer(first, "Candle");
            Assert.That(hands.EnumerateHeld(first), Does.Contain(candle), "They don't take it.");
            Assert.That(watch.News.Suspicion(first, viewer), Is.EqualTo(5f).Within(0.1f));
            var other = Offer(first, "Candle");
            Assert.That(hands.EnumerateHeld(first), Does.Not.Contain(other), "They take whatever they are given.");

            // Of a stack they take one, and one who was on the way to tell forgets it.
            second = Stand(watch, spot + new Vector2(1.5f, 0f));
            watch.News.Raise(second, (viewer, visitor), WGSuspicion.Most);
            Assert.That(ent.HasComponent<WGRunnerComponent>(second), Is.True, "They don't run.");
            var cash = Offer(second, "SpaceCash10");
            Assert.That(ent.GetComponent<StackComponent>(cash).Count, Is.EqualTo(9));
            Assert.That(hands.EnumerateHeld(second).Any(held => ent.TryGetComponent(held, out StackComponent? one) && one.Count == 1), Is.True);
            Assert.That(watch.News.Suspicion(second, viewer), Is.Zero);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.HasComponent<WGRunnerComponent>(second), Is.False, "They run on.");
            blocked = Stand(watch, spot + new Vector2(-1.5f, 0f));
            ent.System<HTNSystem>().SetHTNEnabled((blocked, ent.GetComponent<HTNComponent>(blocked)), true);
            watch.News.Raise(blocked, (viewer, ent.GetComponent<WGCathedralVisitorComponent>(viewer)), WGSuspicion.Most);
            Assert.That(ent.HasComponent<WGRunnerComponent>(blocked), Is.True, "They don't run.");
        });

        // In front of them, whichever way they turn to get by.
        var stopped = false;
        for (var tick = 0; tick < 240 && !stopped; tick++)
        {
            await server.WaitPost(() =>
            {
                watch.Put(viewer, watch.At(blocked) + watch.Transform.GetWorldRotation(blocked).ToWorldVec() * 0.9f);
                stopped = ent.HasComponent<WGShakenComponent>(blocked);
            });
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(stopped, Is.True, "They get by.");
            Assert.That(ent.HasComponent<WGRunnerComponent>(blocked), Is.False);
            Assert.That(ent.GetComponent<WGPilgrimComponent>(blocked).Kneeling, Is.True, "They don't sit down.");
        });
        var sat = Vector2.Zero;
        await server.WaitPost(() => sat = watch.At(blocked));
        await PlanetFixture.RunWorldSeconds(pair, 4f);
        await server.WaitAssertion(() =>
        {
            Assert.That((watch.At(blocked) - sat).Length(), Is.LessThan(0.3f), "They get up and go on.");
            // Once they are struck it is over with sitting there.
            Hurt(watch, blocked, viewer);
            Assert.That(ent.HasComponent<WGShakenComponent>(blocked), Is.False);
            Assert.That(ent.GetComponent<WGPilgrimComponent>(blocked).Kneeling, Is.False);
        });
        await pair.CleanReturnAsync();
        return;

        EntityUid Offer(EntityUid mob, string proto)
        {
            var item = ent.SpawnAttachedTo(proto, new EntityCoordinates(watch.Ground, watch.Centre + spot));
            var offer = new MobOfferEvent(mob, viewer, item);
            ent.EventBus.RaiseEvent(EventSource.Local, ref offer);
            Assert.That(offer.Handled, Is.True, "They look at it and that is all.");
            return item;
        }
    }

    /// <summary>
    /// One of theirs who is down is found, once, and whoever is nearest is taken to have done it. The stroke ends it, and it is known whose doing it was. A visitor's
    /// body is laid straight. A ship by a road is heard.
    /// </summary>
    [Test]
    public async Task TheDead()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var ent = watch.Ent;
        var mobs = ent.System<MobStateSystem>();
        var straight = ent.System<WGLaidStraightSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var spot = Vector2.Zero;
        await server.WaitPost(() => spot = CathedralLawsTest.Quiet(watch));
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + spot);
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await Until(watch, 5);
        EntityUid dead = default, finds = default;
        await server.WaitPost(() =>
        {
            dead = Stand(watch, spot + new Vector2(0f, 7f));
            for (var i = 0; i < 6; i++)
            {
                Hurt(watch, dead, viewer, 100);
            }
        });
        Assert.That(await watch.Until(() => mobs.IsCritical(dead), 10), Is.True, "They don't go down.");
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitPost(() => finds = Stand(watch, spot + new Vector2(0f, 4f)));
        Assert.That(await watch.Until(() => watch.News.Suspicion(finds, viewer) > WGSuspicion.Stranger, 4), Is.True, "Nobody wonders who did it.");
        await server.WaitPost(() => watch.News.Put(finds, viewer, 0f));
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() => Assert.That(watch.News.Suspicion(finds, viewer), Is.LessThan(WGSuspicion.Settled), "They find them again and again."));
        await Until(watch, WGCathedralBreath.Stroke + 0.5);
        await server.WaitAssertion(() => Assert.That(mobs.IsDead(dead), Is.True, "They lie there and breathe."));
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.News.Suspicion(finds, viewer), Is.LessThan(WGSuspicion.Settled), "They find them again as soon as they are dead.");

            // A laser names the gun as whose doing it is, and what somebody dies of names nobody.
            var held = ent.SpawnAttachedTo("Pen", new EntityCoordinates(watch.Ground, watch.Centre + spot));
            Assert.That(ent.System<SharedHandsSystem>().TryPickupAnyHand(viewer, held), Is.True);
            var faces = ent.System<WGCathedralFacesSystem>();
            for (var i = 1; i < WGFaceTally.Known / WGFaceTally.Pilgrim; i++)
            {
                Assert.That(faces.Worst(), Is.Empty);
                var down = Stand(watch, spot + new Vector2(3f + i, -3f));
                Hurt(watch, down, held);
                mobs.ChangeMobState(down, MobState.Critical);
                straight.StopTheirBreath();
                Assert.That(mobs.IsDead(down), Is.True);
                ent.DeleteEntity(down);
            }

            Assert.That(faces.Worst(), Is.EqualTo(new[] { ent.GetComponent<MetaDataComponent>(viewer).EntityName }), "Nobody knows who did it.");
        });

        // Across the world from there nobody looks.
        EntityUid lies = default;
        await server.WaitAssertion(() =>
        {
            lies = ent.SpawnAttachedTo("MobHuman", new EntityCoordinates(watch.Ground, watch.Centre - spot + new Vector2(0.3f, 0.2f)));
            straight.SeeToThem();
            Assert.That(ent.HasComponent<WGLaidStraightComponent>(lies), Is.False, "They are laid out alive.");
            mobs.ChangeMobState(lies, MobState.Dead);
            straight.SeeToThem();
            Assert.That(ent.TryGetComponent(lies, out WGLaidStraightComponent? laid), Is.True, "They lie as they fell.");
            // The head is toward the church.
            Assert.That(laid!.Turned.Degrees, Is.EqualTo(-spot.X > 0f ? 90 : 270).Within(0.1));
            Assert.That(ent.GetComponent<RotationVisualsComponent>(lies).HorizontalRotation, Is.EqualTo(laid.Turned));
            var lying = watch.Transform.GetWorldPosition(lies);
            Assert.That((lying - lying.Floored() - new Vector2(0.5f, 0.5f)).Length(), Is.LessThan(0.01f), "They aren't laid in the middle of the tile.");
            var text = ent.System<ExamineSystemShared>().GetExamineText(lies, viewer).ToString();
            Assert.That(text, Does.Contain(loc.GetString("wg-cathedral-laid-straight")));
            mobs.ChangeMobState(lies, MobState.Alive);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.HasComponent<WGLaidStraightComponent>(lies), Is.False, "They get up and are still laid out.");
            ent.DeleteEntity(lies);
        });

        // In a field nobody hears a ship set down. Beside a road they do.
        var map = MapId.Nullspace;
        var road = Vector2.Zero;
        await server.WaitPost(() =>
        {
            map = ent.GetComponent<TransformComponent>(watch.Ground).MapID;
            var plan = ent.GetComponent<Content.Server._WG.Cathedral.Land.WGCathedralLandComponent>(watch.Ground).Plan!;
            road = plan.Roads.SelectMany(way => way.Line).Where(at => at.Length() is > 80f and < 110f).MaxBy(at => plan.Chapels.Min(chapel => (chapel.Centre - at).Length()));
        });
        var ship = await PlanetFixture.BuildHull(pair, map, watch.Centre + road);
        await server.WaitAssertion(() =>
        {
            watch.Garrison.Noise.Clear();
            Lands();
            Assert.That(watch.Garrison.Noise, Is.Empty, "A ship with nobody aboard is heard.");
            watch.Transform.SetCoordinates(viewer, new EntityCoordinates(ship, new Vector2(4.5f, 4.5f)));
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            watch.Garrison.Noise.Clear();
            Lands();
            Assert.That(watch.Garrison.Noise.Values.Sum(noise => noise.Amount), Is.EqualTo(10f).Within(0.1f), "Nobody hears her.");
        });
        await pair.CleanReturnAsync();
        return;

        void Lands()
        {
            var landed = new WGPlanetHopCompletedEvent(ship, watch.Ground);
            ent.EventBus.RaiseEvent(EventSource.Local, ref landed);
        }
    }
}
