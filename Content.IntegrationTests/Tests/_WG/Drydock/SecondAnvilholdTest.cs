#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._NF.GameRule;
using Content.Server._WG.Drydock;
using Content.Server._WG.AdminVessels;
using Content.Server._WG.TradeGoods.Components;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Shared._Mono.NoDeconstruct;
using Content.Shared._Mono.NoHack;
using Content.Shared._WG.Drydock;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Explosion;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>The two Anvilholds: across the sector from each other, each with its own dockmaster and berths, and neither can be damaged.</summary>
[TestFixture]
[TestOf(typeof(PointOfInterestSystem))]
public sealed class SecondAnvilholdTest
{
    private static ProtoId<PointOfInterestPrototype> First => "WGDrydock";
    private static ProtoId<PointOfInterestPrototype> Second => "WGDrydockSecond";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<ExplosionPrototype> Blast = "Default";
    private const string ShipComponents = "TradeGoodShipComponents";

    /// <summary>
    /// Spawns both yards as round start does, the second listed first: onto a map that is only initialized afterwards.
    /// Returns the map and their grids.
    /// </summary>
    private static (MapId Map, EntityUid First, EntityUid Second) SpawnYards(TestPair pair, int seed)
    {
        var maps = pair.Server.System<SharedMapSystem>();
        maps.CreateMap(out var map, runMapInit: false);
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        // Points of interest only spawn under a preset; a pooled server between rounds may have none.
        var preset = typeof(GameTicker).GetProperty(nameof(GameTicker.CurrentPreset))!;
        var old = ticker.CurrentPreset;
        try
        {
            preset.SetValue(ticker, server.ProtoMan.Index<GamePresetPrototype>("NFAdventure"));
            server.ResolveDependency<IRobustRandom>().SetSeed(seed);
            var protos = new List<PointOfInterestPrototype> { server.ProtoMan.Index(Second), server.ProtoMan.Index(First) };
            server.System<PointOfInterestSystem>().GenerateRequireds(map, protos, out var yards);
            Assert.That(yards, Has.Count.EqualTo(2), "Both yards should spawn.");

            EntityUid Yard(string id) => yards.Single(yard => server.EntMan.GetComponent<WGTradeStationComponent>(yard).Id == id);
            maps.InitializeMap(map);
            return (map, Yard(First.Id), Yard(Second.Id));
        }
        finally
        {
            preset.SetValue(ticker, old);
        }
    }

