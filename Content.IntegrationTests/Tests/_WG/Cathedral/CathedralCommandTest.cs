#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._FarHorizons.StarSystem;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Folding;
using Content.Server._WG.Lattice;
using Content.Server._WG.Planets;
using Content.Server.GameTicking;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Rests;
using Content.Shared.Clock;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What admins tell the Shard to do and what it answers, and the one time at which it comes up or sinks.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralCommand))]
public sealed class CathedralCommandTest
{
    /// <summary>A console that keeps what it was answered.</summary>
    private sealed class Shell(IConsoleHost host) : IConsoleShell
    {
        public readonly List<string> Refused = new();
        private readonly List<string> _said = new();

        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => true;
        public bool IsServer => true;
        public ICommonSession? Player => null;

        /// <summary>Types a line after the command's name, and gives what was answered.</summary>
        public string Type(string line)
        {
            _said.Clear();
            Refused.Clear();
            host.AvailableCommands["wgcathedral"].Execute(this, line, line.Split(' '));
            return string.Join('\n', _said);
        }

        public void WriteLine(string text) => _said.Add(text);
        public void WriteLine(FormattedMessage message) => _said.Add(message.ToString());
        public void WriteError(string text) => Refused.Add(text);
        public void ExecuteCommand(string command) => host.ExecuteCommand(command);
        public void RemoteExecuteCommand(string command) { }
        public void Clear() { }
    }

    /// <summary>A slip of the keys changes nothing. What it says it will do comes when it says, and every clock there agrees.</summary>
    [Test]
    public async Task SaysWhatItDoes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        await PlanetFixture.EnableFeature(pair);
        var map = await pair.CreateTestMap();
        var worlds = server.System<WGCathedralWorldSystem>();
        var feasts = server.System<WGCathedralFeastSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var shell = new Shell(server.ResolveDependency<IConsoleHost>());
        Entity<WGCathedralWorldComponent> gate = default;
        WGCathedralWorldComponent world = default!;
        EntityUid there = default, home = default;
        await server.WaitAssertion(() =>
        {
            server.System<StarSystemMapSystem>().SetSystem((map.MapUid, em.EnsureComponent<StarSystemMapComponent>(map.MapUid)), "WGSystemPallor");
            server.System<WGLatticeSystem>().Setup(map.MapUid);
            gate = worlds.OpenGate(map.MapUid, new Vector2(110000f, 0f));
            world = gate.Comp;
            Assert.That(shell.Type("build"), Is.EqualTo(Loc.GetString("cmd-wgcathedral-building")));
            var network = em.GetComponent<WGPlanetNetworkComponent>(world.Network!.Value);
            there = em.SpawnAttachedTo("Wristwatch", new EntityCoordinates(network.GroundMap, network.Centre + new Vector2(0.5f, 0.5f)));
            home = em.SpawnAttachedTo("Wristwatch", map.GridCoords);

            Assert.That(shell.Type("status"), Does.Contain(Left()));
            Assert.That(shell.Type("feast"), Is.EqualTo(Loc.GetString("cmd-wgcathedral-feast-none")));
            Assert.That(shell.Type("feast WGFeastAlms"), Is.EqualTo(Loc.GetString("cmd-wgcathedral-feast", ("feast", Loc.GetString("wg-cathedral-feast-alms")))));
            Refuses("feast WGFeastAlm", "feast WGFeastAlms now", "rise here", "rise 100", "rise 100 1o0", "alarm of", "fold of", "memory cler", "off now");
            Assert.That(shell.Type("feast"), Is.EqualTo(Loc.GetString("cmd-wgcathedral-feast", ("feast", Loc.GetString("wg-cathedral-feast-alms")))), "To ask is to end it.");
            Assert.That(shell.Type("feast none"), Is.EqualTo(Loc.GetString("cmd-wgcathedral-feast-none")));
        });
        await ClocksAgree();

        await server.WaitAssertion(() =>
        {
            Assert.That(shell.Type("rise 0 -24000"), Is.EqualTo(Loc.GetString("cmd-wgcathedral-tolling", ("left", Left()))));
            Assert.That(world.Phase, Is.EqualTo(WGCathedralPhase.Tolling));
            worlds.Step(gate, world.Next);
        });
        await ClocksAgree();

        await server.WaitAssertion(() =>
        {
            var due = worlds.Due(world);
            for (var bell = 2; bell <= 4; bell++)
            {
                Assert.That(worlds.Due(world), Is.EqualTo(due), $"It is put off by bell {bell}.");
                worlds.Step(gate, world.Next);
            }

            Assert.That(world.Phase, Is.EqualTo(WGCathedralPhase.Up));
            Assert.That(world.Rose, Is.EqualTo(due), "It comes up at another time than it said.");
            Refuses("sink 30m", "sink -5", "sink 5 minutes", "sink NaN", "sink 100000");

            // Later than it was to, and then sooner.
            foreach (var minutes in new[] { 50, 10 })
            {
                Assert.That(shell.Type($"sink {minutes}"), Is.EqualTo(Loc.GetString("cmd-wgcathedral-sinking", ("left", Left()))));
                Assert.That((world.Sinks - timing.CurTime).TotalMinutes, Is.InRange(minutes - 0.1, minutes + 1.3));
            }

            // Everybody has been told now, and that holds.
            var sinks = world.Sinks;
            Assert.That(world.Phase, Is.EqualTo(WGCathedralPhase.Sinking));
            Assert.That(shell.Type("sink 50"), Is.EqualTo(Loc.GetString("cmd-wgcathedral-cannot")));
            Assert.That(world.Sinks, Is.EqualTo(sinks));
        });
        await ClocksAgree();
        await pair.CleanReturnAsync();

