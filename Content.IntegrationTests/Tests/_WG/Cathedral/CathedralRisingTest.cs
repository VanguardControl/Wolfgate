#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.Audio;
using Content.Client._WG.Cathedral.Laws;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._FarHorizons.StarSystem;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server._WG.PlanetComms;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Server._WG.Planets.Forecast;
using Content.Server._WG.Planets.Hop;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Planets.Forecast;
using Content.Shared.Paper;
using Robust.Client.UserInterface;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The Shard's rising into the sector and its sinking back, with everything on it.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralWorldSystem))]
public sealed class CathedralRisingTest
{
    /// <summary>If its making goes wrong it stays under, and isn't taken for a world that needs no making: a bare field would rise.</summary>
    [Test]
    public async Task WhatWasNotMadeStaysUnder()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        await PlanetFixture.EnableFeature(pair);
        var map = await pair.CreateTestMap();
        var worlds = server.System<WGCathedralWorldSystem>();
        var preloads = server.System<WGPlanetPreloadSystem>();
        Entity<WGCathedralWorldComponent> world = default;
        EntityUid ground = default;

        // What goes wrong is logged as an error.
        var failureLevel = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        try
        {
            await server.WaitAssertion(() =>
            {
                server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
                server.CfgMan.SetCVar(PlanetCVars.Preload, true);
                server.CfgMan.SetCVar(PlanetCVars.Radius, 48);
                server.System<StarSystemMapSystem>().SetSystem((map.MapUid, em.EnsureComponent<StarSystemMapComponent>(map.MapUid)), "WGSystemPallor");
                server.System<WGLatticeSystem>().Setup(map.MapUid);
                world = worlds.OpenGate(map.MapUid, new Vector2(110000f, 0f));
                Assert.That(worlds.EnsureGround(world), Is.True);
                ground = em.GetComponent<WGPlanetNetworkComponent>(world.Comp.Network!.Value).GroundMap;
                Assert.That(preloads.IsPreloading(ground), Is.True);
                Assert.That(worlds.GroundReady(world), Is.False);
                em.GetComponent<WGCathedralLandComponent>(ground).Tiles.Add(WGCathedralCell.Hole, "WGNoSuchTile");
            });

            await CathedralTestGround.Done(pair, () => !preloads.IsPreloading(ground), 5);
            await server.WaitAssertion(() =>
            {
                Assert.That(preloads.IsPreloading(ground), Is.False, "It never came to an end.");
                Assert.That(em.GetComponent<WGCathedralLandComponent>(ground).Plan, Is.Null);
                Assert.That(worlds.GroundReady(world), Is.False);
                Assert.That(worlds.TollNow(), Is.False);
                Assert.That(world.Comp!.Phase, Is.EqualTo(WGCathedralPhase.Under));
            });
        }
        finally
        {
            pair.ServerLogHandler.FailureLevel = failureLevel;
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>It hangs over a sector without a star system too, as that of a debug round, under a star nobody sees. Both are gone when it goes.</summary>
    [Test]
    public async Task HangsWhereThereIsNoStar()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var stars = server.System<StarSystemMapSystem>();
        var map = await pair.CreateTestMap();
        var at = new Vector2(0f, -24000f);
        StarSystemMapComponent sector = default!;
        EntityUid body = default;
        await server.WaitPost(() =>
        {
            sector = server.EntMan.EnsureComponent<StarSystemMapComponent>(map.MapUid);
            body = stars.WgAddPlanet((map.MapUid, sector), "WGPlanetCathedral", at);
        });
        await PlanetFixture.AttachViewer(pair, map.MapUid, new Vector2(60f, 60f));
        await pair.RunTicksSync(30);

        var seen = pair.Client.EntMan.GetComponent<StarSystemMapComponent>(pair.ToClientUid(map.MapUid));
        Assert.That(seen.StarSystem?.Planets.Select(planet => planet.Position), Is.EqualTo(new[] { at }), "It has no sky to hang in.");
        Assert.That(seen.StarSystem!.Star.Position.Length(), Is.GreaterThan(100000f), "A star has come into the sector with it.");
        Assert.That(SharedStarSystemMapSystem.WgSystemOf(sector), Is.Not.Null, "A ship on its way in sees nothing of it.");

        await server.WaitPost(() => stars.WgRemovePlanet((map.MapUid, sector), body, at));
        await pair.RunTicksSync(30);
        Assert.That(seen.StarSystem, Is.Null, "Something of it is left.");
        await pair.CleanReturnAsync();
    }

