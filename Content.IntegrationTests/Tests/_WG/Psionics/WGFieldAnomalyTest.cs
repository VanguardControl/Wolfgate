using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Anomaly;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Anomaly;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The anomaly: only psion eyes see it, it strengthens the field, keeps clear of hostile encounters, goes by under a shrine and obeys a storyteller.</summary>
[TestFixture]
[TestOf(typeof(WGFieldAnomalySystem))]
public sealed class WGFieldAnomalyTest
{
    private const string Hush = "WGPsionicHush";

    private static float FieldAt(IEntityManager entMan, EntityUid uid, MapCoordinates at)
    {
        var ev = new WGPsionicFieldEvent(uid, at, 1f);
        entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
        return ev.Strength;
    }

    [Test]
    public async Task TheFieldIsStrongerBesideTheAnomaly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var anomalies = server.System<WGFieldAnomalySystem>();
        var psionics = server.System<WGPsionicsSystem>();
        var mob = EntityUid.Invalid;
        var anomaly = EntityUid.Invalid;
        var auto = false;

        await server.WaitAssertion(() =>
        {
            auto = server.CfgMan.GetCVar(WGFieldAnomalyCVars.Auto);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Auto, false);
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, 500f), map.MapId));
            psionics.MakePsion(mob, 1, Hush);
            anomaly = anomalies.Summon(new MapCoordinates(new Vector2(510f, 500f), map.MapId));
            Assert.That(anomalies.Find(map.MapId), Is.EqualTo(anomaly));
            Assert.That(anomalies.Summon(new MapCoordinates(new Vector2(520f, 500f), map.MapId)), Is.EqualTo(anomaly), "a second summon made a second anomaly.");

            var vis = entMan.GetComponent<VisibilityComponent>(anomaly);
            Assert.That(vis.Layer & WGPsionics.UndertowLayer, Is.Not.Zero, "the anomaly isn't on the Undertow's layer.");
            Assert.That(vis.Layer & 1, Is.Zero, "the anomaly is visible to ordinary eyes.");

            var near = FieldAt(entMan, mob, new MapCoordinates(new Vector2(500f, 500f), map.MapId));
            var far = FieldAt(entMan, mob, new MapCoordinates(new Vector2(500f, 500f + 100000f), map.MapId));
            var nowhere = FieldAt(entMan, mob, MapCoordinates.Nullspace);
            Assert.That(near, Is.GreaterThan(far), "the field is no stronger beside the anomaly.");
            Assert.That(far, Is.EqualTo(1f));
            Assert.That(nowhere, Is.EqualTo(1f), "a place no Lattice reaches was strengthened.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGFieldAnomalyComponent>(anomaly).Pressed, Does.Contain(mob), "a psion beside the anomaly didn't feel it.");
            anomalies.Dismiss(map.MapId);
            Assert.That(anomalies.Find(map.MapId), Is.Null, "dismiss left the anomaly.");
            Assert.That(entMan.Deleted(anomaly));
            entMan.DeleteEntity(mob);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Auto, auto);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ItNeverWandersNearAHostileEncounter()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var anomalies = server.System<WGFieldAnomalySystem>();

        await server.WaitAssertion(() =>
        {
            var clear = server.CfgMan.GetCVar(WGFieldAnomalyCVars.KeepClear);
            var min = server.CfgMan.GetCVar(WGFieldAnomalyCVars.MinDistance);
            var max = server.CfgMan.GetCVar(WGFieldAnomalyCVars.MaxDistance);
            var spots = new[] { new Vector2(2000f, 0f), new Vector2(-3000f, 1000f), new Vector2(0f, -4000f) };
            var hostile = new List<EntityUid>();
            foreach (var spot in spots)
            {
                var uid = entMan.Spawn(null, new MapCoordinates(spot, map.MapId));
                entMan.EnsureComponent<WGEncounterComponent>(uid).Category = WGEncounterCategory.Threat;
                hostile.Add(uid);
            }

            var picked = 0;
            for (var i = 0; i < 300; i++)
            {
                if (!anomalies.TryPickPoint(map.MapId, Vector2.Zero, out var point))
                    continue;

                picked++;
                Assert.That(point.Length(), Is.InRange(min - 1f, max + 1f));
                foreach (var spot in spots)
                {
                    Assert.That((point - spot).Length(), Is.GreaterThanOrEqualTo(clear), $"the anomaly picked {point}, within the keep-clear distance of a hostile encounter at {spot}.");
                }
            }

            Assert.That(picked, Is.GreaterThan(250), "the anomaly could hardly find anywhere to go.");
            foreach (var uid in hostile)
            {
                entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ItGoesWhereItIsSentAndStays()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var anomalies = server.System<WGFieldAnomalySystem>();
        var transforms = server.System<SharedTransformSystem>();
        var anomaly = EntityUid.Invalid;
        var auto = false;
        var destination = new Vector2(300f, 500f);

        await server.WaitAssertion(() =>
        {
            auto = server.CfgMan.GetCVar(WGFieldAnomalyCVars.Auto);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Auto, false);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Speed, 80f);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Turn, 360f);
            anomaly = anomalies.Summon(new MapCoordinates(new Vector2(300f, 300f), map.MapId));
            anomalies.SendTo(map.MapId, destination);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 6f));
        await server.WaitAssertion(() =>
        {
            Assert.That((transforms.GetWorldPosition(anomaly) - destination).Length(), Is.LessThan(30f), "the anomaly never reached the point it was sent to.");
            Assert.That(entMan.GetComponent<TransformComponent>(anomaly).MapID, Is.EqualTo(map.MapId));
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 3f));
        await server.WaitAssertion(() =>
        {
            Assert.That((transforms.GetWorldPosition(anomaly) - destination).Length(), Is.LessThan(30f), "a held anomaly wandered off.");
            anomalies.Release(map.MapId);
            var comp = entMan.GetComponent<WGFieldAnomalyComponent>(anomaly);
            Assert.That(comp.Held, Is.False);
            anomalies.Dismiss(map.MapId);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Speed, WGFieldAnomalyCVars.Speed.DefaultValue);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Turn, WGFieldAnomalyCVars.Turn.DefaultValue);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Auto, auto);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ItIsSeenComing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var anomalies = server.System<WGFieldAnomalySystem>();
        var undertow = server.System<WGPsionicUndertowSystem>();
        var mob = EntityUid.Invalid;
        var net = NetEntity.Invalid;

        await server.WaitAssertion(() =>
        {
            // Without it every client is sent everything.
            server.CfgMan.SetCVar(CVars.NetPVS, true);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Auto, false);
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, 500f), map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            server.System<WGPsionicsSystem>().MakePsion(mob);
            net = entMan.GetNetEntity(anomalies.Summon(new MapCoordinates(new Vector2(532f, 500f), map.MapId)));
        });

        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Sent(), Is.False, "somebody who wasn't looking was sent the anomaly."));
        await server.WaitAssertion(() =>
        {
            anomalies.Summon(new MapCoordinates(new Vector2(590f, 500f), map.MapId));
            Assert.That(undertow.ToggleLook(mob));
        });

        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Sent(), Is.False, "somebody was sent the anomaly from far off."));
        await server.WaitAssertion(() => anomalies.Summon(new MapCoordinates(new Vector2(532f, 500f), map.MapId)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Sent(), "the anomaly was not sent before its nose was in view."));
        await pair.CleanReturnAsync();

        bool Sent() => client.EntMan.TryGetEntity(net, out _);
    }

    [Test]
    public async Task ItGoesByUnderneathAShrineAndOn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var anomalies = server.System<WGFieldAnomalySystem>();
        var transforms = server.System<SharedTransformSystem>();
        var place = new MapCoordinates(new Vector2(1500f, 0f), map.MapId);
        var anomaly = EntityUid.Invalid;
        var start = Vector2.Zero;
        var way = Vector2.Zero;
        var auto = false;

        await server.WaitAssertion(() =>
        {
            auto = server.CfgMan.GetCVar(WGFieldAnomalyCVars.Auto);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Auto, false);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Speed, 80f);
            Assert.That(anomalies.TryPassUnder(place), Is.False, "a map with no anomaly had one go by.");

            anomaly = anomalies.Summon(new MapCoordinates(new Vector2(-1500f, 0f), map.MapId));
            var comp = entMan.GetComponent<WGFieldAnomalyComponent>(anomaly);
            anomalies.SendTo(map.MapId, new Vector2(-1600f, 0f));
            Assert.That(anomalies.TryPassUnder(place), Is.False, "an anomaly somebody held was taken away.");
            anomalies.Release(map.MapId);

            // Whoever sees it would see it vanish.
            var mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-1520f, 0f), map.MapId));
            server.System<WGPsionicsSystem>().MakePsion(mob);
            Assert.That(server.System<WGPsionicUndertowSystem>().ToggleLook(mob));
            Assert.That(anomalies.TryPassUnder(place), Is.False, "the anomaly vanished in front of somebody.");
            entMan.DeleteEntity(mob);

            var hostile = entMan.Spawn(null, new MapCoordinates(new Vector2(1500f, 600f), map.MapId));
            var encounter = entMan.EnsureComponent<WGEncounterComponent>(hostile);
            encounter.Category = WGEncounterCategory.Threat;
            Assert.That(anomalies.TryPassUnder(place), Is.False, "the anomaly went near a hostile encounter.");

            encounter.Category = WGEncounterCategory.Traffic;
            Assert.That(anomalies.TryPassUnder(place), "the anomaly wouldn't come.");
            entMan.DeleteEntity(hostile);
            Assert.That(comp.Passing);
            Assert.That(anomalies.TryPassUnder(place), Is.False, "the anomaly was turned round on its way.");
            start = transforms.GetWorldPosition(anomaly);
            way = Vector2.Normalize(comp.Target!.Value - start);
            var to = place.Position - start;
            Assert.That(to.Length(), Is.GreaterThan(32f), "the anomaly came out of nowhere on top of the shrine.");
            Assert.That(Vector2.Dot(to, way), Is.GreaterThan(32f), "the anomaly is not coming towards the shrine.");
            Assert.That(Math.Abs(to.X * way.Y - to.Y * way.X), Is.InRange(3f, 6f), "the anomaly doesn't go by to one side of the shrine.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Vector2.Dot(transforms.GetWorldPosition(anomaly) - place.Position, way), Is.GreaterThan(20f), "the anomaly never came out on the other side.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGFieldAnomalyComponent>(anomaly).Passing, Is.False, "the anomaly never went back to wandering.");
            anomalies.Dismiss(map.MapId);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Speed, WGFieldAnomalyCVars.Speed.DefaultValue);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Auto, auto);
        });

        await pair.CleanReturnAsync();
    }
}
