#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Server._WG.Planets.Flight;
using Content.Server._WG.RoundSetup;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.CCVar;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>A crash start that comes down on the Shard, and not on the world her crew were told of.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralCastawaySystem))]
public sealed class CathedralCastawayTest
{
    private const int First = 19201, Second = 19202, Third = 19203;

    /// <summary>
    /// No crash start is ever prepared over the Shard, and few are bound for it. One that is has its ground made, and all of her comes to rest on the part
    /// of it that was picked for her. One that falls before the ground has formed crashes where she was going, and so does one that isn't bound for it.
    /// </summary>
    [Test]
    public async Task SomeComeDownOnIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        await PlanetFixture.EnableFeature(pair);
        var (layers, _, _) = await PlanetFixture.BuildOwnedStack(pair);
        var map = await pair.CreateTestMap();
        var worlds = server.System<WGCathedralWorldSystem>();
        var crashes = server.System<WGCrashScenarioSystem>();
        var rules = server.ProtoMan.Index<WGCathedralPrototype>("WGCathedral");
        var (share, enabled) = (rules.CrashStarts, server.CfgMan.GetCVar(WGCathedralCVars.Enabled));
        Entity<WGCathedralWorldComponent> world = new(default, default!);
        EntityUid early = default, bound = default, other = default;
        WGPlanetNetworkComponent network = default!;
        try
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(share, Is.InRange(0.005f, 0.05f), "They are to be rare.");
                server.CfgMan.SetCVar(WGCathedralCVars.Enabled, true);
                server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
                server.CfgMan.SetCVar(PlanetCVars.Preload, true);
                server.CfgMan.SetCVar(PlanetCVars.Radius, 128);
                server.System<WGLatticeSystem>().Setup(map.MapUid);

