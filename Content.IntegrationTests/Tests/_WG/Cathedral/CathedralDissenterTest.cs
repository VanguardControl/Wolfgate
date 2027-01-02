#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Lattice;
using Content.Server._WG.Strangers;
using Content.Server.Database;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Lattice;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Station.Components;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The people of the Shard who are awake: where they hide, whom they follow and who takes them back.</summary>
[TestFixture]
[TestOf(typeof(WGDissenterSystem))]
[TestOf(typeof(WGExchangeSystem))]
public sealed class CathedralDissenterTest
{
    [Test]
    public async Task TheyWantOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var watch = await CathedralNewsTest.Build(pair, 5);
        var server = pair.Server;
        var ent = server.EntMan;
        var transform = watch.Transform;
        var dissenters = ent.System<WGDissenterSystem>();
        var land = ent.GetComponent<WGCathedralLandComponent>(watch.Ground);
        var below = land.Below!.Value;

        // Somebody in soot, with their eyes open, behind a shelf that is a door, in every passage; and a sign on the floor outside.
        EntityUid who = default, shelf = default;
        Vector2 outside = default;
        await server.WaitAssertion(() =>
        {
            var rooms = land.Plan!.CryptSites.Where(site => site.Kind == WGCathedralSiteKind.Hide).ToList();
            var hides = ent.GetComponent<WGHidesComponent>(watch.Ground).Hides.Where(hide => !hide.Road).ToList();
            Assert.That(rooms, Is.Not.Empty, "Nobody hides anywhere.");
            Assert.That(hides, Has.Count.EqualTo(rooms.Count));

            // One by the road has no room to sit in, and no box to tell anybody of.
            Assert.That(server.ProtoMan.Index<EntityPrototype>("WGMobDissenterRoad").TryComp<WGStrangerComponent>(out var road, ent.ComponentFactory), Is.True);
            Assert.That(server.ProtoMan.Index(road!.Dialogue).Nodes.Keys, Has.Some.EqualTo("way").And.None.EqualTo("box"));
            Assert.That(ent.AllEntities<WGLooseShelfComponent>().Count(), Is.EqualTo(rooms.Count));
            foreach (var hide in hides)
            {
                Assert.That(ent.HasComponent<WGInHidingComponent>(hide.Who), Is.True);
                Assert.That(ent.GetComponent<WGPilgrimComponent>(hide.Who!.Value).EyesOpen, Is.True);
                Assert.That(ent.System<InventorySystem>().TryGetSlotEntity(hide.Who.Value, "outerClothing", out var robe), Is.True);
                Assert.That(ent.GetComponent<MetaDataComponent>(robe!.Value).EntityPrototype!.ID, Is.EqualTo("WGCathedralRobeSoot"));
            }

            var signs = ent.EntityQuery<MetaDataComponent, TransformComponent>().Where(one => one.Item2.MapUid == below).Select(one => one.Item1.EntityPrototype?.ID).ToList();
            Assert.That(signs.Count(id => id == "WGCathedralMarkSafe"), Is.EqualTo(rooms.Count));
            Assert.That(signs.Count(id => id == "WGCathedralMarkArrow"), Is.GreaterThanOrEqualTo(rooms.Count));
            who = hides[0].Who!.Value;
            shelf = ent.AllEntities<WGLooseShelfComponent>().MinBy(one => (transform.GetWorldPosition(one) - transform.GetWorldPosition(who)).Length());
            var room = rooms.MinBy(site => (land.Origin + site.Heart - transform.GetWorldPosition(who)).Length());
            outside = transform.GetWorldPosition(shelf) + (Vector2) WGCathedralPlanner.Turn(Vector2i.Down, room!.Quarter) * 1.5f;
        });

