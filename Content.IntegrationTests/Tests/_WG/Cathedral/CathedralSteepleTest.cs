#nullable enable
using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._FarHorizons.StarSystem;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Returned;
using Content.Server._WG.Cathedral.Steeple;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server._WG.Planets;
using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Returned;
using Content.Shared._WG.Cathedral.Steeple;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Planets;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The steeple in a world that has risen: its candles, the Chandler, its stairs, its harbour and its ninth seat.</summary>
[TestFixture]
[TestOf(typeof(WGChandlerSystem))]
[TestOf(typeof(WGSteepleSystem))]
public sealed class CathedralSteepleTest
{
    private sealed record Place(TestPair Pair, Entity<WGCathedralWorldComponent> World, Entity<WGCathedralLandComponent> Ground, WGSteepleComponent Steeple)
    {
        public IEntityManager Ent => Pair.Server.EntMan;
        public TimeSpan Now => Pair.Server.ResolveDependency<IGameTiming>().CurTime;
        public SharedTransformSystem Transform => Ent.System<SharedTransformSystem>();
        public WGChandlerComponent? Chandler => Ent.GetComponentOrNull<WGChandlerComponent>(Steeple.Chandler);

        /// <summary>Half a second at a time until something is so, for at most so long.</summary>
        public async Task<bool> Until(Func<bool> so, float seconds)
        {
            for (var waited = 0f; waited < seconds; waited += 0.5f)
            {
                var done = false;
                await Pair.Server.WaitPost(() => done = so());
                if (done)
                    return true;

                await PlanetFixture.RunWorldSeconds(Pair, 0.5f);
            }

            return false;
        }

        /// <summary>Which candles are lit, going by what stands there.</summary>
        public int[] Lit()
        {
            return Steeple.Places.Select((place, index) => (place, index)).Where(one => one.place.Uid is { } uid && Ent.EntityExists(uid)
                && Ent.HasComponent<PointLightComponent>(uid)).Select(one => one.index + 1).ToArray();
        }
    }