    /// <summary>The first entity of a prototype on a grid.</summary>
    private static EntityUid FindOn(IEntityManager em, EntityUid grid, string proto)
    {
        var query = em.EntityQueryEnumerator<DamageableComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out var meta))
        {
            if (xform.GridUid == grid && meta.EntityPrototype?.ID == proto)
                return uid;
        }

        Assert.Fail($"No {proto} on {em.ToPrettyString(grid)}.");
        return EntityUid.Invalid;
    }

    /// <summary>Hits a wall of a grid and returns the damage it has afterwards.</summary>
    private static FixedPoint2 HitWall(TestPair pair, EntityUid grid, string proto)
    {
        var em = pair.Server.EntMan;
        var wall = FindOn(em, grid, proto);
        var blunt = new DamageSpecifier(pair.Server.ProtoMan.Index(Blunt), FixedPoint2.New(20));
        pair.Server.System<DamageableSystem>().TryChangeDamage(wall, blunt, ignoreResistances: true);
        return em.GetComponent<DamageableComponent>(wall).TotalDamage;
    }

    /// <summary>The berth console holding a booking for a ship, or invalid.</summary>
    private static EntityUid BookedConsole(IEntityManager em, EntityUid ship)
    {
        var bookings = em.EntityQueryEnumerator<WGDrydockBookingComponent>();
        while (bookings.MoveNext(out var uid, out var booking))
        {
            if (booking.Ship == ship)
                return uid;
        }

        return EntityUid.Invalid;
    }

    [Test]
    public async Task TheYardsSitAcrossTheSector()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var xforms = server.System<SharedTransformSystem>();

        foreach (var seed in new[] { 1, 22, 333, 4444 })
        {
            await server.WaitAssertion(() =>
            {
                var (mapId, first, second) = SpawnYards(pair, seed);
                var a = xforms.GetWorldPosition(first);
                var b = xforms.GetWorldPosition(second);
                var apart = Math.Abs(Angle.ShortestDistance(new Angle(a), new Angle(b)).Degrees);

                Assert.That(apart, Is.GreaterThan(180 - PointOfInterestSystem.WgMaxSwing - 1), $"Seed {seed}: the yards are {apart:F0} degrees apart.");
                Assert.That(b.Length(), Is.EqualTo(a.Length()).Within(100f), $"Seed {seed}: the yards aren't as far out as each other.");
                Assert.That(em.GetComponent<MetaDataComponent>(first).EntityName, Is.Not.EqualTo(em.GetComponent<MetaDataComponent>(second).EntityName));

                string? Dockmaster(EntityUid yard)
                {
                    Assert.That(DrydockTest.HailContactsOn(pair, yard), Has.Count.EqualTo(1), "Each yard has one dockmaster.");
                    return em.GetComponent<MetaDataComponent>(DrydockTest.FindOperator(pair, yard)).EntityPrototype?.ID;
                }

                Assert.That(Dockmaster(first), Is.EqualTo("WGDrydockDockmaster"));
                Assert.That(Dockmaster(second), Is.EqualTo("WGDrydockDockmasterSecond"));
                maps.DeleteMap(mapId);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EachYardBooksBerthsAndOnlyShipsTakeDamage()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var drydock = server.System<WGDrydockSystem>();
        var booked = new List<(EntityUid Yard, EntityUid Ship, EntityUid Console)>();

        await server.WaitAssertion(() =>
        {
            var (map, first, second) = SpawnYards(pair, 7);
            var payer = DrydockTest.CreatePayer(pair, map);
            foreach (var yard in new[] { first, second })
            {
                var ship = DrydockTest.CreateDamagedShip(pair, map, new Vector2(0f, 500f + booked.Count * 100f));
                var op = DrydockTest.FindOperator(pair, yard);
                drydock.Book(op, em.GetComponent<WGDrydockOperatorComponent>(op), ship, null, payer, null);

                var console = BookedConsole(em, ship);
                Assert.That(console.IsValid(), $"{em.ToPrettyString(yard)} took no booking.");
                Assert.That(em.GetComponent<TransformComponent>(console).GridUid, Is.EqualTo(yard), "The berth should be at the yard that was called.");
                Assert.That(em.GetComponent<WGDrydockGuideComponent>(ship).Station, Is.EqualTo(yard), "The guide should lead to that yard.");
                booked.Add((yard, ship, console));
            }

            foreach (var (yard, ship, console) in booked)
            {
                Assert.That(em.HasComponent<WGDrydockBookingComponent>(console), "A booking at one yard shouldn't end one at the other.");
                var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
                Assert.That(drydock.TryGetBerth(console, comp, out var berth), "The booked berth needs cranes.");
                DrydockTest.PlaceOver(pair, ship, yard, berth.Area.Center);
                Assert.That(drydock.GetBerthedShip(console, comp), Is.EqualTo(ship), "The ship should be in its berth.");
            }
        });

        await server.WaitRunTicks(30);

        await server.WaitAssertion(() =>
        {
            foreach (var (yard, ship, _) in booked)
            {
                Assert.That(HitWall(pair, yard, "WallReinforced"), Is.EqualTo(FixedPoint2.Zero), $"A wall of {em.ToPrettyString(yard)} took damage.");
                Assert.That(HitWall(pair, ship, "WallSolid"), Is.GreaterThan(FixedPoint2.Zero), "A ship in a berth should still take damage.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>One check for each protection on the yards' point of interest, each failing without its component.</summary>
    [Test]
    public async Task EachYardHasEveryProtection()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.System<TileSystem>();
        var drydock = server.System<WGDrydockSystem>();
        var explosions = server.System<ExplosionSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();

        await server.WaitAssertion(() =>
        {
            var (_, first, second) = SpawnYards(pair, 7);
            foreach (var yard in new[] { first, second })
            {
                var name = em.ToPrettyString(yard);
                var grid = em.GetComponent<MapGridComponent>(yard);
                TileRef TileWhere(Func<ContentTileDefinition, bool> match)
                {
                    var all = maps.GetAllTilesEnumerator(yard, grid);
                    while (all.MoveNext(out var tile))
                    {
                        if (match((ContentTileDefinition) tileDefs[tile.Value.Tile.TypeId]))
                            return tile.Value;
                    }

                    Assert.Fail($"No such tile on {name}.");
                    return TileRef.Zero;
                }

                // GridGodMode
                Assert.That(HitWall(pair, yard, "WallReinforced"), Is.EqualTo(FixedPoint2.Zero), $"A wall of {name} took damage.");

                // GridRaider
                var door = FindOn(em, yard, "AirlockExternal");
                Assert.That(em.HasComponent<NoHackComponent>(door), $"A door of {name} can be hacked.");
                Assert.That(em.HasComponent<NoDeconstructComponent>(door), $"A door of {name} can be taken apart.");
                Assert.That(em.HasComponent<NoDeconstructComponent>(FindOn(em, yard, "VendingMachineSnack")), $"A vendor of {name} can be taken apart.");

                // ProtectedGrid
                Assert.That(tiles.DeconstructTile(TileWhere(def => def.ID == "Plating")), Is.False, $"The plating of {name} can be cut away.");

                // WGBlastproofFloors, then the same blast without it.
                bool Breaks()
                {
                    var broken = new List<(Vector2i GridIndices, Tile Tile)>();
                    explosions.DamageFloorTile(TileWhere(def => def.BaseTurf == "Plating" && !def.Indestructible), 1000f, 1, false, broken,
                        server.ProtoMan.Index(Blast));
                    return broken.Count > 0;
                }

                Assert.That(Breaks(), Is.False, $"A blast breaks the floors of {name}.");
                em.RemoveComponent<WGBlastproofFloorsComponent>(yard);
                Assert.That(Breaks(), Is.True, "The blast in this test should break an ordinary floor.");

                // InitRepairSnapshot, and a rebuilt wall is protected like the one it replaces.
                var wall = FindOn(em, yard, "WallReinforced");
                var at = em.GetComponent<TransformComponent>(wall).LocalPosition;
                em.DeleteEntity(wall);
                foreach (var item in drydock.BuildFreeRepairItems(yard).Where(item => item.Kind == WGDrydockWorkKind.Entity).ToList())
                {
                    drydock.ApplyItem(yard, item);
                }

                var there = new List<EntityUid>();
                maps.GetAnchoredEntities((yard, grid), new Vector2i((int) MathF.Floor(at.X), (int) MathF.Floor(at.Y)), there);
                var rebuilt = there.Where(uid => em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "WallReinforced").ToList();
                Assert.That(rebuilt, Has.Count.EqualTo(1), $"The wall of {name} wasn't rebuilt from a blueprint.");
                Assert.That(em.HasComponent<GodmodeComponent>(rebuilt[0]), "The rebuilt wall can be damaged.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A ship booked at one yard that calls the other sees the yard it called: its berth and its price, which is what an
    /// order there costs.
    /// </summary>
    [Test]
    public async Task CallingTheOtherYardShowsItsOwnPrices()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var drydock = server.System<WGDrydockSystem>();
        var market = server.System<WGTradeMarketSystem>();

        await server.WaitAssertion(() =>
        {
            var (map, first, second) = SpawnYards(pair, 7);
            var payer = DrydockTest.CreatePayer(pair, map);
            var ship = DrydockTest.CreateDamagedShip(pair, map, new Vector2(0f, 500f));
            var firstOp = DrydockTest.FindOperator(pair, first);
            var secondOp = DrydockTest.FindOperator(pair, second);

            // The first yard is out of parts, so the same repair costs more there.
            market.SetVendorStock(first, ShipComponents, 0);
            market.SetVendorStock(second, ShipComponents, (int) market.Profile(second).StockTarget);

            EntityUid? YardOf(WGDrydockConsoleState state) => em.GetComponent<TransformComponent>(em.GetEntity(state.BerthConsole!.Value)).GridUid;

            drydock.Book(firstOp, em.GetComponent<WGDrydockOperatorComponent>(firstOp), ship, null, payer, null);
            var atFirst = drydock.BuildOperatorState(firstOp, ship, payer);
            Assert.That(YardOf(atFirst), Is.EqualTo(first));

            var atSecond = drydock.BuildOperatorState(secondOp, ship, payer);
            Assert.That(YardOf(atSecond), Is.EqualTo(second), "The window should show a berth at the yard that was called.");
            Assert.That(atSecond.RepairPrice, Is.GreaterThan(0).And.LessThan(atFirst.RepairPrice), "The window should show the called yard's price.");
            Assert.That(atSecond.BookedBerth, Does.Contain(em.GetComponent<MetaDataComponent>(first).EntityName),
                "The booking should be named as the other yard's.");

            drydock.Book(secondOp, em.GetComponent<WGDrydockOperatorComponent>(secondOp), ship, null, payer, null);
            Assert.That(BookedConsole(em, ship), Is.EqualTo(em.GetEntity(atSecond.BerthConsole!.Value)), "The order should take the berth shown.");
            Assert.That(drydock.BuildOperatorState(secondOp, ship, payer).RepairPrice, Is.EqualTo(atSecond.RepairPrice), "The price shouldn't change with the order.");
        });

        await pair.CleanReturnAsync();
    }
}
