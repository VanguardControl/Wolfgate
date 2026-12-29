#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._WG.BoltedResearch;
using Content.Server._WG.Warheads;
using Content.Server._WG.Xenonids.Acid;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Singularity.EntitySystems;
using Content.Shared._Mono.NoDeconstruct;
using Content.Shared._Mono.NoHack;
using Content.Shared._WG.Warheads;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Emag.Systems;
using Content.Shared.Emp;
using Content.Shared.FixedPoint;
using Content.Shared.RCD.Components;
using Content.Shared.Research.Components;
using Content.Shared.Singularity.Components;
using Content.Shared.Tools.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.BoltedResearch;

/// <summary>Sevastopol's mapped research machines can't be broken, taken apart or carried off; ordinary ones still can.</summary>
[TestFixture]
[TestOf(typeof(WGBoltedResearchSystem))]
public sealed class BoltedResearchTest
{
    private static readonly ResPath Sevastopol = new("/Maps/_Mono/POI/sevastopol.yml");

    private static readonly ProtoId<DamageTypePrototype> Structural = "Structural";

    private const string Server = "WGSevastopolResearchServer";

    /// <summary>Each mapped prototype and how many of it the station has.</summary>
    private static readonly Dictionary<string, int> Mapped = new()
    {
        { Server, 1 },
        { "WGSevastopolDataFarm", 2 },
        { "WGSevastopolDiskTerminal", 2 },
        { Printer, 1 },
    };

    private static readonly string[] Ordinary =
    {
        "DatafarmResearchFaction200", "ComputerTechnologyDiskTerminal", "TechDiskPrinter",
    };

    private static readonly string[] ToolQualities =
    {
        "Anchoring", "Prying", "Screwing", "Cutting", "Welding", "Pulsing",
    };

    /// <summary>The one that runs on high voltage and has to be supplied; the others need no power.</summary>
    private const string Printer = "WGSevastopolTechDiskPrinter";

    private readonly record struct Spot(EntityUid Uid, Vector2 Position);

