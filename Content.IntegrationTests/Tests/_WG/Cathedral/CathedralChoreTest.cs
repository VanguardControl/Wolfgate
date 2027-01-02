using System.Collections.Generic;
using System.Threading;
using Content.Server._WG.Cathedral.Land;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What there is much of on the Shard is done a little each tick.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralChoreSystem))]
public sealed class CathedralChoreTest
{
    /// <summary>What takes long has a tick to itself, it goes in the order it was asked for, and neither a failure nor a ground that is gone holds up the rest.</summary>
    [Test]
    public async Task OneAfterTheOther()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var chores = server.System<WGCathedralChoreSystem>();
        var map = await pair.CreateTestMap();
        var done = new List<string>();

        // The failure is logged as an error.
        var failureLevel = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        try
        {
            await server.WaitPost(() =>
            {
                Entity<WGCathedralLandComponent> ground = (map.MapUid, em.EnsureComponent<WGCathedralLandComponent>(map.MapUid));
                var left = em.Spawn();
                chores.Add(ground, _ => Do("first"));
                chores.Add((left, em.EnsureComponent<WGCathedralLandComponent>(left)), _ => Do("on a ground that is gone"));
                chores.Add(ground, _ => throw new InvalidOperationException("It can't be done."));
                chores.Add(ground, _ => Do("second"));
                chores.Add(ground, _ => Do("third"));
                em.DeleteEntity(left);
            });

            for (var tick = 0; tick < 10 && done.Count < 3; tick++)
            {
                var before = done.Count;
                await pair.RunTicksSync(1);
                Assert.That(done.Count - before, Is.LessThan(2), "Two that take long were done in one tick.");
            }

            Assert.That(done, Is.EqualTo(new[] { "first", "second", "third" }));
        }
        finally
        {
            pair.ServerLogHandler.FailureLevel = failureLevel;
        }

        await pair.CleanReturnAsync();
        return;

        void Do(string what)
        {
            // Longer than a tick has for all of them.
            Thread.Sleep(30);
            done.Add(what);
        }
    }
}
