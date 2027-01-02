#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Client._WG.Lattice;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server._WG.Rests;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Lattice;
using Content.Shared.Alert;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The Shard's rift: where its gate stands, who may go in by it and who may leave.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralWorldSystem))]
public sealed class CathedralRiftTest
{
    /// <summary>The gate stands in the deep Coda, clear of every Rest, and its rift asks for nothing.</summary>
    [Test]
    public async Task TheGateStandsInTheDeep()
    {
        await using var pair = await PoolManager.GetServerClient();
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var rests = em.System<WGRestSystem>();
            var worlds = em.System<WGCathedralWorldSystem>();
            em.System<WGLatticeSystem>().Setup(map.MapUid);
            for (var i = 0; i < 4; i++)
                rests.PlaceAt(map.MapUid, new Angle(i * 1.5).ToVec() * 100000f);

            var gate = worlds.PlaceGate(map.MapUid);
            var at = em.System<SharedTransformSystem>().GetWorldPosition(gate);
            Assert.That(at.Length(), Is.InRange(99900f, 118100f));
            foreach (var rest in rests.RestsOn(map.MapUid))
                Assert.That((rest.Position - at).Length(), Is.GreaterThanOrEqualTo(20000f));

            var rift = em.GetComponent<WGRiftComponent>(gate.Comp.Rift);
            Assert.Multiple(() =>
            {
                Assert.That(rift.Toll, Is.Null, "It asks who is flying, not for a shard.");
                Assert.That(rift.Kind?.Id, Is.EqualTo("WGPocketCathedral"));
                Assert.That(rift.Home, Is.EqualTo(at));
                Assert.That(gate.Comp.Phase, Is.EqualTo(Content.Shared._WG.Cathedral.World.WGCathedralPhase.Under));
                Assert.That(worlds.TryGetWorld(out var found) && found.Value.Owner == gate.Owner, Is.True);
            });
            em.DeleteEntity(gate.Comp.Rift);
            em.DeleteEntity(gate);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>By its gate the Coda plays no tricks on anybody, and the word comes out whole. Further off it is as bad as ever.</summary>
    [Test]
    public async Task QuietRoundTheGate()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var at = new Vector2(110000f, 0f);
        const string ship = "a ship with a long name";
        var worlds = server.System<WGCathedralWorldSystem>();
        var words = server.System<WGCathedralAgreementSystem>();
        var alerts = server.System<AlertsSystem>();
        var profile = server.ProtoMan.Index<WGLatticeProfilePrototype>("WGDefault");
        await server.WaitPost(() =>
        {
            server.System<WGLatticeSystem>().Setup(map.MapUid);
            worlds.OpenGate(map.MapUid, at);
        });
        var viewer = await PlanetFixture.AttachViewer(pair, map.MapUid, at + new Vector2(300f, 0f));
        await server.WaitPost(() => server.System<SharedGodmodeSystem>().EnableGodmode(viewer));
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGDriftComponent>(viewer).Drift, Is.GreaterThan(0f), "The Coda is the Coda here too: it only doesn't show.");
            Assert.That(alerts.IsShowingAlert(viewer, "WGDrift"), Is.False);
            Assert.That(words.Whole(viewer), Is.True);
        });
        await client.WaitAssertion(() =>
        {
            var view = client.System<WGLatticeViewSystem>();
            Assert.That(view.SeesThrough(), Is.True);
            Assert.That(view.Garble(ship, pair.ToClientUid(map.MapUid), null, 1), Is.EqualTo(ship));
            Assert.That(client.System<WGLatticeHallucinationSystem>().LocalLevel(), Is.Zero);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGDriftEffectsSystem>().Roll(pair.Player!, viewer, 90f, profile), Is.False);
            server.System<SharedTransformSystem>().SetWorldPosition(viewer, at + new Vector2(3500f, 0f));
            Assert.That(server.System<WGDriftEffectsSystem>().Roll(pair.Player!, viewer, 90f, profile), Is.True, "Nothing is due anywhere, so this shows nothing.");
        });
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(alerts.IsShowingAlert(viewer, "WGDrift"), Is.True);
            Assert.That(words.Whole(viewer), Is.False);
        });
        await client.WaitAssertion(() =>
        {
            var view = client.System<WGLatticeViewSystem>();
            Assert.That(view.SeesThrough(), Is.False);
            Assert.That(view.Garble(ship, pair.ToClientUid(map.MapUid), null, 1), Is.Not.EqualTo(ship));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Only a living hand of the Choir's at the helm takes a ship in, and the pocket behind it is the Shard's.</summary>
    [Test]
    public async Task OnlyTheChoirGoIn()
    {
        await using var pair = await PoolManager.GetServerClient();
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var at = new Vector2(100000f, 0f);
        var ship = await PlanetFixture.BuildLander(pair, map.MapId, at);
        var other = await PlanetFixture.BuildLander(pair, map.MapId, at + new Vector2(200f, 0f));

        EntityUid pocket = default;
        Entity<WGCathedralWorldComponent> gate = default;
        await server.WaitAssertion(() =>
        {
            var rests = em.System<WGRestSystem>();
            var worlds = em.System<WGCathedralWorldSystem>();
            em.System<WGLatticeSystem>().Setup(map.MapUid);
            gate = worlds.OpenGate(map.MapUid, at);
            var rift = (gate.Comp.Rift, em.GetComponent<WGRiftComponent>(gate.Comp.Rift));
            var pilots = em.GetComponent<ShuttleConsoleComponent>(PlanetFixture.FindShuttleConsole(em, ship)).SubscribedPilots;
            var group = new HashSet<EntityUid> { ship };

            Assert.That(rests.PullThrough(ship, rift), Is.False, "Nobody was flying her.");

            var crew = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(ship).Coordinates);
            pilots.Add(crew);
            Assert.That(worlds.ChoirAtHelm(group), Is.False, "Any pilot will do, it seems.");
            Assert.That(rests.PullThrough(ship, rift), Is.False);
            Assert.That(rests.IsOpen(gate), Is.False, "A ship turned away still opened the pocket.");

            var member = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(ship).Coordinates);
            em.EnsureComponent<WGChoirMemberComponent>(member);
            Assert.That(worlds.ChoirAtHelm(group), Is.False, "A passenger of the Choir's isn't flying.");

            pilots.Add(member);
            Assert.That(worlds.ChoirAtHelm(group), Is.True);
            Assert.That(worlds.ChoirAtHelm(new HashSet<EntityUid> { ship, other }), Is.True, "A ship docked to hers goes with her.");
            Assert.That(worlds.ChoirAtHelm(new HashSet<EntityUid> { other }), Is.False);

            em.System<MobStateSystem>().ChangeMobState(member, MobState.Dead);
            Assert.That(worlds.ChoirAtHelm(group), Is.False, "The dead can't fly.");
            em.System<MobStateSystem>().ChangeMobState(member, MobState.Alive);

            Assert.That(rests.PullThrough(ship, rift), Is.True);
            pocket = rests.EnsurePocket(gate);
            Assert.That(em.GetComponent<WGPocketComponent>(pocket).Kind?.Id, Is.EqualTo("WGPocketCathedral"));
            Assert.That(rests.Furnished, Is.True, "Nothing drifts in the Shard's pocket.");
        });

        // Anyone leaves by the way back, with nobody of the Choir aboard.
        await server.WaitAssertion(() =>
        {
            var rests = em.System<WGRestSystem>();
            var rifts = em.EntityQueryEnumerator<WGRiftComponent, TransformComponent>();
            Entity<WGRiftComponent>? back = null;
            while (rifts.MoveNext(out var uid, out var rift, out var xform))
            {
                if (xform.MapUid == pocket && rift.Back)
                    back = (uid, rift);
            }

            Assert.That(back, Is.Not.Null, "The pocket has no way back.");
            Assert.That(rests.PullThrough(other, back!.Value), Is.True);
            Assert.That(rests.Exit(back.Value.Comp)!.Value.MapId, Is.EqualTo(map.MapId));
            em.DeleteEntity(gate.Comp!.Rift);
            em.DeleteEntity(gate);
        });
        await pair.CleanReturnAsync();
    }
}