    /// <summary>It is heard all over its own pocket, louder the nearer, and aboard a ship in its orbit. In the sector nothing is while it is under.</summary>
    [Test]
    public async Task ItIsHeardFromItsSky()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        await PlanetFixture.EnableFeature(pair);
        var map = await pair.CreateTestMap();
        EntityUid pocket = default, orbit = default, ground = default;
        var (at, centre) = (Vector2.Zero, Vector2.Zero);
        await server.WaitAssertion(() =>
        {
            var worlds = server.System<WGCathedralWorldSystem>();
            server.System<StarSystemMapSystem>().SetSystem((map.MapUid, em.EnsureComponent<StarSystemMapComponent>(map.MapUid)), "WGSystemPallor");
            server.System<WGLatticeSystem>().Setup(map.MapUid);
            var world = worlds.OpenGate(map.MapUid, new Vector2(110000f, 0f));
            Assert.That(worlds.EnsureGround(world), Is.True);
            var body = world.Comp!.PocketBody!.Value;
            var network = em.GetComponent<WGPlanetNetworkComponent>(world.Comp.Network!.Value);
            (pocket, orbit, ground) = (em.GetComponent<TransformComponent>(body).MapUid!.Value, network.OrbitMap, network.GroundMap);
            (at, centre) = (server.System<SharedTransformSystem>().GetWorldPosition(body), network.Centre);
        });
        var viewer = await PlanetFixture.AttachViewer(pair, map.MapUid, new Vector2(60f, 60f));

        await Goes(map.MapUid, new Vector2(60f, 60f));
        Assert.That(Afar(), Is.Null, "It is heard where it isn't.");
        await Goes(pocket, at + new Vector2(0f, 700f));
        Assert.That(Afar(), Is.EqualTo(new WGShardAfar(1f, true, true, true, false)));
        await Goes(pocket, at + new Vector2(0f, 1800f));
        Assert.That(Afar()!.Value.Near, Is.InRange(0.7f, 0.8f));
        await Goes(pocket, at + new Vector2(0f, 9000f));
        Assert.That(Afar()!.Value.Near, Is.EqualTo(0.6f), "It can't be heard as far as its gate.");

        // Its wind goes out and comes in, and the bell is between them: one of the three is never long in coming.
        await CathedralTestGround.Done(pair, IsBreathing, 15);
        Assert.That(IsBreathing(), Is.True, "Its breath isn't heard.");
        // Whoever is loose in its orbit falls.
        var hull = await PlanetFixture.BuildHull(pair, em.GetComponent<TransformComponent>(orbit).MapID, centre + new Vector2(200f, 0f));
        await Goes(hull, new Vector2(7.5f, 4.5f));
        Assert.That(Afar()?.Near, Is.EqualTo(1f), "Nothing is heard aboard a ship in its orbit.");
        await Goes(ground, centre + new Vector2(0.5f, 0.5f));
        Assert.That(Afar(), Is.Null, "On the ground it is heard as from a ship.");
        await IsRead(pair, WGCathedralSounds.Knell);
        await pair.CleanReturnAsync();
        return;

        WGShardAfar? Afar() => client.System<WGCathedralSongSystem>().Afar;

