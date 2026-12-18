#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._CE.ZLevels.Core.Components;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Flight;
using Content.Server.Physics.Controllers;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._NF.Shuttles.Events;
using Content.Shared._WG.Planets;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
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

    /// <summary>What a flight does besides climbing straight up and leaving orbit.</summary>
    [System.Flags]
    public enum Flight
    {
        Straight = 0,

        /// <summary>Thrusts and turns in orbit before leaving it.</summary>
        Steer = 1,

        /// <summary>Slides along the ground to a stop before lifting off, as a landing does.</summary>
        Slide = 2,

        /// <summary>Sets the helm to park before sliding and lifting off.</summary>
        Park = 4,

        /// <summary>Lands far from the map's origin.</summary>
        Far = 8,

        /// <summary>Slides against a second hull parked beside it.</summary>
        Neighbour = 16,

        /// <summary>A crate and a mob stand on the ground under the hull.</summary>
        Loose = 32,

        /// <summary>Sits parked, in orbit and in the sector for a while each.</summary>
        Waits = 64,

        /// <summary>A connected player is the pilot.</summary>
        Player = 128,

        /// <summary>The hull's origin tile is plating, which grips harder than floor.</summary>
        Plating = 256,
    }

    [TestCase(Flight.Straight)]
    [TestCase(Flight.Steer)]
    [TestCase(Flight.Slide)]
    [TestCase(Flight.Park | Flight.Slide)]
    [TestCase(Flight.Plating | Flight.Slide)]
    [TestCase(Flight.Far)]
    [TestCase(Flight.Slide | Flight.Neighbour)]
    [TestCase(Flight.Loose)]
    [TestCase(Flight.Waits)]
    [TestCase(Flight.Player)]
    [TestCase(Flight.Player | Flight.Waits)]
    [TestCase(Flight.Player | Flight.Park | Flight.Slide | Flight.Far | Flight.Neighbour | Flight.Loose | Flight.Waits)]
    public async Task HullAnswersItsHelmAfterLeavingOrbit(Flight flight)
    {
        var testOut = TestContext.Out;
        var player = flight.HasFlag(Flight.Player);
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = player });
        var server = pair.Server;
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xforms = server.System<SharedTransformSystem>();

        await EnableFeature(pair);
        var (layers, _, sector) = await BuildOwnedStack(pair);
        var ground = layers[0];
        var orbit = layers[^1];
        var corner = flight.HasFlag(Flight.Far) ? new Vector2i(3900, 8600) : Vector2i.Zero;
        var origin = new Vector2(corner.X, corner.Y);
        await LayTiles(pair, ground, corner + new Vector2i(-6, -6), corner + new Vector2i(44, 22));

        var groundMap = entMan.GetComponent<MapComponent>(ground).MapId;
        var hull = await BuildHull(pair, groundMap, origin);
        await AddLandingThrusters(pair, hull, 3);

        if (flight.HasFlag(Flight.Plating))
        {
            await server.WaitPost(() =>
            {
                var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
                server.System<SharedMapSystem>().SetTile(hull, entMan.GetComponent<MapGridComponent>(hull), Vector2i.Zero, new Tile(plating));
            });
        }

        if (flight.HasFlag(Flight.Neighbour))
            await BuildHull(pair, groundMap, origin + new Vector2(15.1f, 0f));

        var pilot = await HoldVertical(pair, hull, ShuttleButtons.None);
        var trail = new List<string>();

        if (player)
        {
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, pilot));
            await pair.RunTicksSync(5);
        }

        if (flight.HasFlag(Flight.Loose))
        {
            await server.WaitPost(() =>
            {
                entMan.SpawnEntity("CrateGenericSteel", new EntityCoordinates(ground, origin + new Vector2(5.5f, 5.5f)));
                entMan.SpawnEntity("MobHuman", new EntityCoordinates(ground, origin + new Vector2(8.5f, 8.5f)));
            });
        }

        if (flight.HasFlag(Flight.Park))
        {
            await server.WaitPost(() =>
            {
                var parked = server.System<ShuttleSystem>().SetInertiaDampening(hull,
                    entMan.GetComponent<PhysicsComponent>(hull),
                    entMan.GetComponent<ShuttleComponent>(hull),
                    entMan.GetComponent<TransformComponent>(hull),
                    InertiaDampeningMode.Anchor);
                trail.Add($"parked={parked}");
            });
        }

        if (flight.HasFlag(Flight.Slide))
        {
            await server.WaitPost(() =>
                physics.SetLinearVelocity(hull, new Vector2(3f, 0f), body: entMan.GetComponent<PhysicsComponent>(hull)));
            await RunWorldSeconds(pair, 0.2f);
            await Note(pair, trail, "sliding", hull, pilot);
            await RunWorldSeconds(pair, 4f);
        }

        if (flight.HasFlag(Flight.Waits))
            await RunWorldSeconds(pair, 40f);

        await Note(pair, trail, "ground", hull, pilot, components: true);
        await Hold(pair, pilot, ShuttleButtons.AscendZ);

        var climbed = await RunUntilOn(pair, hull, pilot, orbit, ClimbTimeout, trail);
        if (!climbed)
            testOut.WriteLine(string.Join("\n", trail));

        Assert.That(climbed, Is.True, $"The hull never climbed to orbit. {string.Join(" | ", trail)}");

        if (flight.HasFlag(Flight.Steer))
        {
            await Hold(pair, pilot, ShuttleButtons.StrafeUp | ShuttleButtons.RotateLeft);
            await RunWorldSeconds(pair, 1f);
        }

        await Hold(pair, pilot, ShuttleButtons.None);
        await RunWorldSeconds(pair, flight.HasFlag(Flight.Waits) ? 15f : 3f);
        await Note(pair, trail, "orbit", hull, pilot);

        await server.WaitAssertion(() =>
        {
            var console = FindShuttleConsole(entMan, hull);
            Assert.That(server.System<WGOrbitEntrySystem>().TryLeaveOrbit(console, out var reason), Is.True,
                $"Refused to leave orbit: {reason}");
        });

        await RunWorldSeconds(pair, 7f);
        await Note(pair, trail, "hop", hull, pilot);

        var arrived = await RunUntilOn(pair, hull, pilot, sector, HopTimeout, trail);
        if (!arrived)
            testOut.WriteLine(string.Join("\n", trail));

        Assert.That(arrived, Is.True, $"The hull never reached the sector. {string.Join(" | ", trail)}");

        await Note(pair, trail, "arrived", hull, pilot);
        await RunWorldSeconds(pair, flight.HasFlag(Flight.Waits) ? 20f : 3f);
        await Note(pair, trail, "sector", hull, pilot, components: true);

        var start = Vector2.Zero;
        await server.WaitPost(() => start = xforms.GetWorldPosition(hull));

        await Hold(pair, pilot, ShuttleButtons.StrafeUp);

        for (var tick = 0; tick < 6; tick++)
        {
            if (player)
                await pair.RunTicksSync(1);
            else
                await server.WaitRunTicks(1);

            await Note(pair, trail, $"thrust tick {tick}", hull, pilot);
        }

        await RunWorldSeconds(pair, 3f);
        await Note(pair, trail, "thrusting", hull, pilot);

        var moved = 0f;
        var facing = Angle.Zero;
        await server.WaitPost(() =>
        {
            moved = (xforms.GetWorldPosition(hull) - start).Length();
            facing = xforms.GetWorldRotation(hull);
        });

        await Hold(pair, pilot, ShuttleButtons.RotateLeft);
        await RunWorldSeconds(pair, 2f);
        await Note(pair, trail, "turning", hull, pilot);

        var turned = 0d;
        await server.WaitPost(() => turned = System.Math.Abs((xforms.GetWorldRotation(hull) - facing).Reduced().Theta));

        // What a jump does that the hop does not: a speed set from outside the helm.
        var pushed = 0f;
        if (moved <= 0.1f)
        {
            await Hold(pair, pilot, ShuttleButtons.None);
            var before = Vector2.Zero;
            await server.WaitPost(() =>
            {
                before = xforms.GetWorldPosition(hull);
                physics.SetLinearVelocity(hull, new Vector2(0f, 5f), body: entMan.GetComponent<PhysicsComponent>(hull));
            });
            await RunWorldSeconds(pair, 1f);
            await Note(pair, trail, "pushed", hull, pilot);
            await server.WaitPost(() => pushed = (xforms.GetWorldPosition(hull) - before).Length());
            await Hold(pair, pilot, ShuttleButtons.StrafeUp);
            await RunWorldSeconds(pair, 3f);
            await Note(pair, trail, "thrusting again", hull, pilot);
        }

        testOut.WriteLine($"{flight}: moved {moved:F3}, turned {turned:F3}, pushed {pushed:F3}");
        testOut.WriteLine(string.Join("\n", trail));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(moved, Is.GreaterThan(0.1f),
                $"The hull ignored its helm after leaving orbit; a push from outside moved it {pushed:F3}. {string.Join(" | ", trail)}");
            Assert.That(turned, Is.GreaterThan(0.01d), "The hull would not turn after leaving orbit.");
        }

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    private static async Task Hold(TestPair pair, EntityUid pilot, ShuttleButtons buttons)
    {
        await pair.Server.WaitPost(() => pair.Server.EntMan.GetComponent<PilotComponent>(pilot).HeldButtons = buttons);
    }

    /// <summary>Runs until the hull is on a map, noting its state each ten seconds.</summary>
    private static async Task<bool> RunUntilOn(TestPair pair, EntityUid hull, EntityUid pilot, EntityUid map, int seconds, List<string> trail)
    {
        var entMan = pair.Server.EntMan;

        for (var second = 0; second < seconds; second++)
        {
            await RunWorldSeconds(pair, 1f);

            if (entMan.GetComponent<TransformComponent>(hull).MapUid == map)
                return true;

            if (second % 10 == 9)
                await Note(pair, trail, $"{second + 1}s", hull, pilot);
        }

        return false;
    }

    private static async Task Note(TestPair pair, List<string> trail, string label, EntityUid hull, EntityUid pilot, bool components = false)
    {
        await pair.Server.WaitPost(() => trail.Add($"{label}: {Describe(pair, hull, pilot, components)}"));
    }

    /// <summary>Everything that decides whether thrust moves a hull.</summary>
    private static string Describe(TestPair pair, EntityUid hull, EntityUid pilot, bool components)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var body = entMan.GetComponent<PhysicsComponent>(hull);
        var shuttle = entMan.GetComponent<ShuttleComponent>(hull);
        var xform = entMan.GetComponent<TransformComponent>(hull);
        var meta = entMan.GetComponent<MetaDataComponent>(hull);
        var text = new StringWriter();

        text.Write($"map={xform.MapUid} pos={xforms.GetWorldPosition(hull)} rot={xforms.GetWorldRotation(hull).Theta:F3} ");
        text.Write($"type={body.BodyType} status={body.BodyStatus} awake={body.Awake} collide={body.CanCollide} paused={meta.EntityPaused} ");
        text.Write($"sleepOk={body.SleepingAllowed} sleepTime={body.SleepTime:F2} fixedRot={body.FixedRotation} ");
        text.Write($"v={body.LinearVelocity.Length():E2} w={body.AngularVelocity:E2} force={body.Force.Length():E2} torque={body.Torque:E2} ");
        text.Write($"damping={body.LinearDamping:F3}/{body.AngularDamping:F3} modifier={shuttle.DampingModifier:F3}/{shuttle.BodyModifier:F3} ");
        text.Write($"invMass={body.InvMass:E2} invI={body.InvI:E2} enabled={shuttle.Enabled} ");
        text.Write($"thrust=[{string.Join(",", shuttle.LinearThrust.Select(t => t.ToString("F0")))}] turn={shuttle.AngularThrust:F0} ");
        text.Write($"accel={shuttle.AccelerationMultiplier:F2}/{shuttle.AngularMultiplier:F2} directions={shuttle.ThrustDirections} ");

        if (entMan.TryGetComponent(hull, out PilotedShuttleComponent? piloted))
            text.Write($"sources={piloted.ActiveSources}/{piloted.InputSources.Count} ");
        else
            text.Write("sources=none ");

        if (entMan.TryGetComponent(hull, out WGPlanetDragComponent? drag))
            text.Write($"drag={drag.OriginalDamping:F3} ");

        if (entMan.TryGetComponent(hull, out CEZGridFallerComponent? faller))
            text.Write($"faller={faller.Velocity:F3} ");

        if (entMan.TryGetComponent(hull, out CEZPhysicsComponent? zPhysics))
            text.Write($"z={zPhysics.LocalPosition:F3} ");

        var contacts = physics.GetContacts(hull);
        var count = 0;
        var touching = 0;
        var others = new List<string>();

        while (contacts.MoveNext(out var contact))
        {
            count++;

            if (contact.IsTouching)
                touching++;

            if (others.Count >= 4)
                continue;

            var other = contact.OtherEnt(hull);
            var proto = entMan.TryGetComponent(other, out MetaDataComponent? otherMeta) ? otherMeta.EntityPrototype?.ID : null;
            var otherMap = entMan.TryGetComponent(other, out TransformComponent? otherXform) ? otherXform.MapUid : null;
            others.Add($"{other}:{proto}@{otherMap}:{contact.IsTouching}");
        }

        text.Write($"contacts={touching}/{count}[{string.Join(",", others)}] ");

        var engines = 0;
        var running = 0;
        var off = 0;
        var asleep = 0;
        var cooling = 0;

        foreach (var uid in Children(entMan, hull))
        {
            if (!entMan.TryGetComponent(uid, out ThrusterComponent? engine))
                continue;

            engines++;

            if (engine.IsOn)
                running++;

            if (!engine.Enabled)
                off++;

            if (entMan.GetComponent<MetaDataComponent>(uid).EntityPaused)
                asleep++;

            if (entMan.TryGetComponent(uid, out WGAtmosphereThrusterComponent? state) && state.Cooling)
                cooling++;
        }

        text.Write($"engines={engines} on={running} switchedOff={off} paused={asleep} cooling={cooling} ");

        if (entMan.TryGetComponent(pilot, out PilotComponent? helm))
        {
            var pilotXform = entMan.GetComponent<TransformComponent>(pilot);
            text.Write($"pilot={helm.HeldButtons} at {pilotXform.ParentUid} paused={entMan.GetComponent<MetaDataComponent>(pilot).EntityPaused} ");
        }
        else
        {
            text.Write("pilot=gone ");
        }

        if (components)
            text.Write($"comps=[{string.Join(",", entMan.GetComponents(hull).Select(c => c.GetType().Name.Replace("Component", string.Empty)).OrderBy(n => n))}]");

        return text.ToString();
    }
}
