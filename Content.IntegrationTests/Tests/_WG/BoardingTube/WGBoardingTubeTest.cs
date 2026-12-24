#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.DockingTube;
using Content.Server._Mono.ShipRepair;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.BoardingTube;
using Content.Server._WG.DockingTube;
using Content.Server._WG.SafeZones;
using Content.Server._WG.ShipPa;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.BoardingTube;
using Content.Shared.Atmos;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Shuttles.Components;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.Tiles;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.UnitTesting;
using static Content.IntegrationTests.Tests._WG.DockingTube.WGDockingTubeTest;

namespace Content.IntegrationTests.Tests._WG.BoardingTube;

/// <summary>
/// A boarding tube latches on to a bare hull, cuts a hole a tile wide and keeps the air in while it is there. Everything its
/// victim can do about it works, and it takes no hull it mustn't.
/// </summary>
[TestFixture]
[TestOf(typeof(WGBoardingTubeSystem))]
public sealed class WGBoardingTubeTest
{
    /// <summary>The wall of the other ship in front of the passage, and the floor behind it.</summary>
    private static readonly Vector2i Wall = new(3, 6);
    private static readonly Vector2i Inside = new(3, 5);

    public enum Counter
    {
        Shoot,
        ShootHead,
        FlyOff,
        Jump,
        Pry,
        LetGo,
    }

    private sealed record Scene(Ship Ship, Entity<WGBoardingTubeComponent, WGDockingTubeComponent> Tube, Entity<MapGridComponent> Other);

    /// <summary>A ship with its boarding tube out, and another a little off its end with a wall square to it.</summary>
    private static async Task<Scene> Build(TestPair pair, float gap = 0.6f, float skew = 0f, string wall = "WallSolid", float aside = 0f)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await MakeShip(pair, map.MapId, new Vector2(100, 100), Angle.Zero, proto: "WGBoardingTube");
        Entity<MapGridComponent> other = default;
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            other = maps.CreateGridEntity(map.MapId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= 6; x++)
            {
                for (var y = 0; y <= 6; y++)
                    tiles.Add((new Vector2i(x, y), new Tile(1)));
            }

            maps.SetTiles(other.Owner, other.Comp, tiles);
            // The passage of a ship made by MakeShip ends at (3.5, -4).
            var turn = Angle.FromDegrees(skew);
            var face = new Vector2(103.5f + aside, 96f - gap);
            server.System<SharedTransformSystem>().SetWorldPositionRotation(other, face - turn.RotateVec(new Vector2(3.5f, 7f)), turn);
            foreach (var (tile, _) in tiles)
            {
                if (tile.X is 0 or 6 || tile.Y is 0 or 6)
                    entMan.SpawnAttachedTo(tile == Wall ? wall : "WallSolid", At(other, tile));
            }

