#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Lattice;
using Content.Shared._WG.Lattice;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>How the Cathedral wakes as the anchors fall, and what the Lantern does after Tacet.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralSystem))]
public sealed class CathedralVigilTest
{
    /// <summary>Somebody is in one of four, and which can't be seen from outside.</summary>
    [Test]
    public async Task MostTombsAreEmpty()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var grid = CathedralTestGround.Create(em, server.ResolveDependency<ITileDefinitionManager>(), map.MapId);
            var taken = Enumerable.Range(0, 200).Select(i => CathedralTestGround.Put(em, grid, "WGCathedralSarcophagus", i % 50, i / 50))
                .Count(tomb => em.GetComponent<WGCathedralSleeperComponent>(tomb).Rises.Count > 0);
            Assert.That(taken, Is.InRange(15, 100), "There is somebody in nearly all of them, or in none.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CathedralWakesWithTheLatticesEnd()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var ticks = (int) server.ResolveDependency<IGameTiming>().TickRate;
        var map = await pair.CreateTestMap();
        var lattice = em.System<WGLatticeSystem>();
        var transform = em.System<SharedTransformSystem>();

        EntityUid grid = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGLatticeEndgameCVars.Tacet, false);
            lattice.Setup(map.MapUid);
            grid = CathedralTestGround.Create(em, server.ResolveDependency<ITileDefinitionManager>(), map.MapId);
            CathedralTestGround.Put(em, grid, "WGCathedralAltar", 2, 0);
            for (var i = 0; i < 6; i++)
            {
                CathedralTestGround.Put(em, grid, "WGCathedralKnightStatueLeft", 10 + i, 3);
                CathedralTestGround.Put(em, grid, "WGCathedralGargoyle", 10 + i, -3);
            }

            // Somebody is in both of these.
            foreach (var x in new[] { 30, 50 })
            {
                var tomb = CathedralTestGround.Put(em, grid, "WGCathedralSarcophagus", x, 0);
                em.GetComponent<WGCathedralSleeperComponent>(tomb).Rises = new() { "WGRemadeUndying" };
            }
        });
        await pair.RunTicksSync(ticks * 2);

        int Watchers() => em.EntityQuery<WGCathedralWatcherComponent, TransformComponent>().Count(w => w.Item2.GridUid == grid);
        var start = 0;

        // Lifting the Keystone off the altar wakes the knights.
        await server.WaitPost(() =>
        {
            start = Watchers();
            Assert.That(start, Is.EqualTo(12), "Six knights and six gargoyles were set out.");
            var altar = em.EntityQuery<WGCathedralAltarComponent, TransformComponent>().First(a => a.Item2.GridUid == grid);
            var stone = altar.Item1.Current!.Value;
            transform.SetWorldPosition(stone, transform.GetWorldPosition(altar.Item2) + new Vector2(3f, 0f));
        });
        await pair.RunTicksSync(ticks * 6);
        await server.WaitAssertion(() =>
            Assert.That(Watchers(), Is.EqualTo(start - 4), "Lifting the Keystone should wake four watchers."));

        // A sealed sarcophagus opens for a player who comes near.
        EntityUid player = default;
        await server.WaitPost(() =>
        {
            var tomb = em.EntityQuery<WGCathedralSleeperComponent, TransformComponent>()
                .First(s => s.Item2.GridUid == grid && s.Item1.Rises.Count > 0 && s.Item2.LocalPosition.X < 40f);
            player = em.SpawnAttachedTo("MobHuman", tomb.Item2.Coordinates.Offset(new Vector2(1f, 0f)));
            var minds = server.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Cathedral Vigil Tester");
            minds.TransferTo(mind.Owner, player);
        });
        await pair.RunTicksSync(ticks * 2);
        await server.WaitAssertion(() =>
        {
            var sealedTombs = em.EntityQuery<WGCathedralSleeperComponent, TransformComponent>()
                .Count(s => s.Item2.GridUid == grid && s.Item1.Rises.Count > 0);
            Assert.That(sealedTombs, Is.EqualTo(1), "The sarcophagus beside the player should have opened.");
        });

        // A fallen anchor makes it watchful and wakes two more; losing them all opens it.
        await server.WaitPost(() =>
        {
            var anchors = em.AllEntities<WGLatticeAnchorComponent>()
                .Where(a => a.Comp.Primary && em.GetComponent<TransformComponent>(a).MapUid == map.MapUid)
                .Select(a => a.Owner)
                .ToList();
            em.DeleteEntity(anchors[0]);
        });
        await pair.RunTicksSync(ticks * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Watchers(), Is.EqualTo(start - 6), "A fallen anchor should wake two watchers.");
            Assert.That(em.GetComponent<WGCathedralGridComponent>(grid).Vigil, Is.EqualTo(WGCathedralVigil.Watchful));
        });

        await server.WaitPost(() =>
        {
            foreach (var anchor in em.AllEntities<WGLatticeAnchorComponent>()
                         .Where(a => a.Comp.Primary && a.Comp.Active && em.GetComponent<TransformComponent>(a).MapUid == map.MapUid))
                em.DeleteEntity(anchor);
        });
        await pair.RunTicksSync(ticks * 2);
        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<WGCathedralGridComponent>(grid).Vigil, Is.EqualTo(WGCathedralVigil.Open)));

        // After Tacet the church is no refuge, but a Keystone set down becomes a Lantern, which is.
        await server.WaitPost(() =>
            lattice.Tacet((map.MapUid, em.GetComponent<WGLatticeFieldComponent>(map.MapUid))));
        await pair.RunTicksSync(ticks * 2);
        await server.WaitPost(() =>
        {
            Assert.That(em.GetComponent<WGCathedralGridComponent>(grid).Vigil, Is.EqualTo(WGCathedralVigil.Lantern));
            Assert.That(em.HasComponent<WGLatticeHavenComponent>(grid), Is.False);

            // What rose may have thrown them off the narrow deck, and a Keystone is only set down on one.
            transform.SetCoordinates(player, new EntityCoordinates(grid, new Vector2(5.5f, 0.5f)));

            var stone = em.SpawnAttachedTo("WGCathedralKeystone", em.GetComponent<TransformComponent>(player).Coordinates);
            var use = new UseInHandEvent(player);
            em.EventBus.RaiseLocalEvent(stone, use);
        });
        await pair.RunTicksSync(ticks);
        await server.WaitAssertion(() =>
        {
            var lantern = em.AllEntities<WGCathedralLanternComponent>().Select(l => l.Owner).SingleOrDefault();
            Assert.That(lantern, Is.Not.EqualTo(EntityUid.Invalid), "The Keystone should have become a Lantern.");
            var anchor = em.GetComponent<WGLatticeAnchorComponent>(lantern);
            Assert.That(anchor.Active && !anchor.Primary, Is.True);
            Assert.That(em.HasComponent<WGLatticeHavenComponent>(lantern), Is.True);
        });

        await server.WaitPost(() =>
            server.CfgMan.SetCVar(WGLatticeEndgameCVars.Tacet, WGLatticeEndgameCVars.Tacet.DefaultValue));
        await pair.CleanReturnAsync();
    }
}
