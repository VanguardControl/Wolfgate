#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Strangers;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Lattice;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

[TestFixture]
[TestOf(typeof(WGCartographerSystem))]
public sealed class CathedralCartographerTest
{
    /// <summary>They sit at a crossroads, take Drift for the way to a thing, and have nothing to sell once they are hurt.</summary>
    [Test]
    public async Task TheySellTheWayToThings()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var ent = server.EntMan;
        var transform = ent.System<SharedTransformSystem>();
        var hands = ent.System<SharedHandsSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 5, radius: 200);
        var land = ent.GetComponent<WGCathedralLandComponent>(ground);
        Entity<WGCartographerComponent> one = default;
        Vector2 sat = default;
        await server.WaitAssertion(() =>
        {
            var all = ent.AllEntities<WGCartographerComponent>().ToList();
            Assert.That(all, Has.Count.EqualTo(1));
            one = all[0];
            sat = transform.GetWorldPosition(one);
            Assert.That(land.Plan!.Cells[(sat - land.Origin).Floored()], Is.EqualTo(WGCathedralCell.Verge));
            Assert.That(ent.GetComponent<WGPilgrimComponent>(one).Kneeling, Is.True);
            Assert.That(ent.GetComponent<WGPilgrimComponent>(one).EyesOpen, Is.True);
        });

        var viewer = await PlanetFixture.AttachViewer(pair, ground, sat + new Vector2(1f, 0f));
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That((transform.GetWorldPosition(one) - sat).Length(), Is.LessThan(0.3f), "They get up.");
            Assert.That(ent.System<WGRelicSystem>().Lying(), Is.Not.Empty);
            var drift = ent.EnsureComponent<WGDriftComponent>(viewer);
            var had = drift.Mind;
            var first = Buy("relic");
            Assert.That(first, Is.Not.Null.And.Not.Empty.And.Not.Contains("wg-cathedral"));
            Assert.That(drift.Mind, Is.EqualTo(had + one.Comp!.Relic).Within(1f));
            Assert.That(Buy("out"), Is.Not.Null.And.Not.Empty.And.Not.EqualTo(first));
            Assert.That(drift.Mind, Is.EqualTo(100f).Within(1f), "The way out is all there is.");
            Assert.That(Buy("relic"), Is.Null, "They sell to somebody who can't hold any more.");
        });

        await server.WaitAssertion(() =>
        {
            ent.GetComponent<WGDriftComponent>(viewer).Mind = 0f;
            ent.System<DamageableSystem>().TryChangeDamage(one, new DamageSpecifier(server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt"), 5), true);
            Assert.That(one.Comp!.Blank, Is.True);
            Assert.That(Buy("relic"), Is.Null, "There is still something on it.");
        });
        await pair.CleanReturnAsync();

        string? Buy(string node)
        {
            foreach (var held in hands.EnumerateHeld(viewer).ToList())
            {
                ent.DeleteEntity(held);
            }

            var told = new WGStrangerNodeEvent(viewer, node, string.Empty);
            ent.EventBus.RaiseLocalEvent(one, ref told);
            Assert.That(told.Line, Is.Not.Empty.And.Not.Contains("wg-cathedral"), node);
            return hands.EnumerateHeld(viewer).Select(held => ent.GetComponentOrNull<PaperComponent>(held)?.Content).FirstOrDefault();
        }
    }
}
