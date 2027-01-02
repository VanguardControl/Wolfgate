#nullable enable
using System;
using System.Numerics;
using Content.Server._WG.EntityCensus;
using Content.Server.GameTicking;
using Content.Server.NPC.HTN;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Ghost;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.EntityCensus;

/// <summary>Checks that the presence census files people, NPCs, player ships and bodies where they belong.</summary>
[TestFixture]
[TestOf(typeof(WGPresenceCensusSystem))]
public sealed class PresenceCensusTest
{
    private const string Body = "MobHuman";

    [Test]
    public async Task TellsLobbyGhostAndPlayerApart()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            DummyTicker = false,
            InLobby = true,
            Dirty = true,
        });
        var server = pair.Server;
        var entMan = server.EntMan;
        var census = server.System<WGPresenceCensusSystem>();
        var ticker = server.System<GameTicker>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() => Expect(census.TakeNow(), WGPersonState.Lobby));

        await server.WaitPost(() => ticker.StartRound());
        await pair.RunTicksSync(10);
        await server.WaitPost(() => ticker.JoinAsObserver(pair.Player!));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<GhostComponent>(pair.Player!.AttachedEntity), Is.True, "Precondition: observing.");
            Expect(census.TakeNow(), WGPersonState.Ghost);
        });

        await server.WaitAssertion(() =>
        {
            var body = entMan.Spawn(Body, new MapCoordinates(0f, 0f, map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            Expect(census.TakeNow(), WGPersonState.Playing);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Someone who does nothing counts as idle until they use a key or a window.</summary>
    [Test]
    public async Task CountsIdlePeople()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var census = server.System<WGPresenceCensusSystem>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var map = await pair.CreateTestMap();
        EntityUid body = default;

        await server.WaitPost(() =>
        {
            body = entMan.Spawn(Body, new MapCoordinates(0f, 0f, map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(WGPresenceCensusCVars.IdleMinutes, 60f);
            Assert.That(census.TakeNow().Idle[(int) WGPersonState.Playing], Is.Zero);

            cfg.SetCVar(WGPresenceCensusCVars.IdleMinutes, 0f);
            Assert.That(census.TakeNow().Idle[(int) WGPersonState.Playing], Is.EqualTo(1));

            var pressed = new BoundUserInterfaceMessageReceivedEvent(body, body, WGPersonState.Playing);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref pressed);
            Assert.That(census.IdleFor(pair.Player!), Is.LessThan(TimeSpan.FromSeconds(0.5)), "A press in a window is no idleness.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SortsNpcsByDistanceToAPlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var census = server.System<WGPresenceCensusSystem>();
        var map = await pair.CreateTestMap();
        var empty = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var before = census.TakeNow();
            var body = entMan.Spawn(Body, new MapCoordinates(0f, 0f, map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);

            Thinker(new MapCoordinates(100f, 0f, map.MapId));
            Thinker(new MapCoordinates(2500f, 0f, map.MapId));
            Thinker(new MapCoordinates(9000f, 0f, map.MapId));
            Thinker(new MapCoordinates(0f, 0f, empty.MapId));
            var asleep = Thinker(new MapCoordinates(120f, 0f, map.MapId));
            entMan.System<MetaDataSystem>().SetEntityPaused(asleep, true);

            var after = census.TakeNow();
            int Added(WGNearness near) => after.Npcs[(int) WGNpcKind.Other, (int) near] - before.Npcs[(int) WGNpcKind.Other, (int) near];
            Assert.Multiple(() =>
            {
                Assert.That(Added(WGNearness.Under500), Is.EqualTo(1));
                Assert.That(Added(WGNearness.Under3000), Is.EqualTo(1));
                Assert.That(Added(WGNearness.Beyond), Is.EqualTo(1));
                Assert.That(Added(WGNearness.Nobody), Is.EqualTo(1));
                Assert.That(after.NpcsPaused[(int) WGNpcKind.Other] - before.NpcsPaused[(int) WGNpcKind.Other], Is.EqualTo(1));
            });
        });

        await pair.CleanReturnAsync();

        EntityUid Thinker(MapCoordinates at)
        {
            var uid = entMan.Spawn("MobMouse", at);
            entMan.RemoveComponent<HTNComponent>(uid);
            entMan.EnsureComponent<ActiveNPCComponent>(uid);
            return uid;
        }
    }

    /// <summary>A ship goes unused once nobody is aboard or near it, and is in use again when someone comes.</summary>
    [Test]
    public async Task CountsPlayerShipsNobodyUses()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var census = server.System<WGPresenceCensusSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var made = maps.CreateGridEntity(map.MapId);
            maps.SetTile(made.Owner, made.Comp, Vector2i.Zero, map.Tile.Tile);
            entMan.AddComponent<ShuttleDeedComponent>(made.Owner);
            var before = census.TakeNow();
            Assert.That(before.Unused[0, 0].Hulls, Is.Zero, "A ship just made is in use.");

            census.SetUsed(made.Owner, census.Last!.Taken - TimeSpan.FromMinutes(20));
            var left = census.TakeNow();
            Assert.Multiple(() =>
            {
                Assert.That(left.PlayerShips, Is.EqualTo(before.PlayerShips));
                Assert.That(left.Unused[0, 0].Hulls, Is.EqualTo(1));
                Assert.That(left.Unused[1, 0].Hulls, Is.EqualTo(1));
                Assert.That(left.Unused[2, 0].Hulls, Is.Zero, "Twenty minutes isn't thirty.");
                Assert.That(left.Unused[0, 1].Hulls, Is.Zero, "It is docked nowhere.");
            });

            var body = entMan.Spawn(Body, new MapCoordinates(30f, 0f, map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            Assert.That(census.TakeNow().Unused[0, 0].Hulls, Is.Zero, "Someone 30 m off is using it.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CountsNpcBodies()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var states = server.System<MobStateSystem>();
        var census = server.System<WGPresenceCensusSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var before = census.TakeNow();
            var drifting = entMan.Spawn(Body, new MapCoordinates(new Vector2(200f, 0f), map.MapId));
            states.ChangeMobState(drifting, MobState.Dead);
            var aboard = entMan.SpawnAtPosition(Body, map.GridCoords);
            states.ChangeMobState(aboard, MobState.Dead);
            entMan.SpawnAtPosition(Body, map.GridCoords);

            var after = census.TakeNow();
            Assert.Multiple(() =>
            {
                Assert.That(after.Bodies[(int) WGCensusKind.Space] - before.Bodies[(int) WGCensusKind.Space], Is.EqualTo(1));
                Assert.That(after.Bodies[(int) WGCensusKind.OtherGrid] - before.Bodies[(int) WGCensusKind.OtherGrid], Is.EqualTo(1));
            });
        });

        await pair.CleanReturnAsync();
    }

    private static void Expect(WGPresenceCensus census, WGPersonState state)
    {
        for (var i = 0; i < (int) WGPersonState.Count; i++)
        {
            Assert.That(census.People[i], Is.EqualTo(i == (int) state ? 1 : 0), $"{(WGPersonState) i}");
        }
    }
}