            entMan.EnsureComponent<GridAtmosphereComponent>(other);
        });
        await server.WaitRunTicks(30);
        await server.WaitPost(() =>
        {
            for (var x = 1; x < 6; x++)
            {
                for (var y = 1; y < 6; y++)
                    server.System<AtmosphereSystem>().GetTileMixture(other.Owner, null, new Vector2i(x, y), true)!.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
            }
        });
        await Extend(pair, ship);
        return new Scene(ship, (ship.Tube, entMan.GetComponent<WGBoardingTubeComponent>(ship.Tube), ship.Tube.Comp), other);
    }

    private static async Task Latch(TestPair pair, Scene scene)
    {
        await pair.Server.WaitAssertion(() => Assert.That(pair.Server.System<WGBoardingTubeSystem>().TryLatch(scene.Tube), Is.True, "It won't latch on."));
    }

    /// <summary>Latches on and cuts through without waiting out the whole cut.</summary>
    private static async Task CutThrough(TestPair pair, Scene scene)
    {
        await Latch(pair, scene);
        await pair.RunSeconds(4);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(scene.Tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.Cutting));
            scene.Tube.Comp1.Done = scene.Tube.Comp1.Need;
        });
        await pair.RunSeconds(2);
        Assert.That(scene.Tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.Open));
    }

    private static List<EntityUid> WallsOn(IEntityManager entMan, Entity<MapGridComponent> grid, Vector2i tile)
    {
        return entMan.System<SharedMapSystem>().GetAnchoredEntities(grid.Owner, grid.Comp, tile)
            .Where(uid => entMan.TryGetComponent<PhysicsComponent>(uid, out var body) && body is { Hard: true, CanCollide: true }).ToList();
    }

    private static float AirIn(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid grid)
    {
        var moles = 0f;
        for (var x = 1; x < 6; x++)
        {
            for (var y = 1; y < 6; y++)
                moles += server.System<AtmosphereSystem>().GetTileMixture(grid, null, new Vector2i(x, y))?.TotalMoles ?? 0f;
        }

        return moles;
    }

    /// <summary>The other ship is told, the wall goes after the full time, and the air stays until the tube does.</summary>
    [Test]
    public async Task CutsAHoleThatHoldsAirUntilItLetsGo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair, gap: 0.9f, skew: 6f, aside: 0.3f);
        var comp = scene.Tube.Comp1;
        var boarding = server.System<WGBoardingTubeSystem>();
        var air = 0f;
        await server.WaitPost(() =>
        {
            WGDockingTubeTest.Power(entMan, entMan.SpawnAttachedTo("WGWallmountShipPaSpeaker", At(scene.Other, new Vector2i(1, 1))), true);
            server.System<ShipRepairSystem>().GenerateRepairData(scene.Other);
            air = AirIn(server, scene.Other);
        });
        await pair.RunTicksSync(20);
        Assert.That(air, Is.GreaterThan(1000f), "Precondition: the other ship has air.");
        await Latch(pair, scene);
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Need, Is.EqualTo(TimeSpan.FromSeconds(25)));
            Assert.That(server.System<ShipPaSystem>().IsAlarmActive(scene.Other, "WGBoardingTube"), Is.True, "Nobody aboard is warned.");
            Assert.That(entMan.HasComponent<DockingComponent>(scene.Tube.Comp2.FittedPort!.Value), Is.False, "The grip is a dock, so ships jump together.");
        });
        await pair.RunSeconds(27);
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Phase, Is.EqualTo(WGBoardingPhase.Cutting), "It is through too soon.");
            Assert.That(WallsOn(entMan, scene.Other, Wall), Is.Not.Empty);
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Phase, Is.EqualTo(WGBoardingPhase.Open));
            Assert.That(WallsOn(entMan, scene.Other, Wall), Is.Empty, "The wall still stands.");
            Assert.That(server.System<ShipPaSystem>().IsAlarmActive(scene.Other, "WGBoardingTube"), Is.False);
            Assert.That(entMan.GetComponent<DoorComponent>(scene.Tube.Comp2.FittedPort!.Value).State, Is.EqualTo(DoorState.Open));
            Assert.That(AirIn(server, scene.Other), Is.GreaterThan(air * 0.95f), "The hole lets the air out while the tube seals it.");
            // Flush: a step out of the hole is the last tile of the passage.
            var xforms = server.System<SharedTransformSystem>();
            var step = xforms.ToMapCoordinates(new EntityCoordinates(scene.Other, new Vector2(3.5f, 7.1f))).Position;
            var end = Vector2.Transform(step, xforms.GetInvWorldMatrix(scene.Ship.Grid));
            Assert.That((end - new Vector2(3.5f, -3.9f)).Length(), Is.LessThan(0.1f), "The passage doesn't meet the hole.");
            Assert.That(server.System<WGDockingTubeSystem>().TryRetract(scene.Ship.Tube), Is.False, "It comes in with a ship in its grip.");
            boarding.LetGo(scene.Tube);
        });
        await pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Phase, Is.EqualTo(WGBoardingPhase.None));
            Assert.That(scene.Tube.Comp2.Torn, Is.False);
            Assert.That(entMan.EntityQuery<WGBoardingMarkComponent>(true), Is.Empty);
            Assert.That(AirIn(server, scene.Other), Is.LessThan(air * 0.8f), "The hole is sealed by nothing.");
            Assert.That(boarding.TryLatch(scene.Tube), Is.False, "It bites the same ship again at once.");
            Assert.That(server.System<WGDockingTubeSystem>().TryRetract(scene.Ship.Tube), Is.True);
        });
        await pair.RunSeconds(8);
        await server.WaitAssertion(() =>
        {
            AssertNoLeftovers(server);
            var parts = entMan.GetComponent<ShipRepairDataComponent>(scene.Other).Chunks.Values.SelectMany(chunk => chunk.Entities.Values);
            var wall = parts.Single(part => part.LocalPosition == new Vector2(3.5f, 6.5f));
            Assert.That(entMan.EntityExists(entMan.GetEntity(wall.OriginalEntity!.Value)), Is.False, "A repair device takes the wall for still there.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What the crew of the other ship, or of this one, can do about it, while it cuts and once it is through.</summary>
    [Test]
    public async Task ItCanBeBeaten([Values] Counter counter, [Values] bool open)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        if (open)
        {
            await CutThrough(pair, scene);
        }
        else
        {
            await Latch(pair, scene);
            await pair.RunSeconds(5);
        }

        var tube = scene.Tube;
        var mark = tube.Comp1.Mark!.Value;
        var away = await pair.CreateTestMap();
        EntityUid person = default;
        await server.WaitAssertion(() =>
        {
            switch (counter)
            {
                case Counter.Shoot:
                    entMan.DeleteEntity(tube.Comp2.Sections[1]);
                    break;
                case Counter.ShootHead:
                    entMan.DeleteEntity(tube.Comp2.FittedPort!.Value);
                    break;
                case Counter.FlyOff:
                    server.System<WGTestThrustSystem>().Thrust = (scene.Other, new Vector2(0, -200f));
                    break;
                case Counter.Jump:
                    var shuttles = server.System<ShuttleSystem>();
                    shuttles.TryAddFTLDestination(away.MapId, true, out _);
                    shuttles.FTLToCoordinates(scene.Other, entMan.GetComponent<ShuttleComponent>(scene.Other),
                        new EntityCoordinates(away.MapUid, new Vector2(300, 300)), Angle.Zero, 8f, 6f);
                    break;
                case Counter.Pry:
                    person = entMan.SpawnAttachedTo("MobHuman", At(scene.Other, Inside));
                    var crowbar = entMan.SpawnAttachedTo("Crowbar", At(scene.Other, Inside));
                    server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().TryPickupAnyHand(person, crowbar, checkActionBlocker: false);
                    Assert.That(server.System<SharedInteractionSystem>().InRangeUnobstructed(person, mark), Is.True, "They can't reach the clamp.");
                    server.System<SharedInteractionSystem>().InteractUsing(person, crowbar, mark, entMan.GetComponent<TransformComponent>(mark).Coordinates);
                    break;
                case Counter.LetGo:
                    server.System<WGBoardingTubeSystem>().LetGo(tube);
                    break;
            }
        });
        if (counter == Counter.Pry)
        {
            await pair.RunSeconds(8);
            Assert.That(tube.Comp1.Phase, Is.Not.EqualTo(WGBoardingPhase.None), "It comes off too soon.");
        }

        await pair.RunSeconds(counter == Counter.FlyOff ? 3 : 11);
        await server.WaitPost(() => server.System<WGTestThrustSystem>().Thrust = null);
        await pair.RunSeconds(8);
        await server.WaitAssertion(() =>
        {
            Assert.That(tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.None), "It still holds the ship.");
            Assert.That(tube.Comp2.Grip, Is.Null);
            Assert.That(tube.Comp2.Torn, Is.EqualTo(counter != Counter.LetGo));
            Assert.That(entMan.EntityExists(mark), Is.False);
            Assert.That(WallsOn(entMan, scene.Other, Wall), open ? Is.Empty : Is.Not.Empty);
            Assert.That(entMan.HasComponent<WGBoardingRestComponent>(scene.Other), Is.True);
            Assert.That(entMan.TryGetComponent<JointComponent>(scene.Other, out var joints) && joints.JointCount > 0, Is.False, "The ships are still joined.");
            AssertNoLeftovers(server);
            if (counter == Counter.Jump)
            {
                Assert.That(entMan.HasComponent<FTLComponent>(scene.Other), Is.True, "The ship can't jump away.");
                Assert.That(entMan.HasComponent<FTLComponent>(scene.Ship.Grid), Is.False, "The boarder was carried along.");
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Every hull and moment it must refuse, each undone again, and the latch that then works.</summary>
    [Test]
    public async Task RefusesWhatItMustNotTake()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        await server.WaitAssertion(() =>
        {
            var boarding = server.System<WGBoardingTubeSystem>();
            var maps = server.System<SharedMapSystem>();
            var physics = server.System<SharedPhysicsSystem>();
            var other = scene.Other;

            Refused("shields", () => entMan.AddComponent<ShipShieldedComponent>(other), () => entMan.RemoveComponent<ShipShieldedComponent>(other));
            Refused("protected", () => entMan.AddComponent<ProtectedGridComponent>(other), () => entMan.RemoveComponent<ProtectedGridComponent>(other));
            Refused("no shuttle", () => entMan.RemoveComponent<ShuttleComponent>(other), () => entMan.AddComponent<ShuttleComponent>(other));
            Refused("fixed", () => physics.SetBodyType(other, BodyType.Static), () => physics.SetBodyType(other, BodyType.Dynamic));
            Refused("own ship protected", () => entMan.AddComponent<ProtectedGridComponent>(scene.Ship.Grid), () => entMan.RemoveComponent<ProtectedGridComponent>(scene.Ship.Grid));
            Refused("somebody's ship with nobody aboard", () => entMan.AddComponent<ShipOwnershipComponent>(other), () => entMan.RemoveComponent<ShipOwnershipComponent>(other));
            Refused("speed", () => physics.SetLinearVelocity(other, new Vector2(1.5f, 0)), () => physics.SetLinearVelocity(other, Vector2.Zero));
            Refused("spin", () => physics.SetAngularVelocity(other, 0.1f), () => physics.SetAngularVelocity(other, 0f));
            Refused("power", () => WGDockingTubeTest.Power(entMan, scene.Tube, false), () => WGDockingTubeTest.Power(entMan, scene.Tube, true));
            Refused("hiding", () => server.System<ShuttleSystem>().AddIFFFlag(scene.Ship.Grid, IFFFlags.Hide), () => server.System<ShuttleSystem>().RemoveIFFFlag(scene.Ship.Grid, IFFFlags.Hide));

            EntityUid thing = default;
            Refused("a second wall", () => thing = entMan.SpawnAttachedTo("WallSolid", At(other, Inside)), () => entMan.DeleteEntity(thing));
            Refused("a machine behind", () => thing = entMan.SpawnAttachedTo("Autolathe", At(other, Inside)), () => entMan.DeleteEntity(thing));
            Refused("no floor behind", () => maps.SetTile(other, Inside, Tile.Empty), () => maps.SetTile(other, Inside, new Tile(1)));
            foreach (var id in new[] { "AirlockShuttle", "WallPlastitaniumIndestructible", null })
            {
                entMan.DeleteEntity(WallsOn(entMan, other, Wall).Single());
                Refused(id ?? "no wall", () => thing = id == null ? default : entMan.SpawnAttachedTo(id, At(other, Wall)), () => entMan.DeleteEntity(thing));
                entMan.SpawnAttachedTo("WallSolid", At(other, Wall));
            }

            Assert.That(boarding.TryLatch(scene.Tube), Is.True, "Nothing is wrong any more and it still won't latch on.");

            void Refused(string what, Action start, Action end)
            {
                start();
                Assert.That(boarding.TryLatch(scene.Tube), Is.False, what);
                Assert.That(scene.Tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.None), what);
                end();
            }
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(1.4f, 0f, "WallSolid", null)]
    [TestCase(0.6f, 20f, "WallSolid", null)]
    [TestCase(0.05f, 0f, "Window", 25)]
    [TestCase(0.6f, 12f, "WallReinforced", 38)]
    public async Task ReachAndToughness(float gap, float skew, string wall, int? seconds)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var scene = await Build(pair, gap, skew, wall);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(pair.Server.System<WGBoardingTubeSystem>().TryLatch(scene.Tube), Is.EqualTo(seconds != null));
            if (seconds is { } time)
                Assert.That(scene.Tube.Comp1.Need.TotalSeconds, Is.EqualTo(time).Within(1));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>In a safe zone it is refused, and the station takes the attempt for an attack.</summary>
    [Test]
    public async Task AnAttemptInASafeZoneIsAnOffence()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        await server.WaitAssertion(() =>
        {
            var map = entMan.GetComponent<TransformComponent>(scene.Ship.Grid).MapID;
            var station = server.System<SharedMapSystem>().CreateGridEntity(map);
            server.System<SharedMapSystem>().SetTile(station.Owner, station.Comp, Vector2i.Zero, new Tile(1));
            server.System<SharedTransformSystem>().SetWorldPosition(station, new Vector2(100, 140));
            entMan.AddComponent(station, new WGSafeZoneComponent { Radius = 100f });
            entMan.EnsureComponent<ShipOwnershipComponent>(scene.Ship.Grid);

            Assert.That(server.System<WGBoardingTubeSystem>().TryLatch(scene.Tube), Is.False);
            Assert.That(server.System<WGSafeZoneSystem>().IsWarned(scene.Ship.Grid), Is.True, "The station lets the attempt pass.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Ships and tubes that go, and hulls that are cut in two, leave no grip, pin or alarm behind.</summary>
    [TestCase("target", false)]
    [TestCase("target", true)]
    [TestCase("tube", false)]
    [TestCase("tube", true)]
    [TestCase("own", true)]
    [TestCase("split", true)]
    [TestCase("tile", true)]
    [TestCase("saved", true)]
    [TestCase("broken up", false)]
    [TestCase("own jumps", true)]
    public async Task LosingEitherEndIsCleanedUp(string what, bool open)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        if (open)
            await CutThrough(pair, scene);
        else
            await Latch(pair, scene);

        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            switch (what)
            {
                case "target":
                    entMan.DeleteEntity(scene.Other);
                    break;
                case "tube":
                    entMan.DeleteEntity(scene.Tube);
                    break;
                case "own":
                    entMan.DeleteEntity(scene.Ship.Grid);
                    break;
                case "saved":
                    Assert.That(server.System<ShipyardSystem>().TrySaveShip(scene.Ship.Grid, out var data), Is.True);
                    Assert.That(data, Does.Not.Contain("WGBoardingTubeHead").And.Not.Contain("WGDockingTubeSection"));
                    break;
                case "broken up":
                    server.System<WGDockingTubeSystem>().TearAll(scene.Ship.Grid);
                    break;
                case "own jumps":
                    server.System<ShuttleSystem>().FTLToCoordinates(scene.Ship.Grid, entMan.GetComponent<ShuttleComponent>(scene.Ship.Grid),
                        new EntityCoordinates(entMan.GetComponent<TransformComponent>(scene.Ship.Grid).MapUid!.Value, new Vector2(3000, 3000)), Angle.Zero, 8f, 30f);
                    break;
                case "tile":
                    maps.SetTile(scene.Other, Wall, Tile.Empty);
                    break;
                case "split":
                    maps.SetTiles(scene.Other.Owner, scene.Other.Comp, Enumerable.Range(0, 7).Select(x => (new Vector2i(x, 4), Tile.Empty)).ToList());
                    break;
            }
        });
        await pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityQuery<WGBoardingMarkComponent>(true), what == "split" && scene.Tube.Comp1.Phase == WGBoardingPhase.Open ? Has.Exactly(1).Items : Is.Empty);
            if (what is not ("tube" or "own" or "split"))
                Assert.That(scene.Tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.None));
            if (what is "own jumps")
                Assert.That(entMan.HasComponent<FTLComponent>(scene.Other), Is.False, "The other ship was carried along.");
            if (what is not ("target" or "split"))
                Assert.That(entMan.TryGetComponent<JointComponent>(scene.Other, out var joints) && joints.JointCount > 0, Is.False);
            AssertNoLeftovers(server);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A second tube finds the ship taken, and left alone for a while once the first has let go.</summary>
    [Test]
    public async Task OneTubeAtATimeAndThenARest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        await CutThrough(pair, scene);

        // From the other side: its passage goes north and ends a little under the ship's stern.
        var map = entMan.GetComponent<TransformComponent>(scene.Other).MapID;
        var bottom = Vector2.Zero;
        await server.WaitPost(() => bottom = Vector2.Transform(Vector2.Zero, server.System<SharedTransformSystem>().GetWorldMatrix(scene.Other)));
        var second = await MakeShip(pair, map, bottom - new Vector2(0, 11.6f), Angle.Zero, Direction.North, air: false, proto: "WGBoardingTube");
        await Extend(pair, second);
        await server.WaitAssertion(() =>
        {
            var boarding = server.System<WGBoardingTubeSystem>();
            Entity<WGBoardingTubeComponent, WGDockingTubeComponent> tube = (second.Tube, entMan.GetComponent<WGBoardingTubeComponent>(second.Tube), second.Tube.Comp);
            Assert.That(boarding.TryLatch(tube), Is.False, "Two tubes hold one ship.");
            boarding.LetGo(scene.Tube);
            Assert.That(boarding.TryLatch(tube), Is.False, "The next one bites at once.");
            entMan.RemoveComponent<WGBoardingRestComponent>(scene.Other);
            Assert.That(boarding.TryLatch(tube), Is.True, "Precondition: nothing else is in its way.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The Filthy Grail's market lists it, and no other uplink with the same categories does.</summary>
    [Test]
    public async Task OnlyTheGrailSellsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var listing = server.ProtoMan.Index<ListingPrototype>("WGHollowBoardingTube");
            var condition = listing.Conditions!.OfType<WGHollowOnlyCondition>().Single();
            var buyer = entMan.Spawn(null, MapCoordinates.Nullspace);
            foreach (var (id, sells) in new[] { ("WGHollowVendor", true), ("VendingMachineSyndieContraband", false) })
            {
                var vendor = entMan.Spawn(id, MapCoordinates.Nullspace);
                Assert.That(entMan.GetComponent<StoreComponent>(vendor).Categories.Overlaps(listing.Categories), Is.True, id);
                Assert.That(condition.Condition(new ListingConditionArgs(buyer, vendor, listing, entMan)), Is.EqualTo(sells), id);
                entMan.DeleteEntity(vendor);
            }

            entMan.DeleteEntity(buyer);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Someone walks from the passage through the hole into the other ship.</summary>
    [Test]
    public async Task BoardersCanWalkThrough()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair, skew: 5f, aside: 0.2f);
        await CutThrough(pair, scene);
        EntityUid person = default;
        await server.WaitPost(() => person = entMan.SpawnAttachedTo("MobHuman", At(scene.Ship.Grid, new Vector2i(3, -3))));
        for (var i = 0; i < 60; i++)
        {
            await server.WaitPost(() => server.System<SharedPhysicsSystem>().SetLinearVelocity(person, new Vector2(0, -3)));
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            var xform = entMan.GetComponent<TransformComponent>(person);
            Assert.That(xform.GridUid, Is.EqualTo(scene.Other.Owner), "They didn't get aboard.");
            Assert.That(xform.LocalPosition.Y, Is.LessThan(6f), "They are stuck in the hole.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Somebody's own ship can be cut into while a player is aboard. When they drop out it waits, and then lets go. What the
    /// client sees of it goes with it.
    /// </summary>
    [Test]
    public async Task LetsGoOfAShipNobodyIsAboardAnyMore()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var scene = await Build(pair);
        await server.WaitPost(() =>
        {
            var person = entMan.SpawnAttachedTo("MobHuman", At(scene.Other, new Vector2i(3, 3)));
            entMan.EnsureComponent<ShipOwnershipComponent>(scene.Other);
            server.PlayerMan.SetAttachedEntity(pair.Player!, person);
        });
        await pair.RunTicksSync(30);
        await Latch(pair, scene);
        await pair.RunSeconds(5);
        var mark = pair.ToClientUid(scene.Tube.Comp1.Mark!.Value);
        await pair.Client.WaitAssertion(() => Assert.That(pair.Client.EntMan.EntityExists(mark), Is.True, "The client doesn't see the cut."));

        await server.WaitPost(() =>
        {
            scene.Tube.Comp1.AwayTime = TimeSpan.FromSeconds(3);
            server.PlayerMan.SetAttachedEntity(pair.Player!, entMan.SpawnAttachedTo("MobHuman", At(scene.Ship.Grid, new Vector2i(3, 3))));
        });
        await pair.RunSeconds(2);
        var done = scene.Tube.Comp1.Done;
        await pair.RunSeconds(1);
        Assert.That(scene.Tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.Cutting), "It lets go before they can come back.");
        Assert.That(scene.Tube.Comp1.Done, Is.EqualTo(done), "It cuts on with nobody aboard.");
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(scene.Tube.Comp1.Phase, Is.EqualTo(WGBoardingPhase.None));
            Assert.That(scene.Tube.Comp2.Torn, Is.False);
        });
        await pair.Client.WaitAssertion(() => Assert.That(pair.Client.EntMan.EntityExists(mark), Is.False));
        await pair.CleanReturnAsync();
    }
}