        string Left() => (worlds.Due(world) - timing.CurTime).ToString("h\\:mm\\:ss");

        void Refuses(params string[] lines)
        {
            foreach (var line in lines)
            {
                var before = State();
                shell.Type(line);
                Assert.That(shell.Refused, Has.Count.EqualTo(1), $"Nothing is wrong with \"{line}\".");
                Assert.That(State(), Is.EqualTo(before), $"\"{line}\" does something.");
            }
        }

        (WGCathedralPhase, string?, TimeSpan, TimeSpan, bool, bool) State()
        {
            return (world.Phase, feasts.On?.ID, world.Next, world.Sinks, server.System<WGFoldSystem>().Enabled, worlds.Enabled);
        }

        // A clock there has stopped at the minute, and one at home goes on.
        async Task ClocksAgree()
        {
            await PlanetFixture.RunWorldSeconds(pair, 3f);
            await server.WaitAssertion(() =>
            {
                var clocks = server.System<SharedClockSystem>();
                var due = clocks.GetClockTime((home, em.GetComponent<ClockComponent>(home))) + worlds.Due(world) - timing.CurTime;
                var shown = em.GetComponent<ClockComponent>(there).StuckTime;
                Assert.That(shown, Is.Not.Null, "It goes there.");
                Assert.That((shown!.Value - due).TotalSeconds, Is.InRange(-35, 35), $"{world.Phase}: it shows another time.");
            });
        }
    }

    /// <summary>Turned off it gets no gate and doesn't rise unless an admin has it do so, and bells that ring stop. Turned on it comes as before.</summary>
    [Test]
    public async Task TurnedOffItComesOnlyWhenCalled()
    {
        // A real round: outside of one nothing comes by itself.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        await PlanetFixture.EnableFeature(pair);
        var map = await pair.CreateTestMap();
        var worlds = server.System<WGCathedralWorldSystem>();
        var shell = new Shell(server.ResolveDependency<IConsoleHost>());
        // As long with the switch on as with it off, so that the one shows what the other keeps back.
        const float look = 12f;
        try
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(server.System<GameTicker>().RunLevel, Is.EqualTo(GameRunLevel.InRound), "Test setup: no round is running.");
                Assert.That(shell.Type("off"), Is.EqualTo(Loc.GetString("cmd-wgcathedral-off")));
                // A sector that has its Rests is given a gate at the next look.
                server.CfgMan.SetCVar(WGRestCVars.Count, 0);
                server.System<StarSystemMapSystem>().SetSystem((map.MapUid, em.EnsureComponent<StarSystemMapComponent>(map.MapUid)), "WGSystemPallor");
                server.System<WGLatticeSystem>().Setup(map.MapUid);
            });
            await PlanetFixture.RunWorldSeconds(pair, look);
            await server.WaitAssertion(() =>
            {
                Assert.That(worlds.TryGetWorld(out _), Is.False, "It gets a gate.");
                shell.Type("status");
                Assert.That(shell.Refused.Single(), Is.EqualTo(Loc.GetString("cmd-wgcathedral-none-off")));
                Assert.That(shell.Type("on"), Is.EqualTo(Loc.GetString("cmd-wgcathedral-on")));
            });
            await PlanetFixture.RunWorldSeconds(pair, look);
            await server.WaitAssertion(() =>
            {
                Assert.That(worlds.TryGetWorld(out var found), Is.True, "Turned on, it gets none.");
                var gate = found!.Value;
                var world = gate.Comp;
                Assert.That(worlds.EnsureGround(gate), Is.True);
                Assert.That(worlds.GroundReady(gate), Is.True);

                shell.Type("off");
                var next = world.Next;
                worlds.Step(gate, next);
                Assert.That(world.Phase, Is.EqualTo(WGCathedralPhase.Under), "It rises by itself.");
                Assert.That(world.Next, Is.GreaterThan(next));

                // By hand it can still be had, and the bells can be stopped.
                shell.Type("rise 0 -24000");
                Assert.That(world.Phase, Is.EqualTo(WGCathedralPhase.Tolling), "Nobody can have it rise.");
                Assert.That(shell.Type("off"), Is.EqualTo(Loc.GetString("cmd-wgcathedral-off")));
                Assert.That(world.Phase, Is.EqualTo(WGCathedralPhase.Under), "Its bells go on.");

                shell.Type("rise 0 -24000");
                for (var bell = 1; bell <= 4; bell++)
                    worlds.Step(gate, world.Next);
                Assert.That(world.Phase, Is.EqualTo(WGCathedralPhase.Up));
                Assert.That(shell.Type("off"), Does.Contain(Loc.GetString("cmd-wgcathedral-off-up")));
                Assert.That(world.Phase, Is.EqualTo(WGCathedralPhase.Up), "It takes everybody along without a word.");

                shell.Type("sink 1");
                worlds.Step(gate, world.Next);
                Assert.That(world.Phase, Is.EqualTo(WGCathedralPhase.Under));
                shell.Type("on");
                worlds.Step(gate, world.Next);
                Assert.That(world.Phase, Is.EqualTo(WGCathedralPhase.Tolling), "Turned on again, it doesn't rise.");
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGCathedralCVars.Enabled, WGCathedralCVars.Enabled.DefaultValue);
                server.CfgMan.SetCVar(WGRestCVars.Count, WGRestCVars.Count.DefaultValue);
            });
        }

        await pair.CleanReturnAsync();
    }
}
