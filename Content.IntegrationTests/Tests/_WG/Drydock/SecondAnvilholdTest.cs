#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._NF.GameRule;
using Content.Server._WG.Drydock;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Shared._WG.Drydock;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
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

    /// <summary>Spawns both yards as round start does, the second listed first, and returns their grids.</summary>
    private static (EntityUid First, EntityUid Second) SpawnYards(TestPair pair, MapId map, int seed)
    {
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
            return (Yard(First.Id), Yard(Second.Id));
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
                maps.CreateMap(out var mapId);
                var (first, second) = SpawnYards(pair, mapId, seed);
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
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var damageable = server.System<DamageableSystem>();

        await server.WaitAssertion(() =>
        {
            var (first, second) = SpawnYards(pair, map.MapId, 7);
            var payer = DrydockTest.CreatePayer(pair, map.MapId);
            var blunt = new DamageSpecifier(server.ProtoMan.Index(Blunt), FixedPoint2.New(20));

            FixedPoint2 Hit(EntityUid grid, string wallProto)
            {
                var wall = FindOn(em, grid, wallProto);
                damageable.TryChangeDamage(wall, blunt, ignoreResistances: true);
                return em.GetComponent<DamageableComponent>(wall).TotalDamage;
            }

            var booked = new List<(EntityUid Yard, EntityUid Ship, EntityUid Console)>();
            foreach (var yard in new[] { first, second })
            {
                var ship = DrydockTest.CreateDamagedShip(pair, map.MapId, new Vector2(0f, 500f + booked.Count * 100f));
                var op = DrydockTest.FindOperator(pair, yard);
                drydock.Book(op, em.GetComponent<WGDrydockOperatorComponent>(op), ship, null, payer, null);

                var bookings = em.EntityQueryEnumerator<WGDrydockBookingComponent>();
                var console = EntityUid.Invalid;
                while (bookings.MoveNext(out var uid, out var booking))
                {
                    if (booking.Ship == ship)
                        console = uid;
                }

                Assert.That(console.IsValid(), $"{em.ToPrettyString(yard)} took no booking.");
                Assert.That(em.GetComponent<TransformComponent>(console).GridUid, Is.EqualTo(yard), "The berth should be at the yard that was called.");
                Assert.That(em.GetComponent<WGDrydockGuideComponent>(ship).Station, Is.EqualTo(yard), "The guide should lead to that yard.");
                booked.Add((yard, ship, console));
            }

            foreach (var (yard, ship, console) in booked)
            {
                Assert.That(em.HasComponent<WGDrydockBookingComponent>(console), "A booking at one yard shouldn't end one at the other.");
                Assert.That(Hit(yard, "WallReinforced"), Is.EqualTo(FixedPoint2.Zero), $"A wall of {em.ToPrettyString(yard)} took damage.");

                var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
                Assert.That(drydock.TryGetBerth(console, comp, out var berth), "The booked berth needs cranes.");
                DrydockTest.PlaceOver(pair, ship, yard, berth.Area.Center);
                Assert.That(drydock.GetBerthedShip(console, comp), Is.EqualTo(ship), "The ship should be in its berth.");
                Assert.That(Hit(ship, "WallSolid"), Is.GreaterThan(FixedPoint2.Zero), "A ship in a berth should still take damage.");
            }
        });

        await pair.CleanReturnAsync();
    }
}
