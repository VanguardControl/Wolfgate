#nullable enable
using System.Linq;
using Content.Server._WG.Lattice;
using Content.Shared._WG.Lattice;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What the Keystone does to the Lattice: a lost anchor raised again, and the Unstringing undone before Tacet.</summary>
[TestFixture]
[TestOf(typeof(WGLatticeSystem))]
public sealed class CathedralKeystoneTest
{
    [Test]
    public async Task KeystoneRaisesAnchorAndRestrings()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var lattice = em.System<WGLatticeSystem>();
        var transform = em.System<SharedTransformSystem>();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLatticeEndgameCVars.Tacet, false);
            lattice.Setup(map.MapUid);

            var anchors = em.AllEntities<WGLatticeAnchorComponent>()
                .Where(a => a.Comp.Primary && em.GetComponent<TransformComponent>(a).MapUid == map.MapUid)
                .Select(a => a.Owner)
                .ToList();
            Assert.That(anchors, Is.Not.Empty);

            // Lose every primary anchor: the Lattice is unstrung.
            var first = anchors[0];
            var proto = em.GetComponent<MetaDataComponent>(first).EntityPrototype!.ID;
            var position = transform.GetWorldPosition(first);
            foreach (var anchor in anchors)
                em.DeleteEntity(anchor);

            var field = em.GetComponent<WGLatticeFieldComponent>(map.MapUid);
            Assert.That(field.Unstrung, Is.True, "Losing every primary anchor should unstring the Lattice.");

            // The Keystone raises one on a station grid where it stood.
            var grid = em.System<SharedMapSystem>().CreateGridEntity(map.MapId);
            transform.SetWorldPosition(grid, position);
            var core = lattice.RaiseAnchor(grid, proto, "Raised", System.Numerics.Vector2.Zero, 0f, "Raised Station", null);

            var raised = em.GetComponent<WGLatticeAnchorComponent>(core);
            Assert.That(raised.Primary && raised.Active, Is.True, "A raised anchor should hold as a primary.");
            Assert.That(em.GetComponent<MetaDataComponent>(grid).EntityName, Is.EqualTo("Raised Station"));

            Assert.That(lattice.TryRestring(map.MapUid), Is.True, "An unstrung Lattice should restring before Tacet.");
            Assert.That(field.Unstrung, Is.False);
            Assert.That(lattice.TryRestring(map.MapUid), Is.False, "A strung Lattice can't be restrung again.");

            // Once Tacet has begun, nothing undoes it.
            field.Unstrung = true;
            field.Tacet = true;
            Assert.That(lattice.TryRestring(map.MapUid), Is.False, "Tacet can't be undone.");
            field.Tacet = false;
            field.Unstrung = false;
        });

        await server.WaitPost(() =>
            server.CfgMan.SetCVar(WGLatticeEndgameCVars.Tacet, WGLatticeEndgameCVars.Tacet.DefaultValue));
        await pair.CleanReturnAsync();
    }
}