        async Task Goes(EntityUid to, Vector2 where)
        {
            await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(viewer, new EntityCoordinates(to, where)));
            await pair.RunTicksSync(20);
        }

        bool IsBreathing()
        {
            var query = client.EntMan.AllEntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out var audio))
            {
                if (WGCathedralBreathSystem.Sounds.Any(sound => sound.Path == audio.FileName))
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// It tolls, rises, gives its place in the sector and sinks with whoever is on it, and clients' charts follow. A weather forecast computer
    /// tells of it only while it is up, or on the world itself.
    /// </summary>
    [Test]
    public async Task RisesAndSinksWithEveryoneOnIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        await PlanetFixture.EnableFeature(pair);
        await server.WaitPost(() => server.CfgMan.SetCVar(CavernCVars.Caverns, true));
        var map = await pair.CreateTestMap();
        var worlds = server.System<WGCathedralWorldSystem>();
        var transform = server.System<SharedTransformSystem>();
        Entity<WGCathedralWorldComponent> world = default;
        EntityUid walker = default, digger = default, pocketBody = default, pocketMap = default, body = default, forecasts = default;

        await server.WaitAssertion(() =>
        {
            // The sector: a star with one world of its own.
            server.System<StarSystemMapSystem>().SetSystem((map.MapUid, em.EnsureComponent<StarSystemMapComponent>(map.MapUid)), "WGSystemPallor");
            server.System<WGLatticeSystem>().Setup(map.MapUid);
            world = worlds.OpenGate(map.MapUid, new Vector2(110000f, 0f));
            Assert.That(worlds.EnsureGround(world), Is.True);
            Assert.That(worlds.GroundReady(world), Is.True);
            pocketBody = world.Comp.PocketBody!.Value;
            pocketMap = em.GetComponent<TransformComponent>(pocketBody).MapUid!.Value;
            var sky = em.GetComponent<WGCathedralOrbitComponent>(pocketMap);
            Assert.That(sky.Home, Is.True);
            Assert.That(sky.Burns, Is.False);
            Assert.That(em.HasComponent<WGCathedralOrbitComponent>(map.MapUid), Is.False);
            server.System<WGCathedralOrbitSystem>().SetChapel(2, WGChapelState.Broken, 0f);
        });
        await PlanetFixture.AttachViewer(pair, map.MapUid, new Vector2(60f, 60f));
        // The bells are only sent to those who have joined the round.
        await server.WaitPost(() => server.System<GameTicker>().PlayerJoinGame(pair.Player!, silent: true));
        await pair.RunTicksSync(30);
        var before = em.GetComponent<StarSystemMapComponent>(map.MapUid).StarSystem!.Planets.Count;
        var clientMap = pair.ToClientUid(map.MapUid);
        Assert.That(client.EntMan.GetComponent<StarSystemMapComponent>(clientMap).StarSystem!.Planets, Has.Count.EqualTo(before));

        var network = em.GetComponent<WGPlanetNetworkComponent>(world.Comp!.Network!.Value);
        var orbit = em.GetComponent<WGOrbitLayerComponent>(network.OrbitMap);
        await server.WaitAssertion(() =>
        {
            walker = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(network.GroundMap, network.Centre + new Vector2(0.5f, 0.5f)));
            digger = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(network.LowerLayers[0], network.Centre + new Vector2(0.5f, 0.5f)));
            Assert.That(orbit.Planet, Is.EqualTo(em.GetNetEntity(pocketBody)));
            Assert.That(worlds.SectorPosition(walker), Is.Null, "Under, it is nowhere in the sector.");
            forecasts = em.SpawnAttachedTo("WGComputerWeatherForecast", new EntityCoordinates(map.MapUid, new Vector2(80f, 80f)));
            Assert.That(IsForecast(), Is.False, "Its weather is forecast before anybody knows of it.");

            // What was carried off draws it, also from a ship in stasis.
            var relics = server.System<WGRelicSystem>();
            Assert.That(relics.Pulls(), Is.Empty);
            var page = em.SpawnAttachedTo("WGRelicPage", new EntityCoordinates(map.MapUid, new Vector2(700f, -300f)));
            server.System<PaperSystem>().SetContent((page, em.GetComponent<PaperComponent>(page)), "Mara Holt");
            foreach (var asleep in new[] { false, true })
            {
                server.System<MetaDataSystem>().SetEntityPaused(page, asleep);
                Assert.That(relics.Pulls().Single().At, Is.EqualTo(new Vector2(700f, -300f)), $"asleep: {asleep}");
                Assert.That(relics.TornOut("Mara Holt"), Is.True, $"asleep: {asleep}");
            }

            em.DeleteEntity(page);

            // Four bells, a breath apart, and it is there at the last.
            var chimes = Played(ChatSystem.DefaultAnnouncementSound);
            Assert.That(worlds.TollNow(), Is.True);
            Assert.That(world.Comp.Phase, Is.EqualTo(WGCathedralPhase.Tolling));
            Assert.That(Played("/Audio/_WG/Cathedral/Shard/notice.ogg"), Is.EqualTo(1), "Nothing is heard with the notice.");
            for (var bell = 1; bell <= 4; bell++)
            {
                Assert.That(WGCathedralBreath.At(world.Comp.Next), Is.EqualTo(WGCathedralBreath.Stroke).Within(1e-3), "It moves off the stroke.");
                Assert.That(world.Comp.SectorBody, Is.Null);
                worlds.Step(world, world.Comp.Next);
                Assert.That(world.Comp.Bells, Is.EqualTo(bell));
            }

            Assert.That(world.Comp.Phase, Is.EqualTo(WGCathedralPhase.Up));
            Assert.That(Played(WGCathedralSounds.Arrives), Is.EqualTo(1), "It comes without a sound.");
            Assert.That(Played(ChatSystem.DefaultAnnouncementSound), Is.EqualTo(chimes), "It is announced as anything else is.");
            Assert.That(IsForecast(), Is.True, "It hangs in the sector and has no weather.");
            em.GetComponent<WGWeatherForecastConsoleComponent>(forecasts).Selected = em.GetNetEntity(world.Comp.Network);
            body = world.Comp.SectorBody!.Value;
            var at = transform.GetWorldPosition(body);
            var planet = em.GetComponent<WGSectorPlanetComponent>(body);
            Assert.Multiple(() =>
            {
                Assert.That(em.GetComponent<TransformComponent>(body).MapUid, Is.EqualTo(map.MapUid));
                Assert.That(at.Length(), Is.InRange(19990f, 34010f));
                Assert.That(planet.OrbitMap, Is.EqualTo(em.GetNetEntity(network.OrbitMap)));
                Assert.That(planet.Network, Is.EqualTo(em.GetNetEntity(world.Comp.Network!.Value)));
                Assert.That(orbit.Planet, Is.EqualTo(em.GetNetEntity(body)));
                Assert.That(network.Planet, Is.EqualTo(body));
                Assert.That((worlds.SectorPosition(digger)!.Value - at).Length(), Is.LessThan(1f));
                Assert.That((world.Comp.Sinks - world.Comp.Rose).TotalMinutes, Is.EqualTo(30).Within(0.01));
            });
        });
        await IsRead(pair, WGCathedralSounds.Arrives);
        await IsRead(pair, WGCathedralSounds.Leaves);
        // What its disc shows goes with it, in both skies, and changes in both.
        await server.WaitPost(() =>
        {
            var disc = server.System<WGCathedralOrbitSystem>();
            disc.SetChapel(0, WGChapelState.Stands, 0.5f);
            disc.SetChapel(4, WGChapelState.Turned, 1f);
            disc.SetLamps(42);
            disc.SetAlarm(true);
        });
        await pair.RunTicksSync(30);
        Assert.That(client.EntMan.GetComponent<StarSystemMapComponent>(clientMap).StarSystem!.Planets, Has.Count.EqualTo(before + 1));
        var seen = client.EntMan.GetComponent<WGCathedralOrbitComponent>(clientMap);
        var under = em.GetComponent<WGCathedralOrbitComponent>(pocketMap);
        Assert.Multiple(() =>
        {
            Assert.That((seen.At - world.Comp.Spot!.Value).Length(), Is.LessThan(1f));
            Assert.That(seen.Chapels, Is.EqualTo(new[] { WGChapelState.Stands, WGChapelState.Stands, WGChapelState.Broken, WGChapelState.Stands, WGChapelState.Turned, WGChapelState.Stands }));
            Assert.That(seen.Parts[0], Is.EqualTo(0.5f));
            Assert.That(seen.Lamps, Is.EqualTo(42));
            Assert.That(seen.Alarm, Is.True);
            Assert.That(seen.Burns, Is.True);
            Assert.That(seen.Until, Is.EqualTo(world.Comp.Sinks));
            Assert.That(under.Chapels, Is.EqualTo(seen.Chapels));
            Assert.That(under.Goes, Is.EqualTo(world.Comp.Rose), "The world still hangs in its pocket.");
            Assert.That(seen.Home, Is.False);
        });

        // A ship that leaves orbit comes out where the world hangs now, and one that arrives keeps its bearing.
        var leaver = await PlanetFixture.BuildLander(pair, em.GetComponent<TransformComponent>(network.OrbitMap).MapID, network.Centre + new Vector2(60f, 0f));
        var arriver = await PlanetFixture.BuildLander(pair, map.MapId, transform.GetWorldPosition(body) + new Vector2(0f, 90f));
        await server.WaitAssertion(() =>
        {
            var orbits = server.System<WGOrbitEntrySystem>();
            var at = transform.GetWorldPosition(body);
            Assert.That(orbits.TryLeaveOrbit(PlanetFixture.FindShuttleConsole(em, leaver), out var reason), Is.True, $"Refused: {reason}");
            var hop = em.GetComponent<WGPlanetHopComponent>(leaver);
            Assert.That(hop.TargetMap, Is.EqualTo(map.MapUid));
            Assert.That((hop.Target - at).Length(), Is.LessThan(orbit.Range), "She comes out nowhere near it.");

            Assert.That(orbits.TryEnterOrbit(PlanetFixture.FindShuttleConsole(em, arriver), body, out reason), Is.True, $"Refused: {reason}");
            hop = em.GetComponent<WGPlanetHopComponent>(arriver);
            Assert.That(hop.TargetMap, Is.EqualTo(network.OrbitMap));
            Assert.That((hop.Target - network.Centre - new Vector2(0f, 90f)).Length(), Is.LessThan(40f), "She arrives on the wrong side of it.");
        });

        await server.WaitAssertion(() =>
        {
            // Told, then gone; nothing on it is touched.
            worlds.Step(world, world.Comp.Next);
            Assert.That(world.Comp.Phase, Is.EqualTo(WGCathedralPhase.Sinking));
            Assert.That(world.Comp.Next, Is.EqualTo(world.Comp.Sinks));
            worlds.Step(world, world.Comp.Next);
            Assert.That(world.Comp.Phase, Is.EqualTo(WGCathedralPhase.Under));
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(em.EntityExists(body), Is.False, "It still hangs in the sector.");
            Assert.That(em.HasComponent<WGCathedralOrbitComponent>(map.MapUid), Is.False);
            Assert.That(em.GetComponent<WGCathedralOrbitComponent>(pocketMap).Goes, Is.Null);
            Assert.That(em.GetComponent<WGCathedralOrbitComponent>(pocketMap).Burns, Is.False);
            Assert.That(em.EntityExists(world.Comp.Network), Is.True, "Sinking deleted the world.");
            Assert.That(em.GetComponent<TransformComponent>(walker).MapUid, Is.EqualTo(network.GroundMap));
            Assert.That(em.GetComponent<TransformComponent>(digger).MapUid, Is.EqualTo(network.LowerLayers[0]));
            Assert.That(orbit.Planet, Is.EqualTo(em.GetNetEntity(pocketBody)));
            Assert.That(network.Planet, Is.EqualTo(pocketBody));
            Assert.That(worlds.SectorPosition(walker), Is.Null);
            Assert.That(world.Comp.Rises, Is.EqualTo(1));
            Assert.That(em.GetComponent<StarSystemMapComponent>(map.MapUid).StarSystem!.Planets, Has.Count.EqualTo(before));
            Assert.That(IsForecast(), Is.False, "Its weather is forecast still.");
        }));
        await server.WaitAssertion(() =>
        {
            transform.SetCoordinates(forecasts, new EntityCoordinates(network.GroundMap, network.Centre + new Vector2(2.5f, 0.5f)));
            Assert.That(IsForecast(), Is.True, "Whoever is on it can't have its weather.");
            em.DeleteEntity(forecasts);
        });
        Assert.That(client.EntMan.GetComponent<StarSystemMapComponent>(clientMap).StarSystem!.Planets, Has.Count.EqualTo(before));

        // And up again, and sent home early. It comes up beside no ship, and those two may lie near the place.
        await server.WaitAssertion(() =>
        {
            em.DeleteEntity(leaver);
            em.DeleteEntity(arriver);
            Assert.That(worlds.TollNow(new Vector2(0f, -24000f)), Is.True);
            for (var bell = 1; bell <= 4; bell++)
                worlds.Step(world, world.Comp.Next);
            Assert.That(world.Comp.Spot, Is.EqualTo(new Vector2(0f, -24000f)), "A chosen place that is clear is where it rises.");

            // On the evening of no lamps its villages are dark from orbit too.
            var feasts = server.System<WGCathedralFeastSystem>();
            feasts.Keep("WGFeastLampsOut");
            Assert.That(em.GetComponent<WGCathedralOrbitComponent>(pocketMap).LampsOut, Is.True, "Its villages are lit.");
            feasts.Keep(null);
            Assert.That(em.GetComponent<WGCathedralOrbitComponent>(pocketMap).LampsOut, Is.False);
        });

        // What isn't heard on its ground isn't heard from its sky.
        await Heard("WGFeastSilence", 0, false, false);
        await Heard(null, 1 << (int) WGCathedralChapelKind.Belfry, true, false);
        await Heard(null, 0b111111, false, false);
        await Heard(null, 0, true, true);

        // Whoever is down there is told that it goes, with no transceiver to hear it by.
        var visitor = await PlanetFixture.AttachViewer(pair, network.GroundMap, network.Centre + new Vector2(0.5f, 0.5f));
        var minutes = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGPlanetCommsSystem>().CanReach(null, visitor), Is.False, "They would have heard it anyway.");
            var sinks = world.Comp.Sinks;
            Assert.That(worlds.Hurry(System.TimeSpan.FromMinutes(2)), Is.True);
            Assert.That(world.Comp.Sinks, Is.LessThan(sinks));
            Assert.That(world.Comp.Phase, Is.EqualTo(WGCathedralPhase.Sinking));
            // It goes on a stroke, so it can be nearer three minutes than two.
            minutes = (int) System.Math.Round((world.Comp.Sinks - server.ResolveDependency<IGameTiming>().CurTime).TotalMinutes);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var texts = client.ResolveDependency<ILocalizationManager>();
            var chat = client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            var lines = chat.History.Select(line => line.Msg).ToList();
            var goes = lines.Find(line => line.Message == texts.GetString("wg-cathedral-world-sinks"));
            Assert.That(goes, Is.Not.Null, "Nobody tells those on it that it goes.");
            Assert.That(goes!.WrappedMessage, Does.Not.Contain("Announcement"), "It has a heading over it.");
            Assert.That(lines.Select(line => line.Message), Does.Contain(texts.GetString("wg-cathedral-world-left", ("minutes", minutes))), "Nobody tells them when.");
        });
        await server.WaitAssertion(() =>
        {
            worlds.Step(world, world.Comp.Next);
            Assert.That(world.Comp.Phase, Is.EqualTo(WGCathedralPhase.Under));
            Assert.That(em.EntityExists(world.Comp.Network), Is.True);
        });
        await pair.CleanReturnAsync();
        return;

        // How many of a sound are playing.
        int Played(string file)
        {
            var (count, query) = (0, em.AllEntityQueryEnumerator<AudioComponent>());
            while (query.MoveNext(out var audio))
            {
                if (audio.FileName == file)
                    count++;
            }

            return count;
        }

        // Whether both skies come to be sung in, and rung, on a feast and with these of its chapels gone.
        async Task Heard(string? feast, int lapsed, bool sings, bool rings)
        {
            await server.WaitPost(() =>
            {
                server.System<WGCathedralFeastSystem>().Keep(feast);
                em.GetComponent<WGCathedralLayerComponent>(network.GroundMap).Lapsed = (byte) lapsed;
            });
            await CathedralTestGround.Done(pair, () => IsSo(pocketMap) && IsSo(map.MapUid), 5);
            await server.WaitAssertion(() =>
            {
                Assert.That(IsSo(pocketMap), Is.True, $"In its pocket, on {feast ?? "no feast"}, with {lapsed} gone.");
                Assert.That(IsSo(map.MapUid), Is.True, $"In the sector, on {feast ?? "no feast"}, with {lapsed} gone.");
            });
            return;

            bool IsSo(EntityUid sky)
            {
                var disc = em.GetComponent<WGCathedralOrbitComponent>(sky);
                return disc.Sings == sings && disc.Rings == rings;
            }
        }

        // Whether the forecast computer names the world, or shows it.
        bool IsForecast()
        {
            var state = server.System<WGWeatherForecastConsoleSystem>().BuildState((forecasts, em.GetComponent<WGWeatherForecastConsoleComponent>(forecasts)));
            var shard = em.GetNetEntity(world.Comp!.Network!.Value);
            return state.Selected == shard || state.Worlds.Any(one => one.World == shard);
        }
    }

    /// <summary>Waits until the client has read a sound beforehand: at its first note that would stall the picture.</summary>
    private static async Task IsRead(TestPair pair, string file)
    {
        var preload = pair.Client.System<WGAudioPreloadSystem>();
        await CathedralTestGround.Done(pair, () => preload.IsReady(new ResPath(file)));
        Assert.That(preload.IsReady(new ResPath(file)), Is.True, $"{file} isn't read until it is played.");
    }
}
