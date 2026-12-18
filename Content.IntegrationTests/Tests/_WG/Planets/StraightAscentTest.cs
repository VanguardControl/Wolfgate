#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Planets;
using Content.Server.Physics.Controllers;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Planets;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>A hull flown from the ground to the sector still answers its helm, however it was flown on the way up.</summary>
[TestFixture]
[TestOf(typeof(WGOrbitEntrySystem))]
public sealed class StraightAscentTest
{
    /// <summary>Seconds allowed for the climb from the ground to orbit.</summary>
    private const int ClimbTimeout = 120;

    /// <summary>Seconds allowed for the ten second hop out of orbit.</summary>
    private const int HopTimeout = 20;

    /// <summary>Straight up with no other input, as against a climb that turned and thrust on the way.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task HullAnswersItsHelmAfterLeavingOrbit(bool steered)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await EnableFeature(pair);
        var (layers, _, sector) = await BuildOwnedStack(pair);
        var ground = layers[0];
        var orbit = layers[^1];
        await LayTiles(pair, ground, new Vector2i(-2, -2), new Vector2i(18, 18));

        var groundMap = entMan.GetComponent<MapComponent>(ground).MapId;
        var hull = await BuildHull(pair, groundMap);
        await AddLandingThrusters(pair, hull, 3);

        var pilot = await HoldVertical(pair, hull, ShuttleButtons.AscendZ);
        var trail = new List<string>();

        Assert.That(await RunUntilOn(pair, hull, orbit, ClimbTimeout, trail), Is.True,
            $"The hull never climbed to orbit. {string.Join(" | ", trail)}");

        if (steered)
        {
            await Hold(pair, pilot, ShuttleButtons.StrafeUp | ShuttleButtons.RotateLeft);
            await RunWorldSeconds(pair, 1f);
        }

        await Hold(pair, pilot, ShuttleButtons.None);
        await RunWorldSeconds(pair, 3f);
        trail.Add($"orbit: {Describe(entMan, hull)}");

        await server.WaitAssertion(() =>
        {
            var console = FindShuttleConsole(entMan, hull);
            Assert.That(server.System<WGOrbitEntrySystem>().TryLeaveOrbit(console, out var reason), Is.True,
                $"Refused to leave orbit: {reason}");
        });

        Assert.That(await RunUntilOn(pair, hull, sector, HopTimeout, trail), Is.True,
            $"The hull never reached the sector. {string.Join(" | ", trail)}");

        await RunWorldSeconds(pair, 3f);
        trail.Add($"sector: {Describe(entMan, hull)}");

        var start = Vector2.Zero;
        await server.WaitPost(() => start = server.System<SharedTransformSystem>().GetWorldPosition(hull));

        await Hold(pair, pilot, ShuttleButtons.StrafeUp);
        await RunWorldSeconds(pair, 3f);
        trail.Add($"thrusting: {Describe(entMan, hull)}");

        await server.WaitAssertion(() =>
        {
            var moved = (server.System<SharedTransformSystem>().GetWorldPosition(hull) - start).Length();
            TestContext.Out.WriteLine($"moved {moved:F3}; {string.Join(" | ", trail)}");
            Assert.That(moved, Is.GreaterThan(0.1f),
                $"The hull ignored its helm after leaving orbit. {string.Join(" | ", trail)}");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    private static async Task Hold(TestPair pair, EntityUid pilot, ShuttleButtons buttons)
    {
        await pair.Server.WaitPost(() => pair.Server.EntMan.GetComponent<PilotComponent>(pilot).HeldButtons = buttons);
    }

    /// <summary>Runs until the hull is on a map, noting its state each ten seconds.</summary>
    private static async Task<bool> RunUntilOn(TestPair pair, EntityUid hull, EntityUid map, int seconds, List<string> trail)
    {
        var entMan = pair.Server.EntMan;

        for (var second = 0; second < seconds; second++)
        {
            await RunWorldSeconds(pair, 1f);

            if (entMan.GetComponent<TransformComponent>(hull).MapUid == map)
                return true;

            if (second % 10 == 9)
                trail.Add($"{second + 1}s: {Describe(entMan, hull)}");
        }

        return false;
    }

    /// <summary>Everything that decides whether thrust moves a hull.</summary>
    private static string Describe(IEntityManager entMan, EntityUid hull)
    {
        var body = entMan.GetComponent<PhysicsComponent>(hull);
        var shuttle = entMan.GetComponent<ShuttleComponent>(hull);
        var xform = entMan.GetComponent<TransformComponent>(hull);
        var meta = entMan.GetComponent<MetaDataComponent>(hull);
        var sources = entMan.TryGetComponent(hull, out PilotedShuttleComponent? piloted) ? piloted.ActiveSources : -1;

        return $"map={xform.MapUid} type={body.BodyType} awake={body.Awake} collide={body.CanCollide} paused={meta.EntityPaused} "
            + $"enabled={shuttle.Enabled} sources={sources} v={body.LinearVelocity.Length():F3} w={body.AngularVelocity:F3} "
            + $"damping={body.LinearDamping:F3} modifier={shuttle.DampingModifier:F3} invMass={body.InvMass:E2} "
            + $"thrust=[{string.Join(",", shuttle.LinearThrust.Select(t => t.ToString("F0")))}] accel={shuttle.AccelerationMultiplier:F2}";
    }
}