    private static async Task<(EntityUid Grid, List<Spot> Machines)> Load(TestPair pair)
    {
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(map.MapId, Sevastopol, out var loaded, offset: new Vector2(500f, 500f)), Is.True);
            grid = loaded!.Value.Owner;
        });
        await server.WaitRunTicks(5);

        var machines = new List<Spot>();
        await server.WaitAssertion(() =>
        {
            var counts = Mapped.Keys.ToDictionary(id => id, _ => 0);
            var query = em.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.GridUid != grid || meta.EntityPrototype?.ID is not { } id)
                    continue;

                Assert.That(Ordinary, Does.Not.Contain(id), "The station should map only its own research machines.");
                if (!counts.ContainsKey(id))
                    continue;

                counts[id]++;
                machines.Add(new Spot(uid, xform.LocalPosition));
            }

            Assert.That(counts, Is.EquivalentTo(Mapped));
        });

        // The power net only marks receivers powered when it next runs, every half second.
        var powered = false;
        for (var tick = 0; tick < 60 && !powered; tick++)
        {
            await server.WaitRunTicks(1);
            await server.WaitPost(() => powered = machines.All(m =>
                !em.TryGetComponent(m.Uid, out ApcPowerReceiverComponent? receiver) || receiver.Powered));
        }

        return (grid, machines);
    }

    private static void Damage(TestPair pair, EntityUid uid, int amount)
    {
        var server = pair.Server;
        server.System<DamageableSystem>().TryChangeDamage(uid,
            new DamageSpecifier(server.ProtoMan.Index(Structural), FixedPoint2.New(amount)), ignoreResistances: true);
    }

    private static bool ToolRefused(IEntityManager em, EntityUid uid, string quality)
    {
        var attempt = new ToolUseAttemptEvent(EntityUid.Invalid, 0f, EntityUid.Invalid, new[] { quality });
        em.EventBus.RaiseLocalEvent(uid, attempt);
        return attempt.Cancelled;
    }

    private static void AssertBoltedDown(IEntityManager em, EntityUid grid, List<Spot> machines, string after)
    {
        var server = machines.Single(m => em.GetComponent<MetaDataComponent>(m.Uid).EntityPrototype?.ID == Server).Uid;
        foreach (var (uid, position) in machines)
        {
            Assert.That(em.EntityExists(uid), Is.True, $"A research machine was deleted {after}.");
            var xform = em.GetComponent<TransformComponent>(uid);
            var name = em.ToPrettyString(uid);
            Assert.That(xform.Anchored, Is.True, $"{name} came loose {after}.");
            Assert.That(xform.GridUid, Is.EqualTo(grid), $"{name} left the station {after}.");
            Assert.That(xform.LocalPosition, Is.EqualTo(position), $"{name} moved {after}.");
            Assert.That(em.GetComponent<DamageableComponent>(uid).TotalDamage, Is.EqualTo(FixedPoint2.Zero), $"{name} was damaged {after}.");

            if (em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID != Printer)
                Assert.That(em.GetComponent<ApcPowerReceiverComponent>(uid).Powered, Is.True, $"{name} has no power {after}.");

            if (em.TryGetComponent(uid, out ResearchClientComponent? client))
                Assert.That(client.Server, Is.EqualTo(server), $"{name} lost its research server {after}.");
        }
    }

    [Test]
    public async Task SevastopolsMachinesStay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = server.System<SharedMapSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var (grid, machines) = await Load(pair);

        await server.WaitAssertion(() =>
        {
            AssertBoltedDown(em, grid, machines, "at map load");

            var emag = em.Spawn("Emag", MapCoordinates.Nullspace);
            foreach (var (uid, _) in machines)
            {
                var name = em.ToPrettyString(uid);
                Damage(pair, uid, 1_000_000);

                foreach (var quality in ToolQualities)
                    Assert.That(ToolRefused(em, uid, quality), Is.True, $"{name} takes {quality} tools.");

                Assert.That(em.HasComponent<NoDeconstructComponent>(uid), Is.True, $"{name} can be deconstructed.");
                Assert.That(em.HasComponent<NoHackComponent>(uid), Is.True, $"{name} can be hacked.");
                Assert.That(em.HasComponent<RCDDeconstructableComponent>(uid), Is.False, $"{name} can be taken apart by an RCD.");
                Assert.That(server.System<XenoAcidSystem>().TryGetCorrodible(uid, out _), Is.False, $"Acid melts {name}.");
                Assert.That(server.System<SharedEmpSystem>().TryEmpEffects(uid, 100_000f, TimeSpan.FromSeconds(60)), Is.False, $"An EMP affects {name}.");
                Assert.That(server.System<EmagSystem>().TryEmagEffect(emag, emag, uid), Is.False, $"{name} can be emagged.");
            }

            var hole = em.Spawn("Singularity", MapCoordinates.Nullspace);
            var horizon = em.GetComponent<EventHorizonComponent>(hole);
            foreach (var (uid, _) in machines)
            {
                Assert.That(server.System<EventHorizonSystem>().CanConsumeEntity(hole, uid, horizon), Is.False,
                    $"A singularity eats {em.ToPrettyString(uid)}.");
            }

            em.DeleteEntity(hole);
            AssertBoltedDown(em, grid, machines, "by damage");

            foreach (var (uid, _) in machines)
                xforms.Unanchor(uid);
        });
        await server.WaitRunTicks(3);

        // The floor each machine stands on, and an open tile beside the server that nothing protects.
        var floors = new Dictionary<Vector2i, Tile>();
        Vector2i control = default;

        await server.WaitAssertion(() =>
        {
            AssertBoltedDown(em, grid, machines, "after being unbolted");

            var gridComp = em.GetComponent<MapGridComponent>(grid);
            foreach (var (uid, _) in machines)
            {
                var indices = map.CoordinatesToTile(grid, gridComp, em.GetComponent<TransformComponent>(uid).Coordinates);
                floors[indices] = map.GetTileRef(grid, gridComp, indices).Tile;
                if (em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == Server)
                    control = indices + new Vector2i(1, 0);
            }

            Assert.That(floors.ContainsKey(control), Is.False, "The control tile is under a machine.");
            foreach (var indices in floors.Keys)
                map.SetTile(grid, gridComp, indices, Tile.Empty);
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            AssertBoltedDown(em, grid, machines, "after its floor was destroyed");
            AssertFloors(pair, grid, floors, "after it was destroyed");
            Assert.That(TileAt(pair, grid, control).IsEmpty, Is.False, "There is no floor at the control tile to blow up.");

            var server0 = machines.Single(m => em.GetComponent<MetaDataComponent>(m.Uid).EntityPrototype?.ID == Server).Uid;
            server.System<ExplosionSystem>().QueueExplosion(xforms.GetMapCoordinates(server0), "Default", 5000f, 5f, 100f, null);
        });

        var before = Tile.Empty;
        await server.WaitPost(() => before = TileAt(pair, grid, control));
        var blown = false;
        for (var tick = 0; tick < 300 && !blown; tick++)
        {
            await server.WaitRunTicks(1);
            await server.WaitPost(() => blown = !TileAt(pair, grid, control).Equals(before));
        }

        // The rest of the blast, and whatever it knocked loose.
        await server.WaitRunTicks(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(blown, Is.True, "The explosion never broke the unprotected control tile.");
            AssertBoltedDown(em, grid, machines, "by an explosion");
            AssertFloors(pair, grid, floors, "after an explosion");

            // Lay the control tile again for the warhead.
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            map.SetTile(grid, em.GetComponent<MapGridComponent>(grid), control, new Tile(plating));
            Assert.That(TileAt(pair, grid, control).IsEmpty, Is.False, "The control tile couldn't be laid again.");

            // Ground zero of a warhead, which deletes what it reaches, floor included.
            foreach (var (uid, _) in machines.ToArray())
                server.System<WGWarheadSystem>().Erase(xforms.GetMapCoordinates(uid), 3f);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            AssertBoltedDown(em, grid, machines, "by a warhead");
            AssertFloors(pair, grid, floors, "after a warhead");
            Assert.That(TileAt(pair, grid, control).IsEmpty, Is.True, "The warhead left the unprotected control tile.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A grid-deleting warhead spares a grid with a bolted machine and still deletes one without.</summary>
    [Test]
    public async Task DeleteGridSparesAGridWithABoltedMachine()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var testMap = await pair.CreateTestMap();
        var payload = new WGWarheadPayload
        {
            DeleteGrid = true,
            EraseRadius = 32f,
            ExplosionType = "Default",
            TotalIntensity = 5000f,
            MaxIntensity = 100f,
            DetonationSound = null,
        };

        EntityUid held = default, bare = default, machine = default, first = default, second = default;
        var machineTile = new Vector2i(2, 2);
        var control = new Vector2i(6, 2);
        Tile floor = default;
        Vector2 position = default;

        await server.WaitPost(() =>
        {
            held = DrydockTest.CreateShip(pair, testMap.MapId, new Vector2(300f, 300f));
            DrydockTest.SetFloor(pair, held, 9);
            bare = DrydockTest.CreateShip(pair, testMap.MapId, new Vector2(600f, 300f));
            DrydockTest.SetFloor(pair, bare, 9);
            machine = DrydockTest.SpawnAnchored(pair, held, "WGSevastopolDataFarm", machineTile);
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            floor = TileAt(pair, held, machineTile);
            position = em.GetComponent<TransformComponent>(machine).LocalPosition;
            Assert.That(TileAt(pair, held, control).IsEmpty, Is.False, "The held grid has no control tile.");

            first = em.SpawnAttachedTo("CrowbarRed", new EntityCoordinates(held, 6.5f, 6.5f));
            server.System<WGWarheadSystem>().Detonate(first, payload, null);
            second = em.SpawnAttachedTo("CrowbarRed", new EntityCoordinates(bare, 6.5f, 6.5f));
            server.System<WGWarheadSystem>().Detonate(second, payload, null);
        });
        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(bare), Is.True, "A grid with no bolted machine survived a grid-deleting warhead.");
            Assert.That(em.EntityExists(held), Is.True, "The warhead deleted a grid that holds a bolted machine.");
            Assert.That(em.EntityExists(machine), Is.True, "The warhead deleted the bolted machine.");
            var xform = em.GetComponent<TransformComponent>(machine);
            Assert.That(xform.Anchored, Is.True, "The bolted machine came loose.");
            Assert.That(xform.GridUid, Is.EqualTo(held), "The bolted machine left its grid.");
            Assert.That(xform.LocalPosition, Is.EqualTo(position), "The bolted machine moved.");
            Assert.That(TileAt(pair, held, machineTile), Is.EqualTo(floor), "The floor under the bolted machine is gone.");
            Assert.That(TileAt(pair, held, control).IsEmpty, Is.True, "The warhead left the unprotected floor.");
            Assert.That(em.Deleted(first), Is.True, "The warhead on the kept grid is still there.");
            Assert.That(em.Deleted(second), Is.True, "The warhead on the deleted grid is still there.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An immovable rod goes through an ordinary machine. A bolted one, and the floor the rod strips, comes back.</summary>
    [Test]
    public async Task RodsLeaveBoltedMachines()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var testMap = await pair.CreateTestMap();
        EntityUid grid = default, bolted = default, ordinary = default;

        await server.WaitPost(() =>
        {
            grid = DrydockTest.CreateShip(pair, testMap.MapId, new Vector2(300f, 300f));
            DrydockTest.SetFloor(pair, grid, 12);
            bolted = DrydockTest.SpawnAnchored(pair, grid, "WGSevastopolDataFarm", new Vector2i(2, 2));
            ordinary = DrydockTest.SpawnAnchored(pair, grid, Ordinary[0], new Vector2i(9, 9));
        });
        await server.WaitRunTicks(3);

        var tile = new Vector2i(2, 2);
        Tile floor = default;
        EntityUid first = default, second = default;
        await server.WaitPost(() =>
        {
            floor = TileAt(pair, grid, tile);
            first = em.SpawnAttachedTo("ImmovableRod", em.GetComponent<TransformComponent>(bolted).Coordinates);
            second = em.SpawnAttachedTo("ImmovableRod", em.GetComponent<TransformComponent>(ordinary).Coordinates);
        });

        var hit = false;
        for (var tick = 0; tick < 60 && !hit; tick++)
        {
            await server.WaitRunTicks(1);
            await server.WaitPost(() => hit = em.Deleted(ordinary));
        }

        // A rod strips the floor it crosses, so take them away before looking.
        await server.WaitPost(() =>
        {
            em.DeleteEntity(first);
            em.DeleteEntity(second);
        });

        var back = false;
        for (var tick = 0; tick < 60 && !back; tick++)
        {
            await server.WaitRunTicks(1);
            await server.WaitPost(() => back = em.EntityExists(bolted)
                && em.GetComponent<TransformComponent>(bolted).Anchored
                && TileAt(pair, grid, tile).Equals(floor));
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(hit, Is.True, "The rod never destroyed the ordinary machine.");
            Assert.That(em.EntityExists(bolted), Is.True, "The rod destroyed the bolted machine.");
            Assert.That(em.GetComponent<TransformComponent>(bolted).Anchored, Is.True, "The bolted machine was left loose.");
            Assert.That(TileAt(pair, grid, tile), Is.EqualTo(floor), "The floor under the bolted machine stayed gone.");
        });
        await pair.CleanReturnAsync();
    }

    private static Tile TileAt(TestPair pair, EntityUid grid, Vector2i indices)
    {
        var server = pair.Server;
        return server.System<SharedMapSystem>().GetTileRef(grid, server.EntMan.GetComponent<MapGridComponent>(grid), indices).Tile;
    }

    private static void AssertFloors(TestPair pair, EntityUid grid, Dictionary<Vector2i, Tile> floors, string after)
    {
        foreach (var (indices, tile) in floors)
            Assert.That(TileAt(pair, grid, indices), Is.EqualTo(tile), $"The floor at {indices} isn't back {after}.");
    }

    [Test]
    public async Task OrdinaryMachinesStillBreakAndMove()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = server.System<SharedMapSystem>();
        var testMap = await pair.CreateTestMap();
        EntityUid grid = default;
        var machines = new List<EntityUid>();

        await server.WaitPost(() =>
        {
            grid = DrydockTest.CreateShip(pair, testMap.MapId, new Vector2(300f, 300f));
            DrydockTest.SetFloor(pair, grid, 12);
            for (var i = 0; i < Ordinary.Length; i++)
                machines.Add(DrydockTest.SpawnAnchored(pair, grid, Ordinary[i], new Vector2i(2 + i * 4, 4)));
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            foreach (var uid in machines)
            {
                var name = em.ToPrettyString(uid);
                Damage(pair, uid, 50);
                Assert.That(em.GetComponent<DamageableComponent>(uid).TotalDamage, Is.GreaterThan(FixedPoint2.Zero), $"{name} takes no damage.");
                Assert.That(em.HasComponent<WGBoltedResearchComponent>(uid), Is.False);
                Assert.That(em.HasComponent<NoDeconstructComponent>(uid), Is.False, $"{name} can't be deconstructed.");
                Assert.That(server.System<XenoAcidSystem>().TryGetCorrodible(uid, out _), Is.True, $"Acid can't melt {name}.");
            }

            // The printer takes no tools anywhere; the other two still do.
            Assert.That(ToolRefused(em, machines[1], "Anchoring"), Is.False, "An ordinary disk terminal can't be unwrenched.");

            var gridComp = em.GetComponent<MapGridComponent>(grid);
            foreach (var uid in machines)
                map.SetTile(grid, gridComp, map.CoordinatesToTile(grid, gridComp, em.GetComponent<TransformComponent>(uid).Coordinates), Tile.Empty);
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            foreach (var uid in machines)
                Assert.That(em.GetComponent<TransformComponent>(uid).Anchored, Is.False, $"{em.ToPrettyString(uid)} didn't come loose.");
        });
        await pair.CleanReturnAsync();
    }
}
