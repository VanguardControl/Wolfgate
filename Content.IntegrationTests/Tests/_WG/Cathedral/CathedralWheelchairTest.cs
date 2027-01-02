#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Beds;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Cathedral.Strange;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Body.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Traits.Assorted;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>Whoever can't walk has a wheelchair wherever the Shard puts them: down a well and up again, in a cell, and under its drain.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralWheelchairSystem))]
public sealed class CathedralWheelchairTest
{
    /// <summary>Tiles from which somebody can get into it by themselves.</summary>
    private const float Reach = 1.5f;

    [Test]
    public async Task ItIsWithThem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 5);
        var em = watch.Ent;
        var buckle = em.System<SharedBuckleSystem>();
        var cells = em.System<WGCathedralCellSystem>();
        var chairs = em.System<WGCathedralWheelchairSystem>();
        var transform = em.System<SharedTransformSystem>();
        var wells = em.System<WGWellSystem>();
        var spot = Vector2.Zero;
        await server.WaitPost(() => spot = CathedralLawsTest.Quiet(watch));
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + spot);
        EntityUid chair = default, well = default, drain = default;
        WGWellComponent shaft = default!;
        WGCell cell = default!;
        await server.WaitAssertion(() =>
        {
            var at = new EntityCoordinates(watch.Ground, watch.Centre + spot);
            em.System<SharedGodmodeSystem>().EnableGodmode(viewer);
            em.EnsureComponent<LegsParalyzedComponent>(viewer);
            chair = em.SpawnAttachedTo("VehicleWheelchair", at);
            well = em.SpawnAttachedTo("WGCathedralWell", at.Offset(new Vector2(0f, -1f)));
            shaft = em.GetComponent<WGWellComponent>(well);
            foreach (var (uid, _) in em.AllEntities<WGCellDrainComponent>())
            {
                if (cells.Of(uid) is { } with)
                    (drain, cell) = (uid, with);
            }

            Assert.That(drain.IsValid(), Is.True, "Test setup: no cell has a drain.");
        });

        await GetIn("by the well");
        await server.WaitAssertion(() =>
        {
            Assert.That(wells.ClimbIn((well, shaft), viewer), Is.True, "Test setup: they don't get into the well.");
            Assert.That(shaft.Down.Contains(chair), Is.True, "It is left behind at the well.");
            var moves = new ContainerRelayMovementEntityEvent(viewer);
            em.EventBus.RaiseLocalEvent(well, ref moves);
            Assert.That(shaft.Down.ContainedEntities, Is.Empty, "It stays down the well.");
        });

        await GetIn("out of the well");
        await server.WaitAssertion(() =>
        {
            Assert.That(wells.ClimbIn((well, shaft), viewer), Is.True, "Test setup: they don't get into the well again.");
            Assert.That(wells.Haul(viewer, well), Is.True);
            Assert.That(shaft.Down.ContainedEntities, Is.Empty, "It stays down the well when somebody else has them up.");
        });

        await GetIn("where they were hauled up");
        await server.WaitAssertion(() =>
        {
            cells.Imprison(viewer, cell, true);
            Assert.That(cells.Of(viewer), Is.EqualTo(cell));
            Assert.That(cells.Of(chair), Is.EqualTo(cell), "They lie in a cell without it.");
        });

        await GetIn("in the cell");
        await server.WaitAssertion(() =>
        {
            transform.SetCoordinates(chair, em.GetComponent<TransformComponent>(drain).Coordinates);
            var way = CathedralCellTest.Verb(em, drain, viewer, "wg-cathedral-cell-verb-drain");
            Assert.That(way, Is.Not.Null, "Test setup: there is no way down the drain.");
            way!.Act!();
        });
        Assert.That(await watch.Until(() => em.GetComponent<TransformComponent>(viewer).MapUid != watch.Ground, 16), Is.True, "They don't get out by the drain.");
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<BuckleComponent>(viewer).BuckledTo, Is.EqualTo(chair), "They lie in the crypts without it.");

            // Once it is gone they are given another.
            em.DeleteEntity(chair);
            cells.Imprison(viewer, cell, true);
            Assert.That(chairs.Of(viewer), Is.Not.Null, "They lie in a cell with none.");
            chair = chairs.Of(viewer)!.Value;
            Assert.That(IsDown(), Is.True, "They aren't down, lying on the floor.");
        });

        await GetIn("in the cell again");
        await server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(IsDown(), Is.False, "They are down, sitting in it.");

            // Nobody who walks is given one.
            em.DeleteEntity(chair);
            em.RemoveComponent<LegsParalyzedComponent>(viewer);
            cells.Imprison(viewer, cell, true);
            Assert.That(InTheCell(), Is.False, "There is one in the cell of somebody who can walk.");

            // Whoever has no legs is, but in the cells they are mended.
            foreach (var leg in em.GetComponent<BodyComponent>(viewer).LegEntities.ToArray())
            {
                em.DeleteEntity(leg);
            }

            Assert.That(chairs.Needs(viewer), Is.True, "They have no legs and need none.");
            chair = em.SpawnAttachedTo("VehicleWheelchair", em.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(em.System<SharedContainerSystem>().Insert(chair, shaft.Down, force: true), Is.True);
            chairs.Put(viewer, cell.Inside, chair);
            Assert.That(shaft.Down.Contains(chair), Is.True, "It is taken from whoever has it.");
            Assert.That(InTheCell(), Is.True, "They aren't given another.");
            em.DeleteEntity(chairs.Of(viewer));

            cells.Imprison(viewer, cell, true);
            Assert.That(chairs.Needs(viewer), Is.False, "They lie in the cell without legs.");
            Assert.That(InTheCell(), Is.False, "There is one in the cell of somebody who can walk again.");
        }));
        await pair.CleanReturnAsync();
        return;

        // Whether they count as down once they are too badly hurt to stand.
        bool IsDown()
        {
            em.EnsureComponent<WolfmedDownedComponent>(viewer);
            var down = cells.IsDown(viewer);
            em.RemoveComponent<WolfmedDownedComponent>(viewer);
            return down;
        }

        bool InTheCell() => em.AllEntities<VehicleComponent>().Any(one => cells.Of(one) == cell);

        async Task GetIn(string where)
        {
            await PlanetFixture.RunWorldSeconds(pair, 1f);
            await server.WaitAssertion(() =>
            {
                Assert.That((watch.At(chair) - watch.At(viewer)).Length(), Is.LessThan(Reach), $"It is out of their reach {where}.");
                Assert.That(buckle.TryBuckle(viewer, viewer, chair), Is.True, $"They can't get into it {where}.");
            });
        }
    }
}
