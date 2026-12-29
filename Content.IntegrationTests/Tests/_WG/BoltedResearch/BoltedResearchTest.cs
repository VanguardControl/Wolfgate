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

        await server.WaitAssertion(() =>
        {
            AssertBoltedDown(em, grid, machines, "after being unbolted");

            var gridComp = em.GetComponent<MapGridComponent>(grid);
            foreach (var (uid, _) in machines)
                map.SetTile(grid, gridComp, map.CoordinatesToTile(grid, gridComp, em.GetComponent<TransformComponent>(uid).Coordinates), Tile.Empty);
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            AssertBoltedDown(em, grid, machines, "after its floor was destroyed");

            var at = xforms.GetMapCoordinates(machines[0].Uid);
            server.System<ExplosionSystem>().QueueExplosion(at, "Default", 5000f, 5f, 100f, null);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            AssertBoltedDown(em, grid, machines, "by an explosion");

            // Ground zero of a warhead, which deletes what it reaches, floor included.
            foreach (var (uid, _) in machines.ToArray())
                server.System<WGWarheadSystem>().Erase(xforms.GetMapCoordinates(uid), 3f);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() => AssertBoltedDown(em, grid, machines, "by a warhead"));
        await pair.CleanReturnAsync();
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
