#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.ThrusterControl;
using Content.Server.DeviceLinking.Systems;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.ThrusterControl;
using Content.Shared.Access.Components;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.Shuttles.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.ThrusterControl;

/// <summary>Engines are switched by the pilot of their own ship's console, and by nothing else.</summary>
[TestFixture]
[TestOf(typeof(WGThrusterControlSystem))]
public sealed class ThrusterControlTest
{
    /// <summary>The pilot switches one engine, a bank or all of them; a bystander, a dead console and another ship's engine are refused.</summary>
    [Test]
    public async Task OnlyThePilotSwitchesAndOnlyTheirOwnShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await BuildHull(pair, map.MapId, new Vector2(100f, 0f));
        var other = await BuildHull(pair, map.MapId, new Vector2(200f, 0f));

        await server.WaitAssertion(() =>
        {
            var control = server.System<WGThrusterControlSystem>();
            var engines = Engines(em, ship);
            var foreign = Engines(em, other)[0];
            var console = Helm(em, ship);
            var pilot = Pilot(pair, ship, console);
            var bystander = em.SpawnAttachedTo(ViewerProto, new EntityCoordinates(ship, new Vector2(3.5f, 3.5f)));
            Assert.That(engines, Has.Length.EqualTo(5), "Precondition: four thrusters and a gyroscope.");

            var listed = control.GetEngines(console);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(listed.Select(engine => engine.Bank), Is.EquivalentTo(Enum.GetValues<WGEngineBank>()),
                    "The test hull has one engine for each bank.");
                Assert.That(listed.All(engine => engine.State == WGEngineState.Running), Is.True);
                Assert.That(listed.Select(engine => em.GetEntity(engine.Engine)), Is.EquivalentTo(engines));
            }

            Send(em, console, bystander, new WGEngineSwitchMessage(false));
            Assert.That(engines.All(On), Is.True, "Someone who isn't flying the ship switched its engines.");

            Send(em, console, pilot, new WGEngineSwitchMessage(false, engine: em.GetNetEntity(engines[0])));
            Assert.That(engines.Where(uid => !On(uid)), Is.EqualTo(new[] { engines[0] }), "One engine's switch must leave the rest alone.");
            Send(em, console, pilot, new WGEngineSwitchMessage(true, engine: em.GetNetEntity(engines[0])));

            Send(em, console, pilot, new WGEngineSwitchMessage(false, WGEngineBank.Forward));
            var forward = em.GetEntity(listed.Single(engine => engine.Bank == WGEngineBank.Forward).Engine);
            Assert.That(engines.Where(uid => !On(uid)), Is.EqualTo(new[] { forward }));
            Assert.That(em.GetComponent<ShuttleComponent>(ship).LinearThrust[(int) WGEngineBank.Forward], Is.Zero,
                "The forward bank must be the one that pushes the ship forward.");

            Send(em, console, pilot, new WGEngineSwitchMessage(false));
            Assert.That(engines.Any(On), Is.False);
            Assert.That(control.GetEngines(console).All(engine => engine.State == WGEngineState.Off), Is.True);
            Send(em, console, pilot, new WGEngineSwitchMessage(true));
            Assert.That(engines.All(uid => On(uid) && em.GetComponent<ThrusterComponent>(uid).IsOn), Is.True, "Every engine should run again.");

            Send(em, console, pilot, new WGEngineSwitchMessage(false, engine: em.GetNetEntity(foreign)));
            Assert.That(On(foreign), Is.True, "A console switched another ship's engine.");

            em.GetComponent<ApcPowerReceiverComponent>(console).Powered = false;
            Send(em, console, pilot, new WGEngineSwitchMessage(false));
            Assert.That(engines.All(On), Is.True, "A console with no power switched engines.");
            Assert.That(control.GetEngines(console), Is.Empty);

            bool On(EntityUid uid) => em.GetComponent<ThrusterComponent>(uid).Enabled;
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A wall button neither links to an engine nor switches one; the helm's port buttons do both while someone flies.</summary>
    [Test]
    public async Task OnlyTheHelmsPortsSignalAnEngine()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var ship = await BuildHull(pair, map.MapId, new Vector2(100f, 0f));
        var other = await BuildHull(pair, map.MapId, new Vector2(200f, 0f));

        await server.WaitAssertion(() =>
        {
            var links = server.System<DeviceLinkSystem>();
            var console = Helm(em, ship);
            var otherConsole = Helm(em, other);
            var button = em.SpawnAttachedTo("SignalButton", new EntityCoordinates(ship, new Vector2(5.5f, 5.5f)));
            var engine = em.SpawnAttachedTo("Thruster", new EntityCoordinates(ship, new Vector2(8.5f, 8.5f)));
            var thruster = em.GetComponent<ThrusterComponent>(engine);

            links.SaveLinks(null, button, engine, new() { ("Pressed", "Toggle") });
            Assert.That(links.GetLinks(button, engine), Is.Empty, "A wall button linked to an engine.");
            links.SaveLinks(null, console, engine, new() { ("device-button-1", "Toggle") });
            Assert.That(links.GetLinks(console, engine), Has.Count.EqualTo(1), "The helm's port button did not link to an engine.");

            Signal(button);
            Assert.That(thruster.Enabled, Is.True, "A wall button switched an engine.");
            Signal(console);
            Assert.That(thruster.Enabled, Is.True, "A helm nobody is flying from switched an engine.");

            Pilot(pair, other, otherConsole);
            Signal(otherConsole);
            Assert.That(thruster.Enabled, Is.True, "Another ship's helm switched an engine.");

            Pilot(pair, ship, console);
            Signal(console);
            Assert.That(thruster.Enabled, Is.False, "The helm's port button did nothing.");

            void Signal(EntityUid source)
            {
                var signal = new SignalReceivedEvent("Toggle", source);
                em.EventBus.RaiseLocalEvent(engine, ref signal);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship saved with an engine off loads with it off, and the engine asks for its real draw once switched on.</summary>
    [Test]
    public async Task AnEngineSavedOffLoadsOffAndDrawsItsRating()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        var file = new ResPath("/thruster control test.yml");

        await server.WaitAssertion(() =>
        {
            var thrusters = server.System<ThrusterSystem>();
            var loader = server.System<MapLoaderSystem>();
            var engine = em.SpawnAttachedTo("Thruster", map.GridCoords);
            var rated = em.GetComponent<ApcPowerReceiverComponent>(engine).Load;
            Assert.That(rated, Is.GreaterThan(1f), "Precondition: the engine draws power.");
            Assert.That(thrusters.WgSetThrusterEnabled(engine, false), Is.True);
            Assert.That(loader.TrySaveGrid(map.Grid.Owner, file), Is.True);

            maps.CreateMap(out var target);
            Assert.That(loader.TryLoadGrid(target, file, out var loaded), Is.True);
            var copy = Engines(em, loaded!.Value.Owner).Single();
            var thruster = em.GetComponent<ThrusterComponent>(copy);
            var receiver = em.GetComponent<ApcPowerReceiverComponent>(copy);
            Assert.That(thruster.Enabled, Is.False, "The engine came back switched on.");
            Assert.That(receiver.Load, Is.LessThanOrEqualTo(1f), "An engine that is off must not draw its full load.");

            Assert.That(thrusters.WgSetThrusterEnabled(copy, true), Is.True);
            Assert.That(receiver.Load, Is.EqualTo(rated).Within(0.01f), "The engine runs on less than its rated draw.");

            maps.DeleteMap(target);
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid[] Engines(IEntityManager em, EntityUid grid)
    {
        return Children(em, grid).Where(em.HasComponent<ThrusterComponent>).ToArray();
    }

    /// <summary>The ship's console, open to anyone.</summary>
    private static EntityUid Helm(IEntityManager em, EntityUid ship)
    {
        var console = FindShuttleConsole(em, ship);
        Assert.That(console, Is.Not.EqualTo(EntityUid.Invalid));
        em.RemoveComponent<AccessReaderComponent>(console);
        Assert.That(em.GetComponent<ApcPowerReceiverComponent>(console).Powered, Is.True, "Precondition: the console has power.");
        return console;
    }

    private static EntityUid Pilot(TestPair pair, EntityUid ship, EntityUid console)
    {
        var em = pair.Server.EntMan;
        var pilot = em.SpawnAttachedTo(ViewerProto, new EntityCoordinates(ship, new Vector2(2.5f, 3.5f)));
        em.EnsureComponent<PilotComponent>(pilot);
        pair.Server.System<ShuttleConsoleSystem>().AddPilot(console, pilot, em.GetComponent<ShuttleConsoleComponent>(console));
        return pilot;
    }

    private static void Send(IEntityManager em, EntityUid console, EntityUid actor, BoundUserInterfaceMessage message)
    {
        message.Actor = actor;
        message.Entity = em.GetNetEntity(console);
        message.UiKey = ShuttleConsoleUiKey.Key;
        em.EventBus.RaiseLocalEvent(console, (object) message, true);
    }
}
