#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The bell's chain: whose it is, what it does when somebody else pulls it, and where it goes when the bell falls.</summary>
[TestFixture]
[TestOf(typeof(WGBellRopeSystem))]
public sealed class CathedralRopeTest
{
    private const WGCathedralChapelKind Belfry = WGCathedralChapelKind.Belfry;

    /// <summary>With the ringer on the floor a visitor takes hold and rings once in a breath: everyone stands for four seconds, and is late by that ever after.</summary>
    [Test]
    public async Task RungByHand()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var chapels = watch.Ent.System<WGCathedralChapelSystem>();
        var stroke = watch.Ent.System<WGCathedralStrokeSystem>();
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + new Vector2(0.5f, -60f));
        Entity<WGBellRopeComponent> Rope() => watch.Ent.AllEntities<WGBellRopeComponent>().Single(rope => rope.Comp.End);
        void Use() => watch.Ent.EventBus.RaiseLocalEvent(Rope(), new InteractHandEvent(viewer, Rope()));

        EntityUid ringer = default;
        // Early in a breath: the next ringer is there no sooner than at the end of the one after it.
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 4 and < 40, (int) WGCathedralBreath.Length), Is.True);
        await server.WaitAssertion(() =>
        {
            Assert.That(chapels.TryGet(Belfry, out _, out var belfry));
            ringer = belfry!.Posts[0].Keeper!.Value;
            watch.Transform.SetCoordinates(viewer, watch.Ent.GetComponent<TransformComponent>(Rope()).Coordinates);
            Use();
            Assert.That(Rope().Comp.Held, Is.Null, "Somebody took it out of the ringer's hands.");

            // Something put into their hand, and they sit down for a minute.
            var gift = watch.Ent.Spawn("FoodBreadPlain", watch.Transform.GetMapCoordinates(ringer));
            var offer = new MobOfferEvent(ringer, viewer, gift);
            watch.Ent.EventBus.RaiseEvent(EventSource.Local, ref offer);
            Assert.That(belfry.Posts[0].Keeper, Is.Null, "The ringer goes on ringing.");
        });

        // The law it keeps holds until the next stroke.
        var due = await watch.Until(() => !chapels.Kept(Belfry) && WGCathedralBreath.At(watch.Now) is > 4 and < 40, 2 * (int) WGCathedralBreath.Length);
        Assert.That(due, Is.True);
        await server.WaitAssertion(() =>
        {
            watch.Transform.SetCoordinates(viewer, watch.Ent.GetComponent<TransformComponent>(Rope()).Coordinates);
            Use();
            Assert.That(Rope().Comp.Held, Is.EqualTo(viewer));
            Assert.That(stroke.Held, Is.False, "It rings by being held.");
            Use();
            Assert.That(stroke.Held, Is.True, "It was pulled, and nobody stands still.");
            Assert.That(watch.Table.Stopped, Is.Not.Null, "The timetable goes on.");
            Assert.That(watch.Ent.AllEntities<WGCathedralLayerComponent>().All(layer => layer.Comp.Held(watch.Now)), Is.True, "Nobody's own client knows.");
        });
        var over = await watch.Until(() => !stroke.Held && watch.Table.Stopped == null, 8);
        Assert.That(over, Is.True, "They stand there for good.");
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Table.Late, Is.EqualTo(WGCathedralBreath.Lasts).Within(1.5), "They aren't late.");
            Use();
            Assert.That(stroke.Held, Is.False, "It was rung twice in one breath.");
            watch.Transform.SetCoordinates(viewer, watch.Ent.GetComponent<TransformComponent>(Rope()).Coordinates.Offset(new Vector2(4f, 0f)));
        });
        Assert.That(await watch.Until(() => Rope().Comp.Held == null, 3), Is.True, "They have hold of it from across the room.");

        // The bell falls, and is mended.
        await server.WaitAssertion(() =>
        {
            Assert.That(chapels.TryGet(Belfry, out var ground, out var belfry));
            var chapel = watch.Ent.GetComponent<WGCathedralChapelsComponent>(ground);
            belfry!.State = WGChapelState.Broken;
            var broken = new WGCathedralChapelEvent(ground, belfry, WGChapelState.Stands, null);
            watch.Ent.EventBus.RaiseEvent(EventSource.Local, ref broken);
            chapels.Work(ground, chapel, WGCathedralChapelSystem.Mending + 1f);
            Assert.That(belfry.State, Is.EqualTo(WGChapelState.Stands));
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Ent.AllEntities<WGBellRopeComponent>().Count(), Is.EqualTo(2), "The masons hung as many as went.");
            Assert.That(CathedralTestGround.Misplaced(pair), Is.Empty);
            Assert.That(Rope().Comp.Pulled, Is.EqualTo(-1), "It is the old one.");
        });
        await pair.CleanReturnAsync();
    }
}