    /// <summary>Opens the Shard's gate, has its world made as a rise would, and hangs it in a sector as of now.</summary>
    private static async Task<Place> Rise(TestPair pair)
    {
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        await PlanetFixture.EnableFeature(pair);
        var map = await pair.CreateTestMap();
        var worlds = server.System<WGCathedralWorldSystem>();
        Entity<WGCathedralWorldComponent> world = default;
        EntityUid ground = default;
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
            server.CfgMan.SetCVar(PlanetCVars.Preload, true);
            server.CfgMan.SetCVar(PlanetCVars.Radius, CathedralWorldTest.Radius);
            server.CfgMan.SetCVar(CavernCVars.Caverns, true);
            server.System<StarSystemMapSystem>().SetSystem((map.MapUid, em.EnsureComponent<StarSystemMapComponent>(map.MapUid)), "WGSystemPallor");
            server.System<WGLatticeSystem>().Setup(map.MapUid);
            world = worlds.OpenGate(map.MapUid, new Vector2(110000f, 0f));
            Assert.That(worlds.EnsureGround(world), Is.True);
            ground = em.GetComponent<WGPlanetNetworkComponent>(world.Comp.Network!.Value).GroundMap;
            em.GetComponent<WGCathedralLandComponent>(ground).Seed = 3;
        });

        var land = em.GetComponent<WGCathedralLandComponent>(ground);
        await CathedralTestGround.Done(pair, () => land.Built, 5);
        Assert.That(land.Built, Is.True, "The Shard never stood.");
        var place = new Place(pair, world, (ground, land), em.GetComponent<WGSteepleComponent>(ground));
        await server.WaitAssertion(() =>
        {
            Assert.That(place.Steeple.Places, Has.Count.EqualTo(WGSteepleClock.Candles));
            Assert.That(place.Steeple.Burns, Is.False);
            Assert.That(worlds.TollNow(), Is.True);
            Assert.That(worlds.Rise(world, world.Comp!.Spot!.Value, WGCathedralClock.OnStroke(place.Now) - TimeSpan.FromSeconds(WGCathedralBreath.Length)), Is.True);
        });
        return place;
    }

    [Test]
    public async Task TheSteeple()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var place = await Rise(pair);
        await TheyGoOutByThemselves(place);
        var viewer = await SomebodyPutsThemOut(place);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(place.Ground.Comp.Decks.Values.Append(place.Ground.Owner).Where(place.Ent.HasComponent<WGDriftComponent>), Is.Empty,
                "It hangs in the Lattice, and whoever is on it has the Drift of its place there.");
            Assert.That(place.Ent.System<WGCathedralWorldSystem>().Agrees(viewer), Is.True);
        });
        await SomebodyIsMadeLate(place, viewer);
        var (stopped, given) = await SomebodyElseHasThePole(place, viewer);
        await NobodyRunsUp(place, viewer);
        Assert.That(await place.Until(() => !place.Ent.EntityExists(stopped), 10), Is.True, "Whoever was stopped sits there for good.");
        await pair.Server.WaitAssertion(() => Assert.That(place.Ent.EntityExists(given), Is.True, "What they were given goes with them."));
        await ADoorAndASeat(place, viewer);
        await TheShipTheyCameBy(place, viewer);

        await TheChoirHaveOneShot(place, viewer);
        await ItIsSentBack(place);

        // Whatever takes a deck away, the rest goes on without it.
        await pair.Server.WaitPost(() => place.Ent.DeleteEntity(place.Ground.Comp.Decks[1]));
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await pair.CleanReturnAsync();
    }

    /// <summary>One whom the Choir put down themselves is followed by the next at once, and a gun they have set up is no way round that.</summary>
    private static async Task TheChoirHaveOneShot(Place place, EntityUid viewer)
    {
        var (steeple, server) = (place.Steeple, place.Pair.Server);
        await server.WaitPost(() =>
        {
            typeof(WGSteepleComponent).GetField(nameof(WGSteepleComponent.Back))!.SetValue(steeple, null);
            place.Transform.SetCoordinates(viewer, steeple.Places[5].Stand);
        });
        Assert.That(await place.Until(() => steeple.Chandler != null, 5), Is.True, "There is no Chandler.");
        var first = steeple.Chandler!.Value;
        await server.WaitAssertion(() =>
        {
            var there = place.Ent.GetComponent<TransformComponent>(viewer).Coordinates.Offset(new Vector2(0f, 8f));
            var member = place.Ent.SpawnAttachedTo("MobHuman", there);
            place.Ent.EnsureComponent<WGChoirMemberComponent>(member);
            var gun = place.Ent.SpawnAttachedTo("WeaponTurretAsmgtHostileUniversallyDeployed", there.Offset(new Vector2(1f, 0f)));
            place.Ent.System<DamageableSystem>().TryChangeDamage(first, new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Piercing"), 5), true, origin: gun);
            place.Ent.System<MobStateSystem>().ChangeMobState(first, MobState.Dead);
            Assert.That(place.Chandler!.ByChoir, Is.True, "Whoever set up the gun has nothing to do with it.");
            place.Ent.DeleteEntity(gun);
            place.Ent.DeleteEntity(member);
        });
        Assert.That(await place.Until(() => steeple.Chandler is { } next && next != first, 5), Is.True, "The Choir have won seven minutes.");
    }

    /// <summary>Sent back before its time, they go from the top down until there are as many as the time that is left. The Chandler stands where they are till then.</summary>
    private static async Task ItIsSentBack(Place place)
    {
        var (steeple, server) = (place.Steeple, place.Pair.Server);
        var chandler = steeple.Chandler!.Value;
        var (burning, at) = (steeple.Burning, place.Ent.GetComponent<TransformComponent>(chandler).Coordinates);
        await server.WaitAssertion(() => Assert.That(place.Ent.System<WGCathedralWorldSystem>().Hurry(TimeSpan.FromSeconds(20)), Is.True));
        await PlanetFixture.RunWorldSeconds(place.Pair, 5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(steeple.Burning, Is.InRange(4, burning - 6), "They don't go out one after another.");
            Assert.That(place.Transform.InRange(place.Ent.GetComponent<TransformComponent>(chandler).Coordinates, at, 1.5f), Is.True, "The Chandler runs after them.");
        });
        Assert.That(await place.Until(() => steeple.Burning <= 3, 40), Is.True, $"{steeple.Burning} are still lit.");
    }

    /// <summary>All 48 are lit as it rises, twelve to a storey, and with nobody there they go by the clock.</summary>
    private static async Task TheyGoOutByThemselves(Place place)
    {
        await place.Pair.Server.WaitAssertion(() =>
        {
            Assert.That(place.Steeple.Burns, Is.True);
            Assert.That(place.Steeple.Places.GroupBy(one => one.Storey).Select(storey => storey.Count()), Is.EqualTo(new[] { 12, 12, 12, 12 }));
            Assert.That(place.Steeple.Every.TotalSeconds, Is.EqualTo((place.World.Comp.Sinks - place.World.Comp.Rose).TotalSeconds / WGSteepleClock.Candles).Within(0.1));
            Assert.That(place.Chandler, Is.Null);
        });
        Assert.That(await place.Until(() => place.Steeple.Burning < WGSteepleClock.Candles, 80), Is.True, "None goes out.");
        await place.Pair.RunTicksSync(3);
        await place.Pair.Server.WaitAssertion(() =>
        {
            Assert.That(place.Lit(), Is.EqualTo(Enumerable.Range(1, place.Steeple.Burning)));
            Assert.That(place.Steeple.Burning, Is.EqualTo(WGSteepleClock.Burning(place.Now, place.World.Comp.Sinks, place.Steeple.Every)).Within(1));
        });
    }

    /// <summary>As soon as anybody is in the church there is a Chandler up there, who goes to each as its time comes.</summary>
    private static async Task<EntityUid> SomebodyPutsThemOut(Place place)
    {
        var steeple = place.Steeple;
        var viewer = await PlanetFixture.AttachViewer(place.Pair, place.Ground, place.Transform.ToMapCoordinates(steeple.Places[5].Stand).Position);
        Assert.That(await place.Until(() => steeple.Chandler != null, 5), Is.True, "There is no Chandler.");
        await place.Pair.Server.WaitAssertion(() =>
        {
            var next = steeple.Places[steeple.Burning - 1];
            Assert.That(next.Storey, Is.EqualTo(3), "They begin with the berths.");
            Assert.That(place.Ent.GetComponent<TransformComponent>(steeple.Chandler!.Value).MapUid, Is.EqualTo(place.Transform.GetMap(next.At)));
            // Up to them, across the deck.
            place.Transform.SetCoordinates(viewer, steeple.Places[(steeple.Burning + 5) % 12 + 36].Stand);
        });

        for (var i = 0; i < 2; i++)
        {
            var (before, from) = (steeple.Burning, Where(steeple.Chandler));
            Assert.That(await place.Until(() => steeple.Burning < before, 50), Is.True, "They have stopped.");
            await place.Pair.Server.WaitAssertion(() =>
            {
                Assert.That(steeple.Burning, Is.EqualTo(before - 1));
                var stood = steeple.Places[before - 1].Stand;
                Assert.That(place.Transform.InRange(place.Ent.GetComponent<TransformComponent>(steeple.Chandler!.Value).Coordinates, stood, 1.6f), Is.True,
                    $"Candle {before} went out with nobody at it: they are at {Where(steeple.Chandler)}, it is at {stood.Position}, and they came from {from}.");
            });
        }

        // What goes by outside is drawn by the client, which has to know that they are up here and what their name is.
        const string kept = "Marsh";
        var client = place.Pair.Client;
        await place.Pair.Server.WaitPost(() =>
            typeof(WGPlaceKeptComponent).GetField(nameof(WGPlaceKeptComponent.Name))!.SetValue(place.Ent.EnsureComponent<WGPlaceKeptComponent>(viewer), kept));
        Assert.That(await place.Until(() => place.Ent.GetComponentOrNull<WGCathedralPlaceComponent>(viewer)?.Kept == kept, 5), Is.True, "Nobody tells them what is on their stone.");
        await place.Pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var mine = client.EntMan.GetComponent<WGCathedralPlaceComponent>(client.EntMan.GetEntity(place.Ent.GetNetEntity(viewer)));
            Assert.That(mine.Place, Is.EqualTo(WGCathedralPlace.Steeple));
            Assert.That(mine.Index, Is.EqualTo(3), "They aren't in the berths.");
            Assert.That(mine.Kept, Is.EqualTo(kept), "There is nothing on their stone.");
        });
        return viewer;

        Vector2 Where(EntityUid? uid) => place.Transform.GetWorldPosition(uid!.Value);
    }

    /// <summary>A candle put out early is lit again and one lit behind the Chandler is put out. Each delay adds time.</summary>
    private static async Task SomebodyIsMadeLate(Place place, EntityUid viewer)
    {
        var steeple = place.Steeple;
        var server = place.Pair.Server;
        var chandlers = place.Ent.System<WGChandlerSystem>();
        var sinks = place.World.Comp.Sinks;
        await server.WaitAssertion(() =>
        {
            chandlers.Change(steeple, 20, false);
            chandlers.Change(steeple, 48, true);
            Assert.That(steeple.Wrong, Is.EqualTo(new[] { 20, 48 }));
            chandlers.Change(steeple, 48, false);
            Assert.That(steeple.Wrong, Is.EqualTo(new[] { 20 }), "It was put right by hand.");
        });
        var burning = steeple.Burning;
        Assert.That(await place.Until(() => steeple.Wrong.Count == 0, 40), Is.True, "It is never lit again.");
        await place.Pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(place.Lit(), Does.Contain(20));
            Assert.That(steeple.Burning, Is.InRange(burning - 1, burning));
            Assert.That(steeple.Won.TotalSeconds, Is.EqualTo(WGSteepleClock.Fetch.TotalSeconds).Within(3));
            Assert.That((place.World.Comp.Sinks - sinks).TotalSeconds, Is.EqualTo(WGCathedralBreath.Length).Within(0.01), "It sinks when it was to.");
            Assert.That(place.World.Comp.Later, Is.EqualTo(place.World.Comp.Sinks - sinks));
            var sky = place.Ent.GetComponent<WGCathedralOrbitComponent>(place.Ent.GetComponent<TransformComponent>(place.World.Comp.SectorBody!.Value).MapUid!.Value);
            Assert.That(sky.Until, Is.EqualTo(place.World.Comp.Sinks));
            Assert.That(sky.Until - sky.Since, Is.EqualTo(sinks - place.World.Comp.Rose), "From orbit more of it is lit than was.");
        });

        // By the arm.
        var chandler = steeple.Chandler!.Value;
        await server.WaitAssertion(() =>
        {
            place.Transform.SetCoordinates(viewer, place.Ent.GetComponent<TransformComponent>(chandler).Coordinates.Offset(new Vector2(0.6f, 0f)));
            Assert.That(place.Ent.System<PullingSystem>().TryStartPull(viewer, chandler), Is.True);
        });
        Assert.That(await place.Until(() => steeple.Back != null, 9), Is.True, "They go on as if nobody had hold of them.");
        var (left, won) = (steeple.Burning, steeple.Won);
        await server.WaitAssertion(() => Assert.That(place.Chandler!.State, Is.EqualTo(WGKeeping.Sits)));
        await PlanetFixture.RunWorldSeconds(place.Pair, 45f);
        await server.WaitAssertion(() =>
        {
            Assert.That(steeple.Burning, Is.EqualTo(left), "They go out with nobody to do it.");
            Assert.That((steeple.Won - won).TotalSeconds, Is.EqualTo(45).Within(3));
            place.Ent.System<PullingSystem>().TryStopPull(chandler, place.Ent.GetComponent<Content.Shared.Movement.Pulling.Components.PullableComponent>(chandler));
        });
    }

    /// <summary>A returned player takes the pole off a Chandler who was stopped. A candle they are late for waits, and goes out as they come to it.</summary>
    private static async Task<(EntityUid Stopped, EntityUid Given)> SomebodyElseHasThePole(Place place, EntityUid viewer)
    {
        var steeple = place.Steeple;
        var server = place.Pair.Server;
        var stopped = steeple.Chandler!.Value;
        var given = EntityUid.Invalid;
        var (left, won) = (0, TimeSpan.Zero);
        await server.WaitAssertion(() =>
        {
            var back = place.Ent.EnsureComponent<WGCathedralReturnedComponent>(viewer);
            var across = steeple.Places[(steeple.Burning + 5) % 12 + 36].Stand;
            place.Transform.SetCoordinates(viewer, across);
            place.Ent.EventBus.RaiseLocalEvent(viewer, new WGTakePostActionEvent());
            Assert.That(steeple.Chandler, Is.EqualTo(stopped), "They take it from across the deck.");
            place.Transform.SetCoordinates(viewer, place.Ent.GetComponent<TransformComponent>(stopped).Coordinates.Offset(new Vector2(0.6f, 0f)));
            place.Ent.EventBus.RaiseLocalEvent(viewer, new WGTakePostActionEvent());
            Assert.That(steeple.Chandler, Is.EqualTo(viewer), "They can't take it.");
            Assert.That(steeple.Back, Is.Null, "Another is still to come.");
            Assert.That(back.TakePost, Is.Not.Null, "They can't leave it again.");
            Assert.That(place.Ent.HasComponent<WGChandlerPoleComponent>(place.Chandler!.Pole), Is.True);
            given = place.Ent.SpawnAttachedTo("Crowbar", place.Ent.GetComponent<TransformComponent>(stopped).Coordinates);
            Assert.That(place.Ent.System<SharedHandsSystem>().TryPickupAnyHand(stopped, given, checkActionBlocker: false), Is.True);
            typeof(WGChandlerComponent).GetField(nameof(WGChandlerComponent.Given))!.SetValue(place.Ent.GetComponent<WGChandlerComponent>(stopped), given);
            // Nowhere near the next one.
            place.Transform.SetCoordinates(viewer, across);
            (left, won) = (steeple.Burning, steeple.Won);
        });

        Assert.That(await place.Until(() => (steeple.Won - won).TotalSeconds > 6, 100), Is.True, "It doesn't wait for them.");
        await server.WaitAssertion(() =>
        {
            Assert.That(steeple.Burning, Is.EqualTo(left), "It goes out with nobody at it.");
            place.Transform.SetCoordinates(viewer, steeple.Places[left - 1].Stand);
        });
        Assert.That(await place.Until(() => steeple.Burning == left - 1, 5), Is.True, "They stand at it, and it burns on.");
        await server.WaitAssertion(() =>
        {
            place.Ent.EventBus.RaiseLocalEvent(viewer, new WGTakePostActionEvent());
            Assert.That(steeple.Chandler, Is.Null, "They can't leave it.");
            Assert.That(steeple.Back, Is.Not.Null, "Nobody else is to come.");
            place.Ent.RemoveComponent<WGCathedralReturnedComponent>(viewer);
        });
        return (stopped, given);
    }

    /// <summary>Whoever takes a stair at a run is where they were, across the well. By the Sultan's hymn it is only a stair.</summary>
    private static async Task NobodyRunsUp(Place place, EntityUid viewer)
    {
        var steeple = place.Steeple;
        EntityUid hold = place.Ground.Comp.Decks[1], mess = place.Ground.Comp.Decks[2], icon = default;
        await place.Pair.Server.WaitPost(() => icon = CathedralTestGround.Icon(place.Ent, Top()));
        await RunUp();
        await place.Pair.Server.WaitAssertion(() =>
        {
            Assert.That(place.Ent.GetComponent<TransformComponent>(viewer).MapUid, Is.EqualTo(place.Ent.GetComponent<TransformComponent>(mess).MapUid), "They are put back, though the song doesn't carry there.");
            place.Ent.DeleteEntity(icon);
        });
        await RunUp();
        await place.Pair.Server.WaitAssertion(() =>
        {
            var xform = place.Ent.GetComponent<TransformComponent>(viewer);
            Assert.That(xform.MapUid, Is.EqualTo(place.Ent.GetComponent<TransformComponent>(hold).MapUid), "Running gets them up.");
            Assert.That((place.Transform.GetWorldPosition(viewer) - steeple.Stairs[1]).Length(), Is.GreaterThan(7f), "They are at the foot of the stair.");
        });
        return;

        EntityCoordinates Top() => new(mess, Vector2.Transform(steeple.Stairs[1], place.Transform.GetInvWorldMatrix(mess)) + new Vector2(1.2f, 0f));

        async Task RunUp()
        {
            await place.Pair.RunTicksSync(3);
            await place.Pair.Server.WaitPost(() =>
            {
                place.Transform.SetCoordinates(viewer, Top());
                CathedralTestGround.Hold(place.Ent, viewer, Vector2.UnitX);
                var climbed = new CEZLevelMapMoveEvent(1, 2);
                place.Ent.EventBus.RaiseLocalEvent(viewer, ref climbed);
                CathedralTestGround.Hold(place.Ent, viewer);
            });
            await place.Pair.RunTicksSync(3);
        }
    }

    /// <summary>The top door lets a visitor out and not in, and a member in. Whoever sits in the ninth seat is asked.</summary>
    private static async Task ADoorAndASeat(Place place, EntityUid viewer)
    {
        var server = place.Pair.Server;
        var doors = place.Ent.System<SharedDoorSystem>();
        await server.WaitAssertion(() =>
        {
            var (door, _) = place.Ent.AllEntities<WGHarbourDoorComponent>().Single();
            var at = place.Ent.GetComponent<TransformComponent>(door).Coordinates;
            place.Transform.SetCoordinates(viewer, at.Offset(new Vector2(0f, -1.2f)));
            Assert.That(doors.CanOpen(door, user: viewer), Is.True, "They can't get out.");
            place.Transform.SetCoordinates(viewer, at.Offset(new Vector2(0f, 1.2f)));
            Assert.That(doors.CanOpen(door, user: viewer), Is.False, "Anybody can come in by the harbour.");
            var member = place.Ent.SpawnAttachedTo("MobHuman", at.Offset(new Vector2(0f, 1.2f)));
            place.Ent.EnsureComponent<WGChoirMemberComponent>(member);
            Assert.That(doors.CanOpen(door, user: member), Is.True, "The Choir can't come in by the harbour.");
            place.Ent.DeleteEntity(member);

            var (seat, _) = place.Ent.AllEntities<WGNinthSeatComponent>().Single();
            place.Transform.SetCoordinates(viewer, place.Ent.GetComponent<TransformComponent>(seat).Coordinates);
            Assert.That(place.Ent.System<SharedBuckleSystem>().TryBuckle(viewer, viewer, seat, popup: false), Is.True, "It isn't a seat.");
            var sight = place.Ent.GetComponent<WGHarbourSightComponent>(viewer);
            Assert.That(sight.Yours, Is.EqualTo(place.Ent.GetComponent<MetaDataComponent>(viewer).EntityName), "They came by no ship, so the free berth has their own name.");
        });
        Assert.That(await place.Until(() => place.Ent.HasComponent<WGChoirOfferComponent>(viewer), 20), Is.True, "Nobody asks them.");
        await server.WaitPost(() => place.Ent.System<SharedBuckleSystem>().TryUnbuckle(viewer, viewer, popup: false));
        Assert.That(await place.Until(() => !place.Ent.HasComponent<WGHarbourSightComponent>(viewer), 5), Is.True, "They still see the harbour on their feet.");
    }

    /// <summary>Somebody came by the last ship they were aboard of there. One of the Shard's own wrecks isn't one, nor is a hull without a name.</summary>
    private static async Task TheShipTheyCameBy(Place place, EntityUid viewer)
    {
        const string theirs = "ISV Late Supper";
        var server = place.Pair.Server;
        var worlds = place.Ent.System<WGCathedralWorldSystem>();
        var map = place.Ent.GetComponent<TransformComponent>(place.Ground).MapID;
        var hull = await PlanetFixture.BuildHull(place.Pair, map, (Vector2) place.Ground.Comp.Origin + new Vector2(-70f, 60f));
        await server.WaitPost(() => place.Transform.SetCoordinates(viewer, new EntityCoordinates(hull, new Vector2(4.5f, 4.5f))));
        foreach (var (name, wreck) in new[] { (theirs, false), ("Hulk", true), (string.Empty, false) })
        {
            await server.WaitPost(() =>
            {
                place.Ent.System<MetaDataSystem>().SetEntityName(hull, name);
                if (wreck)
                    place.Ent.EnsureComponent<WGConvoyShipComponent>(hull);
                else
                    place.Ent.RemoveComponent<WGConvoyShipComponent>(hull);
            });
            await PlanetFixture.RunWorldSeconds(place.Pair, 2.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(place.Ent.GetComponent<TransformComponent>(viewer).GridUid, Is.EqualTo(hull), "They have fallen off her.");
                Assert.That(worlds.CameBy(viewer), Is.EqualTo(theirs));
            });
        }
    }
}
