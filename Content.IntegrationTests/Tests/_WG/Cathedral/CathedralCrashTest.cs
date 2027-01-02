#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Folding;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Flight;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Planets.Flight;
using Content.Shared.Shuttles.Components;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>A ship that comes down on the Shard with no engines.</summary>
[TestFixture]
public sealed class CathedralCrashTest
{
    /// <summary>One that falls on a chapel goes through its walls. The church's hold, whether she falls on it or slides into it, and so does what nothing would put back in there.</summary>
    [Test]
    public async Task ACrashSparesTheChurch()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var (network, ground) = await CathedralWorldTest.Build(pair, 3);
        var transform = em.System<SharedTransformSystem>();
        var land = em.GetComponent<WGCathedralLandComponent>(ground);
        MapId above = default, on = default;
        await server.WaitPost(() =>
        {
            above = em.GetComponent<MapComponent>(em.GetComponent<WGPlanetNetworkComponent>(network).Layers[2]).MapId;
            on = em.GetComponent<MapComponent>(ground).MapId;
        });

        // What stands within some tiles of a place: what no crash may break, or the walls it may.
        async Task<List<string>> Stands(Vector2 at, float reach, bool spared)
        {
            var found = new List<string>();
            await server.WaitPost(() =>
            {
                em.System<WGFoldSystem>().LayAround(new EntityCoordinates(ground, at), reach);
                var things = em.EntityQueryEnumerator<TransformComponent, MetaDataComponent>();
                while (things.MoveNext(out var uid, out var xform, out var meta))
                {
                    if (xform.ParentUid == ground && xform.Anchored && em.HasComponent<FTLSmashImmuneComponent>(uid) == spared
                        && (spared || em.System<TagSystem>().HasTag(uid, "Wall")) && (xform.LocalPosition - at).Length() < reach)
                        found.Add($"{meta.EntityPrototype?.ID} at {xform.LocalPosition.Floored() - land.Origin}");
                }
            });
            return found;
        }

        Vector2 Middle(EntityUid grid)
        {
            return Vector2.Transform(em.GetComponent<MapGridComponent>(grid).LocalAABB.Center, transform.GetWorldMatrix(grid));
        }

        // Puts a ship over a place with nothing to hold her up, or on the ground there and sliding, and waits for what is left of her to lie still.
        async Task<List<EntityUid>> Crash(Vector2 at, Angle turn, Vector2? slides = null)
        {
            var before = new HashSet<EntityUid>();
            await server.WaitPost(() => before.UnionWith(em.AllEntities<MapGridComponent>().Select(grid => grid.Owner)));
            var hull = await PlanetFixture.BuildHull(pair, slides == null ? above : on, at - new Vector2(60f, 0f));
            await PlanetFixture.RemoveOrdinaryThrusters(pair, hull);
            await server.WaitPost(() =>
            {
                transform.SetWorldPositionRotation(hull, at - turn.RotateVec(new Vector2(7.5f)), turn);
                if (slides is not { } speed)
                    return;

                em.System<SharedPhysicsSystem>().SetLinearVelocity(hull, speed);
                em.System<WGFlightSystem>().HardLanding((hull, em.GetComponent<MapGridComponent>(hull)), 0.3f);
            });

            var wreck = new List<EntityUid>();
            var still = false;
            for (var second = 0; second < 60 && !still; second++)
            {
                await PlanetFixture.RunWorldSeconds(pair, 1f);
                await server.WaitPost(() =>
                {
                    wreck = em.AllEntities<MapGridComponent>().Select(grid => grid.Owner).Where(grid => !before.Contains(grid)).ToList();
                    still = em.GetComponent<TransformComponent>(hull).MapUid == ground
                            && wreck.All(part => !em.HasComponent<WGSkidComponent>(part) && em.GetComponent<PhysicsComponent>(part).LinearVelocity.Length() < 0.1f);
                });
            }

            Assert.That(still, Is.True, "The wreck never lies still.");
            return wreck;
        }

        var middle = (Vector2) land.Origin + new Vector2(0.5f);
        foreach (var (what, at, slides) in new (string, Vector2, Vector2?)[]
                 {
                     ("falls on the west wall", new Vector2(-28f, -12f), null),
                     ("falls on the altar", new Vector2(2f, 34f), null),
                     ("slides into the west wall", new Vector2(-46f, -12f), new Vector2(9f, 1f)),
                 })
        {
            var stood = await Stands(middle + at, 30f, true);
            var wreck = await Crash(middle + at, Angle.FromDegrees(20), slides);
            var stands = await Stands(middle + at, 30f, true);
            Assert.That(stood, Has.Count.GreaterThan(50));
            Assert.That(stood.Except(stands), Is.Empty, $"The church loses something to a ship that {what}.");
            await server.WaitAssertion(() =>
            {
                foreach (var part in wreck)
                {
                    Assert.That((Middle(part) - middle - at).Length(), Is.LessThan(40f), $"A piece of a ship that {what} is thrown right across the land.");
                    Assert.That(slides == null || (Middle(part) - middle).X < -34f, Is.True, "She slides through the wall.");
                    em.DeleteEntity(part);
                }
            });
        }

        var over = middle + (Vector2) land.Plan!.Chapels.First(chapel => chapel.Kind == WGCathedralChapelKind.Cells).Centre;
        var had = await Stands(over, 12f, false);
        await Crash(over, Angle.FromDegrees(20));
        Assert.That(await Stands(over, 12f, false), Has.Count.LessThan(had.Count - 5), "A ship comes down on a chapel and breaks next to nothing.");
        await pair.CleanReturnAsync();
    }
}
