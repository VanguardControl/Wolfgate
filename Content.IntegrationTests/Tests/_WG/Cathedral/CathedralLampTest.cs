#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Steeple;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The lamps by the roads: who puts them out, who comes to light them, and what a road is like without them.</summary>
[TestFixture]
[TestOf(typeof(WGRoadLampSystem))]
public sealed class CathedralLampTest
{
    private static WGRoadLampsComponent Lamps(CathedralNewsTest.Watch watch) => watch.Ent.GetComponent<WGRoadLampsComponent>(watch.Ground);

    private static bool Out(CathedralNewsTest.Watch watch, EntityUid lamp) => watch.Ent.GetComponent<WGHandLampComponent>(lamp).Out;

    private static void Set(CathedralNewsTest.Watch watch, IEnumerable<EntityUid> lamps, bool lit)
    {
        foreach (var lamp in lamps)
        {
            watch.Ent.System<WGRoadLampSystem>().Set((lamp, watch.Ent.GetComponent<WGHandLampComponent>(lamp)), lit);
        }
    }

    /// <summary>Four in a row make a stretch of road dark. Something comes up there for whoever is in the dark, and for nobody else.</summary>
    [Test]
    public async Task PutOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var ent = watch.Ent;
        var system = ent.System<WGRoadLampSystem>();
        var interaction = ent.System<SharedInteractionSystem>();
        var hands = ent.System<SharedHandsSystem>();
        var plan = ent.GetComponent<WGCathedralLandComponent>(watch.Ground).Plan!;
        var road = Lamps(watch).Roads[0];
        var row = road.Row.Select(one => one.Lamp).ToArray();
        var beside = Vector2.Zero;
        await server.WaitAssertion(() =>
        {
            foreach (var one in Lamps(watch).Roads)
            {
                Assert.That(one.Row, Has.Count.EqualTo(one.Road.Lamps.Length), $"Not every lamp of road {one.Road.Index} is there.");
            }

            Assert.That(Lamps(watch).Roads.Sum(one => one.Row.Count + one.Others.Count),
                Is.EqualTo(plan.Fittings.Count(one => one.Kind == WGCathedralFitting.Lamp)), "There are lamps nobody looks after.");
            Assert.That(row, Has.Length.GreaterThanOrEqualTo(WGRoadLampSystem.InARow));
            beside = watch.At(row[1]) + new Vector2(0.9f, 0f);
        });

        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + beside);
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitPost(() =>
        {
            ent.System<SharedGodmodeSystem>().EnableGodmode(viewer);
            interaction.InteractHand(viewer, row[1]);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(watch, row[1]), Is.True, "It can't be put out by hand.");
            Assert.That(road.Since, Is.Not.Null);
            Assert.That(system.IsDark(beside), Is.False, "One lamp makes a road dark.");
        });

        // Any flame lights it again.
        EntityUid pole = default;
        await server.WaitAssertion(() =>
        {
            pole = ent.SpawnAttachedTo("WGChandlerPole", new EntityCoordinates(watch.Ground, watch.Centre + beside));
            Assert.That(hands.TryPickupAnyHand(viewer, pole), Is.True);
            interaction.InteractUsing(viewer, pole, row[1], ent.GetComponent<TransformComponent>(row[1]).Coordinates);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Out(watch, row[1]), Is.False, "It can't be lit.");
            Assert.That(road.Since, Is.Null);

            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            ent.System<DamageableSystem>().TryChangeDamage(row[0], new DamageSpecifier(blunt, 20), ignoreResistances: true);
            Assert.That(Out(watch, row[0]), Is.True, "It burns on with its glass broken.");
            Assert.That(road.Since, Is.Null, "Somebody would come to light a broken lamp.");
            interaction.InteractUsing(viewer, pole, row[0], ent.GetComponent<TransformComponent>(row[0]).Coordinates);
            Set(watch, row.Skip(1).Take(WGRoadLampSystem.InARow - 1), false);
            Assert.That(system.IsDark(beside), Is.True, "Four in a row aren't dark.");
            Assert.That(system.IsDark(watch.At(row[1]) * 3f), Is.False, "The dark goes on where there is no road.");
            // Never indoors, or it would have to come out through every door on the way.
            var hole = typeof(WGRoadLampSystem).GetMethod("Hole", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var others = new List<(EntityUid, Vector2)> { (viewer, watch.At(viewer)) };
            var (sky, over) = ((watch.Ground, ent.GetComponent<MapGridComponent>(watch.Ground), ent.GetComponent<RoofComponent>(watch.Ground)), ent.System<SharedRoofSystem>());
            var holes = Enumerable.Range(0, 200).Select(_ => (Vector2?) hole.Invoke(system, new object[] { watch.Ground, road, watch.Centre, others })).OfType<Vector2>().ToList();
            Assert.That(holes, Has.Count.GreaterThan(20));
            Assert.That(holes.Where(at => over.IsRooved(sky, (watch.Centre + at).Floored())), Is.Empty, "It comes up in a house.");

            // Not in a minute and a half: now.
            Assert.That(road.Stirs, Is.GreaterThan(watch.Now + TimeSpan.FromSeconds(60)));
            road.Stirs = watch.Now;
        });

        EntityUid? came = null;
        var fallen = 0;
        await server.WaitPost(() => fallen = Missing());
        Assert.That(await watch.Until(() =>
        {
            came = ent.AllEntities<WGOutOfTheDarkComponent>().Select(one => (EntityUid?) one.Owner).FirstOrDefault();
            return came != null;
        }, 6), Is.True, "Nothing comes.");
        await server.WaitAssertion(() =>
        {
            Assert.That((watch.At(came!.Value) - watch.At(viewer)).Length(), Is.InRange(10f, 30f));
            Assert.That(Missing(), Is.EqualTo(fallen + 1), "It is nobody who was there before.");
            Assert.That(road.Stirs, Is.GreaterThan(watch.Now + TimeSpan.FromSeconds(100)), "Another comes at once.");
        });

        Assert.That(await watch.Until(() => ent.GetComponentOrNull<MobSensesComponent>(came)?.Hostile == viewer
                                            && (watch.At(came!.Value) - watch.At(viewer)).Length() < 9f, 40), Is.True, "It doesn't find them.");

        // With one lamp lit it is a road like any other.
        await server.WaitPost(() => Set(watch, new[] { row[2] }, true));
        Assert.That(await watch.Until(() => ent.GetComponentOrNull<MobSensesComponent>(came)?.Hostile == null, 5), Is.True, "It goes for them in the light.");
        await server.WaitPost(() => watch.Put(viewer, -watch.At(row[2])));
        Assert.That(await watch.Until(() => !ent.EntityExists(came), 5), Is.True, "It stays with the lamps lit and nobody there.");
        await pair.CleanReturnAsync();
        return;

        int Missing() => Enumerable.Range(watch.Table.Table!.Beadles, watch.Table.Mustered * WGCathedralTimetable.SquadSize).Count(line => watch.Table.Gone[line]);
    }

    /// <summary>A squad whose round leads into the dark stands before it until the round comes back. When the hand lies over the road somebody lights it.</summary>
    [Test]
    public async Task Rounds()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 5);
        var ent = watch.Ent;
        var roads = Lamps(watch).Roads;
        var (squad, road, wait) = (-1, roads[0], 0);
        await server.WaitAssertion(() =>
        {
            foreach (var one in roads)
            {
                Set(watch, one.Row.Select(lamp => lamp.Lamp), false);
                // Nobody is to come and light them yet.
                one.Since = watch.Now + TimeSpan.FromHours(1);
                Assert.That(one.Dark, Has.Count.EqualTo(1));
            }

            // Whoever is the next in a whole turn to come to the edge of one of them. The chapels' squads stand at their doors most of the time.
            for (wait = 3; wait < WGTimetableLine.Turn && squad < 0; wait++)
            {
                for (var one = roads.Length + 1; one < watch.Table.Mustered && squad < 0; one++)
                {
                    foreach (var dark in roads)
                    {
                        if (!Inside(dark, one, 1, 9f) && !Inside(dark, one, wait - 1, 2.5f) && Inside(dark, one, wait + 2, 2.5f))
                            (squad, road) = (one, dark);
                    }
                }
            }

            Assert.That(squad, Is.Positive, "No squad ever comes that way.");

            // Had something landed just there, they would be off the road by then, and have to stop all the same.
            var then = watch.Now + TimeSpan.FromSeconds(wait + 2);
            var place = WGTimetableSystem.OnRound(watch.Table, squad, then);
            var ship = new WGGroundedShip(Matrix3x2.CreateTranslation(-place), Box2.CenteredAround(Vector2.Zero, new Vector2(10f, 10f)));
            SetTable(WGTimetableBuilder.Round(ent.GetComponent<WGCathedralLandComponent>(watch.Ground).Plan!, watch.Table.Drawn!, new[] { ship }));
            Assert.That((WGTimetableSystem.OnRound(watch.Table, squad, then) - place).Length(), Is.GreaterThan(4f), "They don't go round it.");
            Assert.That(WGTimetableSystem.OnRound(watch.Table, squad, then, drawn: true), Is.EqualTo(place));
        });

        await PlanetFixture.RunWorldSeconds(pair, wait + 4);
        var stands = Vector2.Zero;
        await server.WaitAssertion(() =>
        {
            Assert.That(WGTimetableSystem.WaitsAt(watch.Table, squad), Is.Not.Null, "They walk on into the dark.");
            SetTable(watch.Table.Drawn!);
            stands = Place();
            Assert.That(ent.System<WGTimetableSystem>().Where(watch.Table, watch.Table.Table!.LineOf(squad), watch.Now).Doing, Is.EqualTo(WGDoing.Stand));
            Assert.That(ent.System<WGRoadLampSystem>().IsDark(WGTimetableSystem.OnRound(watch.Table, squad, watch.Now)), Is.True);
        });
        Assert.That(await watch.Until(() => WGTimetableSystem.WaitsAt(watch.Table, squad) == null, 260), Is.True, "They never go on.");
        await server.WaitAssertion(() =>
        {
            Assert.That((Place() - stands).Length(), Is.LessThan(7f), "They are somewhere else at once.");
            Assert.That(Inside(road, squad, 0, 2.5f), Is.False);
            // As if it had been so for the whole of a turn.
            road.Since = watch.Now - TimeSpan.FromSeconds(WGCathedralBreath.Length * 8);
        });

        Assert.That(await watch.Until(() => road.Lighter != null, 3), Is.True, "Nobody comes to light them.");
        EntityUid lighter = default;
        await server.WaitAssertion(() =>
        {
            lighter = road.Lighter!.Value;
            Assert.That(ent.System<SharedHandsSystem>().EnumerateHeld(lighter).Any(ent.HasComponent<WGChandlerPoleComponent>), Is.True, "They have nothing to light them with.");
            Assert.That(ent.GetComponent<WGPilgrimComponent>(lighter).EyesOpen, Is.True);
        });

        // Given something in the middle of it they sit down, and leave the rest. Whoever has a staff as well puts the pole down for it.
        Assert.That(await watch.Until(() => road.Row.Any(one => !Out(watch, one.Lamp)), 30), Is.True, "They light nothing.");
        await server.WaitAssertion(() =>
        {
            var hands = ent.System<SharedHandsSystem>();
            var at = ent.GetComponent<TransformComponent>(lighter).Coordinates;
            if (hands.TryGetEmptyHand(lighter, out _))
                Assert.That(hands.TryPickupAnyHand(lighter, ent.SpawnAttachedTo("WGPilgrimStaff", at), checkActionBlocker: false), Is.True);
            var pole = hands.EnumerateHeld(lighter).Single(ent.HasComponent<WGChandlerPoleComponent>);

            var candle = ent.SpawnAttachedTo("Candle", at);
            var offer = new MobOfferEvent(lighter, lighter, candle);
            ent.EventBus.RaiseEvent(EventSource.Local, ref offer);
            Assert.That(offer.Handled, Is.True, "They don't take it.");
            Assert.That(hands.EnumerateHeld(lighter), Does.Contain(candle));
            Assert.That(ent.GetComponent<TransformComponent>(pole).ParentUid, Is.EqualTo(watch.Ground), "They keep hold of the pole.");
            Assert.That(ent.HasComponent<WGCathedralRemainsComponent>(pole), Is.True, "It would lie there for good.");
            Assert.That(ent.GetComponent<WGPilgrimComponent>(lighter).Kneeling, Is.True, "They go on with it.");
        });
        var left = 0;
        await server.WaitPost(() => left = road.Row.Count(one => Out(watch, one.Lamp)));
        await PlanetFixture.RunWorldSeconds(pair, 12f);
        await server.WaitAssertion(() =>
        {
            Assert.That(road.Row.Count(one => Out(watch, one.Lamp)), Is.EqualTo(left), "They go on with it.");
            // They have sat there long enough.
            typeof(WGRoadLighterComponent).GetField(nameof(WGRoadLighterComponent.Sits))!.SetValue(ent.GetComponent<WGRoadLighterComponent>(lighter), (TimeSpan?) watch.Now);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.HasComponent<WGRoadLighterComponent>(lighter), Is.False);
            Assert.That(ent.HasComponent<WGTimetableWalkerComponent>(lighter), Is.True, "They have no line to go back to.");
            Assert.That(road.Lighter, Is.Null);
            road.Since = watch.Now - TimeSpan.FromSeconds(WGCathedralBreath.Length * 8);
        });
        Assert.That(await watch.Until(() => road.Row.All(one => !Out(watch, one.Lamp)), 60), Is.True, "They leave some of them.");
        Assert.That(await watch.Until(() => road.Lighter == null, 3), Is.True);
        await server.WaitAssertion(() => Assert.That(road.Dark, Is.Empty));
        await pair.CleanReturnAsync();
        return;

        void SetTable(WGCathedralTimetable table) => typeof(WGTimetableComponent).GetField(nameof(WGTimetableComponent.Table))!.SetValue(watch.Table, table);

        Vector2 Place() => ent.System<WGTimetableSystem>().Where(watch.Table, watch.Table.Table!.LineOf(squad), watch.Now).At;

        bool Inside(WGLitRoad dark, int one, int seconds, float within)
        {
            var at = WGTimetableSystem.OnRound(watch.Table, one, watch.Now + TimeSpan.FromSeconds(seconds));
            var (from, to) = dark.Dark[0];
            return Enumerable.Range(from, to - from + 1).Any(i => (dark.Road.Line[i] - at).Length() < within);
        }
    }
}
