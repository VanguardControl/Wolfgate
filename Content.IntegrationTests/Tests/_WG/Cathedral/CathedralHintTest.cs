#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Lattice;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What a visitor is told over their own head: each line once, one at a time, and none for the Choir.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralHintSystem))]
public sealed class CathedralHintTest
{
    [Test]
    public async Task EachLineOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var ent = watch.Ent;
        var hints = ent.System<WGCathedralHintSystem>();

        // Somebody who will be on the road at the next bell, and is too far off for now to have a body yet.
        IEnumerable<WGTimetablePlace> Walking()
        {
            var bell = watch.Now + TimeSpan.FromSeconds(WGCathedralBreath.Stroke - WGCathedralBreath.At(watch.Now));
            return Enumerable.Range(0, watch.Table.Table!.Beadles).Select(line => (Now: watch.Table.Table.Lines[line].Where(watch.Now), Then: watch.Table.Table.Lines[line].Where(bell)))
                .Where(one => one.Then.Doing == WGDoing.Walk && one.Then.At.Length() > 75f && (one.Now.At - one.Then.At).Length() > 32f)
                .Select(one => one.Then);
        }

        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 3 and < 40 && Walking().Any(), (int) WGTimetableLine.Turn), Is.True, "Nobody walks at the bell.");
        var beside = Vector2.Zero;
        await server.WaitPost(() =>
        {
            var place = Walking().First();
            beside = place.At + new Vector2(-place.Facing.Y, place.Facing.X) * 4f;
        });
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + beside);
        await server.WaitAssertion(() =>
        {
            var loc = server.ResolveDependency<ILocalizationManager>();
            Assert.That(Enum.GetNames<WGCathedralHint>().Where(name => !loc.HasString($"wg-cathedral-hint-{name.ToLowerInvariant()}")), Is.Empty);

            // Whoever comes by may take notice of them, which is another line's business, and so is what they were told as they came.
            hints.Forget();
            hints.Learn(viewer, WGCathedralHint.Heard);
            hints.Learn(viewer, WGCathedralHint.Eyes);
            Assert.That(hints.Tell(viewer, WGCathedralHint.Ran), Is.True);
            Assert.That(hints.Knows(viewer, WGCathedralHint.Ran), Is.True);
            Assert.That(hints.Tell(viewer, WGCathedralHint.Armed), Is.False, "They are told two things at once.");
            Assert.That(hints.Knows(viewer, WGCathedralHint.Armed), Is.False, "What comes too soon is never said again.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 4.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(hints.Tell(viewer, WGCathedralHint.Ran), Is.False, "They are told twice.");
            ent.EnsureComponent<WGChoirMemberComponent>(viewer);
            Assert.That(hints.Tell(viewer, WGCathedralHint.Armed), Is.False, "The Choir know it already.");
            ent.RemoveComponent<WGChoirMemberComponent>(viewer);
            // Whoever stops to look at them hasn't stopped for the bell.
            watch.News.Vouch(viewer, viewer, watch.Now + TimeSpan.FromMinutes(5));
            foreach (var one in ent.System<EntityLookupSystem>().GetEntitiesInRange<OccluderComponent>(ent.GetComponent<TransformComponent>(viewer).Coordinates, 9f))
            {
                ent.DeleteEntity(one);
            }
        });

        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) > WGCathedralBreath.Stroke + 2.5, 75), Is.True);
        await server.WaitAssertion(() =>
        {
            var transform = ent.System<SharedTransformSystem>();
            var walkers = ent.AllEntities<WGTimetableWalkerComponent>().Select(one => (Who: ent.ToPrettyString(one.Owner), On: ent.System<WGTimetableSystem>().IsOnTheWay(one.Owner),
                Far: (transform.GetWorldPosition(one.Owner) - transform.GetWorldPosition(viewer)).Length())).OrderBy(one => one.Far);
            Assert.That(hints.Knows(viewer, WGCathedralHint.Stroke), Is.True, $"Everybody stops, and they aren't told. Nearest: {string.Join("; ", walkers.Take(4))}.");
            Assert.That(hints.Knows(viewer, WGCathedralHint.Moved), Is.False);
            ent.SpawnAttachedTo("WGMobPilgrim", ent.GetComponent<TransformComponent>(viewer).Coordinates.Offset(new Vector2(-3f, 0f)));
        });

        // At the next one they walk.
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) < 5, 10), Is.True);
        Assert.That(await watch.Until(() => WGCathedralBreath.Held(WGCathedralBreath.At(watch.Now)), 75), Is.True);
        for (var tick = 0; tick < 60; tick++)
        {
            await server.WaitPost(() =>
            {
                var way = new Vector2(tick % 30 < 15 ? 1.5f : -1.5f, 0f);
                CathedralTestGround.Hold(ent, viewer, way, walks: true);
                ent.System<SharedPhysicsSystem>().SetLinearVelocity(viewer, way);
            });
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(hints.Knows(viewer, WGCathedralHint.Moved), Is.True, $"Nobody minds that they walk: {ent.GetComponentOrNull<WGCathedralVisitorComponent>(viewer)?.Conduct}.");
            hints.Forget();
            Assert.That(hints.Knows(viewer, WGCathedralHint.Moved), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