        var viewer = await PlanetFixture.AttachViewer(pair, below, outside);
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() => Assert.That(ent.System<SharedDoorSystem>().TryOpen(shelf, user: viewer), Is.True, "It won't move."));
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<DoorComponent>(shelf).State, Is.EqualTo(DoorState.Open));
            foreach (var node in new[] { "way", "held", "box" })
            {
                Assert.That(Ask(node), Is.Not.Null.And.Not.Empty.And.Not.Contains("wg-cathedral"), node);
            }

            Ask("come");
        });

        // They come along, out of the room and down the passage.
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dissenters.IsAwake(who), Is.True);
            Assert.That(ent.HasComponent<WGStrangerComponent>(who), Is.False);
            Assert.That(dissenters.Leader(who), Is.EqualTo(viewer), "They stay where they are.");
        });
        Assert.That(await watch.Until(() => (transform.GetWorldPosition(who) - outside).Length() < 3f, 15), Is.True, $"They never came out: {watch.Doing(who, viewer)}");

        // Up a stair after whoever took it.
        var stair = land.Plan!.WaysDown.MinBy(way => (land.Origin + way.Tile - outside).Length());
        await server.WaitPost(() => transform.SetCoordinates(viewer, new EntityCoordinates(below, land.Origin + stair.Tile + (Vector2) (stair.Tile - stair.Exit) + new Vector2(0.5f))));
        Assert.That(await watch.Until(() => (transform.GetWorldPosition(who) - transform.GetWorldPosition(viewer)).Length() < 4f, 90), Is.True,
            $"They don't come to the stair at {land.Origin + stair.Tile - watch.Centre}: {watch.Doing(who, viewer)}");
        await server.WaitPost(() => transform.SetCoordinates(viewer, new EntityCoordinates(watch.Ground, land.Origin + stair.Exit + new Vector2(0.5f))));
        Assert.That(await watch.Until(() => ent.GetComponent<TransformComponent>(who).MapUid == watch.Ground, 15), Is.True, $"They stay below: {Along(who)}{watch.Doing(who, viewer)}");
        await server.WaitAssertion(() =>
        {
            Assert.That(dissenters.Leader(who), Is.EqualTo(viewer));

            // Anybody with a knife can leave a sign of their own, and no two of them lie on top of each other.
            var knife = ent.SpawnAttachedTo("KitchenKnife", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(ent.System<SharedHandsSystem>().TryPickupAnyHand(viewer, knife), Is.True);
            var signs = ent.System<SharedVerbSystem>().GetLocalVerbs(knife, viewer, typeof(InteractionVerb)).Where(verb => verb.Category?.Text == server.ResolveDependency<ILocalizationManager>().GetString("wg-cathedral-mark-verb")).ToList();
            Assert.That(signs.Select(verb => verb.Text), Is.Unique.And.Exactly(WGCathedralMarkSystem.Signs.Length).Items.And.None.Contains("wg-cathedral"));
            var marks = ent.System<WGCathedralMarkSystem>();
            for (var sign = 0; sign < WGCathedralMarkSystem.Signs.Length; sign++)
            {
                var made = marks.Scratch(viewer, sign);
                Assert.That(made, Is.Not.Null, WGCathedralMarkSystem.Signs[sign]);
                Assert.That(ent.GetComponent<WGCathedralMarkComponent>(made!.Value).By, Is.EqualTo(viewer));
                Assert.That(marks.Scratch(viewer, sign), Is.Null, "There is one there already.");
                ent.DeleteEntity(made);
            }
        });

        // A beadle who sees them comes for them. He has nothing against whoever leads them.
        var (other, men, _) = await watch.MeetSquad();
        await server.WaitPost(() =>
        {
            ent.EnsureComponent<WGChoirMemberComponent>(other);
            dissenters.Follow(who, other);
            transform.SetCoordinates(who, new EntityCoordinates(watch.Ground, transform.GetWorldPosition(men[0]) + Vector2.Normalize(watch.At(other) - watch.At(men[0])) * 3f));
        });
        Assert.That(await watch.Until(() => ent.HasComponent<WGTakenBackComponent>(who), 25), Is.True, $"Nobody takes them back: {watch.Doing(men[0], who)}");
        await server.WaitAssertion(() =>
        {
            Assert.That(dissenters.IsAwake(who), Is.False);
            Assert.That(ent.GetComponent<WGPilgrimComponent>(who).EyesOpen, Is.False);
        });
        await pair.CleanReturnAsync();

        string Along(EntityUid uid)
        {
            var along = ent.GetComponentOrNull<WGGoesAlongComponent>(uid);
            return along == null
                ? "goes with nobody. "
                : $"{(along.Going ? "going" : "not going")}, since {along.Waits}, now {watch.Now}, {string.Join(", ", along.Way.Select(way => $"from {way.In} to {way.Out}"))}, last {along.Last}. ";
        }

        string? Ask(string node)
        {
            var told = new WGStrangerNodeEvent(viewer, node, null!);
            ent.EventBus.RaiseLocalEvent(who, ref told);
            return told.Line;
        }
    }

    [Test]
    public async Task ForSomebodyElse()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var watch = await CathedralNewsTest.Build(pair, 6);
        var server = pair.Server;
        var ent = server.EntMan;
        var transform = watch.Transform;
        var exchange = ent.System<WGExchangeSystem>();
        var dissenters = ent.System<WGDissenterSystem>();
        var land = ent.GetComponent<WGCathedralLandComponent>(watch.Ground);
        var db = server.ResolveDependency<IServerDbManager>();
        const string lost = "Ida Homeward";
        await db.SetCathedralFateAsync(lost, 1, WGFate.Fell, "test");

        // A ship stands where ships do.
        var landing = land.Origin + (Vector2) Field(land.Plan!);
        var ship = await PlanetFixture.BuildLander(pair, ent.GetComponent<TransformComponent>(watch.Ground).MapID, landing - new Vector2(3.5f, 4.5f));
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, landing + new Vector2(0f, 20f));

        // Whoever says that they are who is missing is asked, and if they say yes somebody gets up at the next bell.
        Vector2? grave = null;
        Assert.That(await watch.Until(() => ent.TryGetComponent(viewer, out WGPlaceKeptComponent? place) && place.Name.Length > 0 && ent.System<WGOpenGraveSystem>().TryGetKept(viewer, out grave), 15), Is.True,
            "No place is kept for them, or no grave.");
        await server.WaitAssertion(() =>
        {
            exchange.Take(viewer, "wg-cathedral-kept-said");
            Assert.That(ent.HasComponent<WGChoirOfferComponent>(viewer), Is.True, "Nobody asks them.");
        });
        // With nobody to see it that is from the grave with their name on it, unless it is right beside the ship.
        await server.WaitPost(() =>
        {
            ent.System<WGChoirSystem>().Join(viewer);
            transform.SetCoordinates(viewer, new EntityCoordinates(watch.Ground, watch.Centre - Vector2.Normalize(grave!.Value - watch.Centre) * 60f));
        });
        Assert.That(await watch.Until(() => ent.AllEntities<WGExchangedComponent>().Any(), (int) WGCathedralBreath.Length + 5), Is.True, "Nobody gets up.");
        await server.WaitAssertion(() =>
        {
            var rose = transform.GetWorldPosition(ent.AllEntities<WGExchangedComponent>().Single());
            Assert.That((rose - grave!.Value).Length() < 1f || (grave.Value - transform.GetWorldPosition(ship)).Length() < 14f, Is.True,
                $"They get up at {rose - watch.Centre}, and theirs is at {grave.Value - watch.Centre}.");
            foreach (var one in ent.AllEntities<WGExchangedComponent>().ToList())
            {
                ent.DeleteEntity(one);
            }
        });

        // Whoever it is walks to the ship, and stands before her airlock. After 100 s they would be put there.
        viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, landing + new Vector2(0f, 20f));
        EntityUid freed = default;
        await server.WaitAssertion(() =>
        {
            var body = exchange.Rise("Homeward", lost, ship);
            Assert.That(body, Is.Not.Null, "There is no grave to get up from.");
            freed = body!.Value;
            Assert.That((transform.GetWorldPosition(freed) - landing).Length(), Is.GreaterThan(10f));
            Assert.That(ent.GetComponent<MetaDataComponent>(freed).EntityName, Is.EqualTo(lost));
        });
        var airlock = Vector2.Zero;
        await server.WaitPost(() => airlock = ent.EntityQuery<DoorComponent, TransformComponent>().Where(one => one.Item2.GridUid == ship).Select(one => transform.GetWorldPosition(one.Item2)).First());
        Assert.That(await watch.Until(() => (transform.GetWorldPosition(freed) - airlock).Length() < 3.6f && transform.GetWorldPosition(freed).Y < airlock.Y, 80), Is.True,
            $"They never get to her: {watch.At(freed)}, she is at {airlock - watch.Centre}. {watch.Doing(freed, viewer)}");

        // There they wait, however long nobody comes.
        await PlanetFixture.RunWorldSeconds(pair, 12f);
        await server.WaitAssertion(() => Assert.That((transform.GetWorldPosition(freed) - airlock).Length(), Is.LessThan(3.6f), $"They stroll off: {watch.Doing(freed, viewer)}, she is at {airlock - watch.Centre}"));

        // Somebody who is aboard already asks from there.
        EntityUid early = default;
        await server.WaitPost(() => early = exchange.Rise("Early", string.Empty, ship)!.Value);
        Assert.That(await watch.Until(() => ent.HasComponent<WGLongWalkComponent>(early), 10), Is.True, $"They never set out: {watch.Doing(early, viewer)}");
        await server.WaitPost(() =>
        {
            transform.SetCoordinates(early, new EntityCoordinates(ship, new Vector2(3.5f, 3.5f)));
            transform.SetCoordinates(viewer, new EntityCoordinates(ship, new Vector2(3.5f, 5.5f)));
        });
        Assert.That(await watch.Until(() => ent.GetComponent<WGExchangedComponent>(early).Asked != null, 20), Is.True, $"They don't ask aboard: {watch.Doing(early, viewer)}");
        await server.WaitPost(() => ent.DeleteEntity(early));

        // They ask whoever comes. Anything that is said to them is yes.
        await server.WaitPost(() => transform.SetCoordinates(viewer, new EntityCoordinates(watch.Ground, transform.GetWorldPosition(freed) + Vector2.Normalize(transform.GetWorldPosition(freed) - airlock) * 2f)));
        Assert.That(await watch.Until(() => ent.GetComponent<WGExchangedComponent>(freed).Asked != null, 20), Is.True,
            $"They never ask: {watch.Doing(freed, viewer)}, she is at {airlock - watch.Centre}, and the visitor at {watch.At(viewer)} is {ent.GetComponent<MobStateComponent>(viewer).CurrentState}.");
        await server.WaitPost(() => watch.Speak(viewer, "There is."));
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() => Assert.That(dissenters.Leader(freed), Is.EqualTo(viewer)));

        // Aboard, by the door, out again and back in.
        for (var time = 0; time < 2; time++)
        {
            await Go(time == 0 ? watch.Ground : ship, airlock + new Vector2(0f, time == 0 ? -1.5f : 1.5f));
            await Go(watch.Ground, airlock + new Vector2(0f, -1.5f));
            Assert.That(await watch.Until(() => ent.GetComponent<TransformComponent>(freed).GridUid == watch.Ground && (transform.GetWorldPosition(freed) - airlock).Length() < 5f, 20), Is.True,
                $"They don't stay by the ship, time {time}: {watch.Doing(freed, viewer)}, aboard {ent.GetComponent<TransformComponent>(freed).GridUid == ship}, she is at {airlock - watch.Centre}, and the visitor at {watch.At(viewer)}");
            await Go(ship, airlock + new Vector2(0f, 1.5f));
            await Go(ship, airlock + new Vector2(0f, 4f));
            Assert.That(await watch.Until(() => ent.GetComponent<TransformComponent>(freed).GridUid == ship, 20), Is.True, $"They stay outside: {watch.Doing(freed, viewer)}");
        }

        // At a station they are home, and the name is off the Wall.
        await server.WaitPost(() =>
        {
            var maps = ent.System<SharedMapSystem>();
            maps.CreateMap(out var id);
            var station = maps.CreateGridEntity(id);
            maps.SetTile(station, Vector2i.Zero, new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId));
            ent.EnsureComponent<StationMemberComponent>(station);
            transform.SetCoordinates(freed, new EntityCoordinates(station, new Vector2(0.5f, 0.5f)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() => Assert.That(ent.GetComponent<WGDissenterComponent>(freed).Ashore, Is.Not.Null, "They never come home."));
        for (var attempt = 0; attempt < 3000 && await db.HasCathedralNameAsync(lost); attempt++)
        {
            await Task.Delay(20);
            await pair.RunTicksSync(1);
        }

        Assert.That(await db.HasCathedralNameAsync(lost), Is.False, "They are still on the Wall.");

        // Lost again, they are on it again.
        await db.SetCathedralFateAsync(lost, 2, WGFate.Fell, "test");
        Assert.That(await db.HasCathedralNameAsync(lost), Is.True);
        await db.SetCathedralHomeAsync(lost);
        await pair.CleanReturnAsync();

        async Task Go(EntityUid grid, Vector2 at)
        {
            await server.WaitPost(() => transform.SetCoordinates(viewer, transform.ToCoordinates(grid, new MapCoordinates(at, ent.GetComponent<TransformComponent>(ship).MapID))));
            await PlanetFixture.RunWorldSeconds(pair, 0.5f);
        }
    }

    /// <summary>Takes away whatever stands about in a field: the odd tree.</summary>
    internal static void Mow(IEntityManager ent, EntityUid ground, Vector2i middle)
    {
        var grid = ent.GetComponent<MapGridComponent>(ground);
        var things = new List<EntityUid>();
        for (var x = -10; x <= 10; x++)
        for (var y = -10; y <= 10; y++)
        {
            things.AddRange(Standing(middle + new Vector2i(x, y)));
        }

        foreach (var thing in things)
        {
            ent.DeleteEntity(thing);
        }

        IEnumerable<EntityUid> Standing(Vector2i tile)
        {
            var standing = ent.System<SharedMapSystem>().GetAnchoredEntities(ground, grid, tile);
            while (standing.MoveNext(out var thing))
                yield return thing.Value;
        }
    }

    /// <summary>Somewhere out in the fields where nothing stands, large enough for a small ship and those who come to her.</summary>

    internal static Vector2i Field(WGCathedralPlan plan)
    {
        for (var turn = 0; turn < 60; turn++)
        for (var out_ = 75; out_ < 100; out_ += 5)
        {
            var at = (Vector2i) (new Angle(turn * Math.Tau / 60).ToVec() * out_);
            if (Enumerable.Range(-9, 19).All(x => Enumerable.Range(-10, 21).All(y => !plan.Cells.ContainsKey(at + new Vector2i(x, y)))))
                return at;
        }

        Assert.Fail("There is no field.");
        return default;
    }
}
