using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Strange;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

[TestFixture]
[TestOf(typeof(WGConvoySystem))]
public sealed class CathedralConvoyTest
{
    /// <summary>Five hulls stand in a line and go on together while nobody sees them, with whoever is aboard.</summary>
    [Test]
    public async Task TheyGoOnUnseen()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var ent = server.EntMan;
        var transform = ent.System<SharedTransformSystem>();
        var maps = ent.System<SharedMapSystem>();
        var convoy = ent.System<WGConvoySystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 4);
        var land = ent.GetComponent<WGCathedralLandComponent>(ground);

        // A small world has no way for them: along the north of it, then.
        var way = Enumerable.Range(0, 30).Select(i => new WGConvoyStop(new Vector2i(i * 6 - 84, 85), 1)).ToList();
        await server.WaitPost(() =>
        {
            Assert.That(convoy.Line, Is.Empty);
            convoy.SetOut(ground, land.Origin, way);
        });
        await CathedralTestGround.Done(pair, () => convoy.Line.Count == 5);
        EntityUid third = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(convoy.Line, Has.Count.EqualTo(5));
            var hulls = convoy.Line.Select(ship => transform.GetWorldMatrix(ship).TransformBox(ship.Comp.LocalAABB)).ToList();
            for (var i = 0; i < 5; i++)
            {
                Assert.That(MathF.Min(hulls[i].Width, hulls[i].Height), Is.LessThanOrEqualTo(WGCathedralPlanner.ConvoyHalfWide * 2f + 1f), $"Hull {i} is too wide.");
                Assert.That(MathF.Max(hulls[i].Width, hulls[i].Height), Is.LessThanOrEqualTo(WGCathedralPlanner.ConvoyHalfLong * 2f + 1f), $"Hull {i} is too long.");
                Assert.That(hulls[i].Width, Is.GreaterThan(hulls[i].Height), $"Hull {i} lies across the way.");
                for (var j = 0; j < i; j++)
                    Assert.That(hulls[i].Enlarged(-0.1f).Intersects(hulls[j]), Is.False, $"{i} stands in {j}.");
            }

            // On, until all of them are on one stretch of it.
            for (var i = 0; i < 22; i++)
                Assert.That(convoy.GoOn(), Is.True);

            third = convoy.Line[2];
        });

        // Aboard one of them: it goes, and they with it.
        var deck = Vector2.Zero;
        await server.WaitPost(() =>
        {
            var grid = ent.GetComponent<MapGridComponent>(third);
            var bare = maps.GetAllTiles(third, grid).First(tile => !maps.GetAnchoredEntities(third, grid, tile.GridIndices).MoveNext(out _));
            deck = bare.GridIndices + new Vector2(0.5f, 0.5f);
        });
        var viewer = await PlanetFixture.AttachViewer(pair, ground, transform.GetWorldPosition(third));
        await server.WaitPost(() => transform.SetCoordinates(viewer, new EntityCoordinates(third, deck)));
        await PlanetFixture.RunWorldSeconds(pair, 0.5f);
        await server.WaitAssertion(() =>
        {
            var (was, stood) = (transform.GetWorldPosition(third), transform.GetWorldPosition(viewer));
            Assert.That(convoy.GoOn(), Is.True, "They don't go with somebody aboard.");
            Assert.That((transform.GetWorldPosition(third) - was - new Vector2(6f, 0f)).Length(), Is.LessThan(0.1f));
            Assert.That((transform.GetWorldPosition(viewer) - stood - new Vector2(6f, 0f)).Length(), Is.LessThan(0.1f), "They leave whoever is aboard behind.");

            // Seen from the ground they stand still.
            var hull = transform.GetWorldMatrix(third).TransformBox(ent.GetComponent<MapGridComponent>(third).LocalAABB);
            transform.SetCoordinates(viewer, new EntityCoordinates(ground, hull.Center - new Vector2(0f, hull.Height / 2f + 12f)));
            Assert.That(convoy.GoOn(), Is.False, "They go while somebody looks.");
            transform.SetCoordinates(viewer, new EntityCoordinates(ground, hull.Center - new Vector2(0f, hull.Height / 2f + 25f)));
            Assert.That(convoy.GoOn(), Is.True, "They don't go when nobody looks.");
        });

        // Whoever walks on the roads needn't go round something that is elsewhere in a moment.
        var table = ent.GetComponent<WGTimetableComponent>(ground);
        await CathedralTestGround.Done(pair, () => table.Ships.Count == 5);
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(table.Ships.Keys, Is.EquivalentTo(convoy.Line.Select(ship => ship.Owner)));
            Assert.That(table.Rounded, Is.Empty, "They go round the Convoy.");
        });
        await pair.CleanReturnAsync();
    }
}
