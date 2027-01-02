#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using Content.IntegrationTests.Pair;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.NpcNav;

/// <summary>Paths over a planet's ground cross open country however far, and go round a ship that has landed on it.</summary>
[TestFixture]
[TestOf(typeof(PathfindingSystem))]
public sealed class GroundPathTest
{
    private static async Task<PathResultEvent> Ask(TestPair pair, EntityUid ground, Vector2 from, Vector2 to, float range = 0.5f)
    {
        var server = pair.Server;
        Task<PathResultEvent>? path = null;
        await server.WaitPost(() => path = server.System<PathfindingSystem>().GetPath(new EntityCoordinates(ground, from),
            new EntityCoordinates(ground, to), range, (int) CollisionGroup.MobLayer, (int) CollisionGroup.MobMask, CancellationToken.None));
        for (var i = 0; i < 600 && !path!.IsCompleted; i++)
        {
            await server.WaitRunTicks(1);
        }

        Assert.That(path!.IsCompleted, Is.True, $"The path from {from} to {to} was never answered.");
        return await path;
    }

    /// <summary>How near a path comes to a ship, in tiles: 0 is on her.</summary>
    private static float Nearest(TestPair pair, PathResultEvent path, EntityUid ship)
    {
        var transform = pair.Server.System<SharedTransformSystem>();
        return path.Path.Min(node => GroundTestKit.Off(pair, ship, transform.ToMapCoordinates(node.Coordinates).Position));
    }

    /// <summary>Open ground is crossed at an angle however far it is, by a way no longer than it has to be.</summary>
    [Test]
    public async Task FarOverOpenGround()
    {
        await using var pair = await PoolManager.GetServerClient();
        var (ground, _) = await GroundTestKit.Ground(pair);
        foreach (var to in new[] { new Vector2(20.5f, 20.5f), new Vector2(-30.5f, 30.5f), new Vector2(40.5f, -15.5f), new Vector2(50.5f, 50.5f) })
        {
            var from = new Vector2(-to.X * 0.8f, -to.Y * 0.8f);
            var path = await Ask(pair, ground, from, to);
            Assert.That(path.Result, Is.EqualTo(PathResult.Path), $"There was no way over open ground from {from} to {to}.");
            var least = MathF.Abs(to.X - from.X) + MathF.Abs(to.Y - from.Y);
            Assert.That(path.Path.Count, Is.LessThanOrEqualTo(least + 2f), $"The way from {from} to {to} was a long way round.");
        }

        await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(ground));
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<TestCaseData> Ships()
    {
        yield return new TestCaseData(new Vector2i(24, 14), 0d, null).SetName("{m}(Straight)");
        yield return new TestCaseData(new Vector2i(24, 14), 33d, null).SetName("{m}(Turned)");
        yield return new TestCaseData(new Vector2i(56, 30), 70d, null).SetName("{m}(Large)");
        yield return new TestCaseData(new Vector2i(36, 30), 20d, (Func<int, int, bool>) ((x, y) => x < 11 || y < 9 || y > 20)).SetName("{m}(Horseshoe)");
        yield return new TestCaseData(new Vector2i(36, 36), 45d, (Func<int, int, bool>) ((x, y) => x is > 12 and < 23 || y is > 12 and < 23)).SetName("{m}(Cross)");
    }

    /// <summary>A path from one side of a ship to the other goes round her, whichever way it is asked for.</summary>
    [Test]
    [TestCaseSource(nameof(Ships))]
    public async Task RoundAShip(Vector2i size, double degrees, Func<int, int, bool>? shape)
    {
        await using var pair = await PoolManager.GetServerClient();
        var (ground, id) = await GroundTestKit.Ground(pair);
        var ship = await GroundTestKit.Land(pair, id, new Vector2(0.3f, -0.2f), degrees, size, shape);
        foreach (var from in new[] { new Vector2(-40.5f, 2.5f), new Vector2(3.5f, 42.5f), new Vector2(-36.5f, -36.5f) })
        {
            var path = await Ask(pair, ground, from, -from);
            await pair.Server.WaitAssertion(() =>
            {
                Assert.That(path.Result, Is.EqualTo(PathResult.Path), $"There was no way round her from {from}.");
                Assert.That(Nearest(pair, path, ship), Is.GreaterThan(0.4f), $"The way from {from} leads over her.");
            });
        }

        // Once she is gone it is straight across again.
        await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(ship));
        var across = await Ask(pair, ground, new Vector2(-40.5f, 0.5f), new Vector2(40.5f, 0.5f));
        Assert.That(across.Path.Count, Is.LessThanOrEqualTo(83), "The way still went round a ship that had left.");
        await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(ground));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// What is right beside a ship, or in the bay between her arms, can be reached. What is under her can't, unless it is
    /// near enough to her edge for whoever asks.
    /// </summary>
    [Test]
    public async Task BesideAndUnderAShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var (ground, id) = await GroundTestKit.Ground(pair);
        // Two arms to the east with a bay ten tiles wide between them.
        var ship = await GroundTestKit.Land(pair, id, new Vector2(0f, 0f), 0, new Vector2i(36, 30), (x, y) => x < 11 || y < 10 || y >= 20);
        var from = new Vector2(-40.5f, 2.5f);
        foreach (var (to, range, reached) in new[]
                 {
                     (new Vector2(-18.4f, 3.5f), 0.5f, true),
                     (new Vector2(-6.5f, 0.5f), 0.5f, true),
                     (new Vector2(-16.5f, 3.5f), 0.5f, false),
                     (new Vector2(-16.5f, 3.5f), 2.5f, true),
                     (new Vector2(-12.5f, 3.5f), 1.5f, false),
                 })
        {
            var path = await Ask(pair, ground, from, to, range);
            await pair.Server.WaitAssertion(() =>
            {
                Assert.That(path.Result, Is.EqualTo(reached ? PathResult.Path : PathResult.NoPath), $"The way to {to} within {range} was judged wrongly.");
                if (reached)
                    Assert.That(Nearest(pair, path, ship), Is.GreaterThan(0.05f), $"The way to {to} leads over her.");
            });
        }

        await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(ground));
        await pair.CleanReturnAsync();
    }
}