                // As a round begins: the crew's ship hangs in orbit before the Shard has a gate.
                rules.CrashStarts = 1f;
                early = Prepare(First);
                bound = Prepare(Second);
                rules.CrashStarts = 0f;
                other = Prepare(Third);
                world = worlds.OpenGate(map.MapUid, new Vector2(110000f, 0f));
            });
            await CathedralTestGround.Done(pair, () => world.Comp.Network != null, 5);
            await server.WaitAssertion(() =>
            {
                Assert.That(world.Comp.Network, Is.Not.Null, "Nobody has its ground made.");
                network = em.GetComponent<WGPlanetNetworkComponent>(world.Comp.Network!.Value);
                Assert.That(worlds.GroundReady(world), Is.False);
            });
            Assert.That(await FallsFrom(pair, early), Is.EqualTo(layers[^1]), "She falls on a world that isn't there yet.");

            await CathedralTestGround.Done(pair, () => worlds.GroundReady(world), 5);
            await server.WaitAssertion(() => Assert.That(worlds.GroundReady(world), Is.True, "Its ground never forms."));
            Assert.That(await FallsFrom(pair, other), Is.EqualTo(layers[^1]), "Every one of them falls on it.");
            Assert.That(await FallsFrom(pair, bound), Is.EqualTo(network.OrbitMap), "She falls where she was going.");
            Box2 open = default;
            await server.WaitAssertion(() =>
            {
                var bounds = server.System<WGPlanetBoundsSystem>();
                Assert.That(bounds.IsHullInside(bound), Is.True);
                var needs = WGCastawayGround.Needs(bounds.HullCentre(bound), em.GetComponent<MapGridComponent>(bound).LocalAABB.Size,
                    server.System<TransformSystem>().GetWorldRotation(bound).ToWorldVec());
                open = new Box2(needs.Min(at => at.X), needs.Min(at => at.Y), needs.Max(at => at.X), needs.Max(at => at.Y));
            });

            var landed = EntityUid.Invalid;
            await CathedralTestGround.Done(pair, () =>
            {
                landed = em.AllEntities<WGCrashImpactComponent>().Select(one => one.Owner)
                    .FirstOrDefault(one => em.GetComponent<TransformComponent>(one).MapUid == network.GroundMap);
                return landed.IsValid();
            }, 30);
            Assert.That(landed.IsValid(), Is.True, "She never comes down.");

            // The ground that is picked for her is only of use if that is where she lies in the end.
            await CathedralTestGround.Done(pair, () => !Pieces().Any(em.HasComponent<WGSkidComponent>), 15);
            await server.WaitAssertion(() =>
            {
                var bounds = server.System<WGPlanetBoundsSystem>();
                Assert.That(Pieces().Count(), Is.GreaterThan(0));
                foreach (var piece in Pieces())
                {
                    Assert.That(open.Enlarged(3f).Contains(bounds.HullCentre(piece)), Is.True, $"{em.ToPrettyString(piece)} lies at {bounds.HullCentre(piece)}, and not in {open}.");
                }
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                rules.CrashStarts = share;
                server.CfgMan.SetCVar(WGCathedralCVars.Enabled, enabled);
            });
        }

        await PlanetFixture.Teardown(pair, layers);
        await pair.CleanReturnAsync();
        return;

        IEnumerable<EntityUid> Pieces()
        {
            return em.AllEntities<WGCrashScenarioComponent>().Where(one => one.Comp.LobbyId == Second && !em.Deleted(one.Owner)).Select(one => one.Owner);
        }

        EntityUid Prepare(int lobby)
        {
            Assert.That(crashes.TryPrepare(lobby, out _, out var reason), Is.True, reason);
            Assert.That(crashes.TryGetSpawn(lobby, out var spawn), Is.True);
            Assert.That(em.GetComponent<TransformComponent>(spawn.EntityId).MapUid, Is.EqualTo(layers[^1]), "She waits over the Shard.");
            return spawn.EntityId;
        }
    }

    /// <summary>Has a crew's ship fall, and gives the orbit that she falls out of.</summary>
    private static async Task<EntityUid?> FallsFrom(TestPair pair, EntityUid hull)
    {
        var em = pair.Server.EntMan;
        WGCrashScenarioComponent crash = default!;
        EntityUid? orbit = null;
        await pair.Server.WaitPost(() =>
        {
            crash = em.GetComponent<WGCrashScenarioComponent>(hull);
            (crash.Started, crash.DescendAt) = (true, pair.Server.ResolveDependency<IGameTiming>().CurTime);
        });
        await CathedralTestGround.Done(pair, () => crash.Descending);
        await pair.Server.WaitPost(() =>
        {
            if (em.TryGetComponent(em.GetComponent<TransformComponent>(hull).MapUid, out CEZTransitMapComponent? gap))
                orbit = gap.UpperMap;
        });
        return orbit;
    }

    /// <summary>An admin can have the next one fall on it, or the one that is waiting.</summary>
    [Test]
    public async Task AnAdminSendsOne()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        await PlanetFixture.EnableFeature(pair);
        var (layers, _, _) = await PlanetFixture.BuildOwnedStack(pair);
        var map = await pair.CreateTestMap();
        var worlds = server.System<WGCathedralWorldSystem>();
        var crashes = server.System<WGCrashScenarioSystem>();
        var rules = server.ProtoMan.Index<WGCathedralPrototype>("WGCathedral");
        var castaways = server.System<WGCathedralCastawaySystem>();
        var share = rules.CrashStarts;
        Entity<WGCathedralWorldComponent> world = new(default, default!);
        try
        {
            await server.WaitAssertion(() =>
            {
                rules.CrashStarts = 0f;
                server.System<WGLatticeSystem>().Setup(map.MapUid);
                world = worlds.OpenGate(map.MapUid, new Vector2(110000f, 0f));
            });

            // Worlds aren't made ahead here, so its ground is ready at once.
            foreach (var (lobby, waits) in new[] { (First, true), (Second, false) })
            {
                EntityUid hull = default;
                await server.WaitAssertion(() =>
                {
                    if (!waits)
                        castaways.Bind();
                    Assert.That(crashes.TryPrepare(lobby, out _, out var reason), Is.True, reason);
                    Assert.That(crashes.TryGetSpawn(lobby, out var spawn), Is.True);
                    hull = spawn.EntityId;
                    if (waits)
                        castaways.Bind();
                });
                await CathedralTestGround.Done(pair, () => world.Comp.Network != null && worlds.GroundReady(world), 5);
                var orbit = await FallsFrom(pair, hull);
                await server.WaitAssertion(() =>
                    Assert.That(orbit, Is.EqualTo(em.GetComponent<WGPlanetNetworkComponent>(world.Comp.Network!.Value).OrbitMap), "She falls where she was going."));
            }
        }
        finally
        {
            rules.CrashStarts = share;
        }

        await PlanetFixture.Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }
}
