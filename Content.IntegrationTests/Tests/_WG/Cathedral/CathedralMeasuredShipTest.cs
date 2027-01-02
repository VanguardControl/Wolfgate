using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.Strange;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>A ship that stands by herself through three bells is measured, one with somebody aboard isn't, and each has a stone.</summary>
[TestFixture]
[TestOf(typeof(WGMeasuredShipSystem))]
public sealed class CathedralMeasuredShipTest
{
    [Test]
    public async Task OnlyMeasuring()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var watch = await CathedralNewsTest.Build(pair, 3);
        var server = pair.Server;
        var ent = server.EntMan;
        var land = ent.GetComponent<WGCathedralLandComponent>(watch.Ground);
        var field = land.Origin + (Vector2) CathedralDissenterTest.Field(land.Plan!);
        var ship = await PlanetFixture.BuildLander(pair, ent.GetComponent<TransformComponent>(watch.Ground).MapID, field - new Vector2(3.5f, 4.5f));
        await server.WaitPost(() =>
        {
            ent.EnsureComponent<VesselComponent>(ship).VesselId = "Guppy";
            ent.System<MetaDataSystem>().SetEntityName(ship, "ISV [Late] Supper");
        });

        // With somebody aboard nobody comes.
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, field);
        await server.WaitPost(() => watch.Transform.SetCoordinates(viewer, new EntityCoordinates(ship, new Vector2(3.5f, 3.5f))));
        await PlanetFixture.RunWorldSeconds(pair, (float) WGCathedralBreath.Length + 2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<WGMeasuredShipComponent>(ship).Alone, Is.Zero);
            var stones = ent.GetComponent<WGShipStonesComponent>(watch.Ground).Stones;
            Assert.That(stones, Does.ContainKey(ship), "There is no stone for her.");
            Assert.That(FormattedMessage.RemoveMarkupPermissive(ent.GetComponent<MetaDataComponent>(stones[ship]).EntityDescription), Does.Contain("ISV [Late] Supper").And.Contain("no date"));
            // Out of the door and off a way.
            watch.Transform.SetCoordinates(viewer, new EntityCoordinates(watch.Ground, field + new Vector2(0f, 14f)));
        });

        var measured = ent.GetComponent<WGMeasuredShipComponent>(ship);
        Assert.That(await watch.Until(() => measured.Masons.All(one => one != null), (int) WGCathedralBreath.Length * 3 + 30), Is.True, $"Nobody comes after {measured.Alone} bells.");
        var mason = measured.Masons[0]!.Value;
        Assert.That(await watch.Until(() => measured.Measured, 200), Is.True, $"They never finish: {measured.Number} plates. {watch.Doing(mason, viewer)}");
        await server.WaitAssertion(() =>
        {
            var chalk = ent.EntityQuery<WGChalkNumberComponent, TransformComponent>().Where(one => one.Item2.ParentUid == ship).ToList();
            Assert.That(chalk, Has.Count.EqualTo(WGMeasuredShipSystem.Plates));
            Assert.That(chalk.Select(one => one.Item2.LocalPosition), Is.Unique);
            Assert.That(ent.System<WGCathedralShipLogSystem>().LeaveBehind(ship), Is.True);
            Assert.That(ent.System<WGCathedralShipLogSystem>().Lost().Select(lost => lost.Name), Does.Contain("ISV [Late] Supper"));
        });

        // If they had to do it again and one of them were hurt, the other would go home as well, and nobody would write on her by themselves.
        await server.WaitPost(() => typeof(WGMeasuredShipComponent).GetField(nameof(WGMeasuredShipComponent.Measured))!.SetValue(measured, false));
        Assert.That(await watch.Until(() => measured.Masons.All(one => one != null), (int) WGCathedralBreath.Length + 30), Is.True, "Nobody comes again.");
        var (first, second) = (measured.Masons[0]!.Value, measured.Masons[1]!.Value);
        await server.WaitPost(() => ent.System<DamageableSystem>().TryChangeDamage(first, new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 10)));
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(measured.Masons, Has.All.Null, "They go on as if nothing had happened.");
            Assert.That(measured.Measured && measured.Left.Count == 0, Is.True, "They will be back.");
            Assert.That(ent.HasComponent<WGTakenBackComponent>(second), Is.True, "The other of them stays there.");
        });
        await pair.CleanReturnAsync();
    }
}
