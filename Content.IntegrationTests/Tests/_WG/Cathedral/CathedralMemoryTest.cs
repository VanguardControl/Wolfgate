#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Memory;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server.Chat.Systems;
using Content.Server.Database;
using Content.Shared._WG.Cathedral.Faces;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What the Shard has of the last round as it begins the next, and whose faces hang on its walls.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralMemorySystem))]
[TestOf(typeof(WGCathedralFacesSystem))]
public sealed class CathedralMemoryTest
{
    private const WGCathedralChapelKind Belfry = WGCathedralChapelKind.Belfry, Cells = WGCathedralChapelKind.Cells;

    /// <summary>What was broken is being mended, what was turned has its candle, and the church is fuller than it was.</summary>
    [Test]
    public async Task ItRemembers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var memories = entMan.System<WGCathedralMemorySystem>();
        var chapels = entMan.System<WGCathedralChapelSystem>();
        var pews = entMan.System<WGCathedralPewSystem>();
        var last = new WGCathedralMemory { Pews = 110, Precentor = "Ada Marsh" };
        last.Broken.Add(Belfry);
        last.Turned.Add(Cells);
        await CathedralTestGround.NewRound(pair);
        await server.WaitPost(() => memories.Remember(last));

        var (_, uid) = await CathedralWorldTest.Build(pair, 3, begun: true);
        await server.WaitAssertion(() =>
        {
            var ground = (uid, entMan.GetComponent<WGCathedralLandComponent>(uid));
            var here = entMan.GetComponent<WGCathedralChapelsComponent>(uid);
            var belfry = here.Chapels.First(chapel => chapel.Kind == Belfry);
            var cells = here.Chapels.First(chapel => chapel.Kind == Cells);
            Assert.Multiple(() =>
            {
                Assert.That(belfry.State, Is.EqualTo(WGChapelState.Broken));
                Assert.That(belfry.Mended, Is.EqualTo(0.5f).Within(0.01f));
                Assert.That(belfry.Scaffolding, Has.Count.EqualTo(belfry.Parts.Sum(part => part.Pieces.Count)));
                Assert.That(belfry.Hung!.Uid, Is.Null, "The bell hangs over the scaffolding.");
                Assert.That(cells.State, Is.EqualTo(WGChapelState.Stands));
                Assert.That(cells.Scaffolding, Is.Empty);
                Assert.That(Count(entMan, uid, "WGCathedralReminder"), Is.EqualTo(1), "There is no candle where a chapel was turned.");
                var transform = entMan.System<SharedTransformSystem>();
                var altar = transform.GetWorldPosition(WGCathedralChapelSystem.Places(ground.Item2, Cells, WGCathedralPostKind.Altar).First().Entity!.Value);
                Assert.That(entMan.AllEntities<WGInHidingComponent>().Count(one => one.Comp.Hums && (transform.GetWorldPosition(one) - altar).Length() < 4f), Is.EqualTo(1), "Nobody there hums out of tune.");
            });

            Assert.That(pews.TryGet(out var nave), Is.True);
            Assert.That(nave!.Value.Comp.Count, Is.EqualTo(last.Seats));
            Assert.That(pews.PrecentorName(nave.Value), Is.EqualTo("Ada Marsh"));

            // What there is to write down now is what was read, but for the seats.
            var now = memories.Now()!;
            Assert.That(now.Broken, Is.EqualTo(last.Broken));
            Assert.That(now.Precentor, Is.EqualTo("Ada Marsh"));

            // Half the work was done, so the other half is enough.
            chapels.Work(ground, here, WGCathedralChapelSystem.Mending * 0.4f);
            Assert.That(belfry.State, Is.EqualTo(WGChapelState.Broken));
            chapels.Work(ground, here, WGCathedralChapelSystem.Mending * 0.11f);
            Assert.That(belfry.State, Is.EqualTo(WGChapelState.Stands));
            Assert.That(belfry.Scaffolding, Is.Empty);
            memories.Remember(null);
        });

        // Written down and read again, by a later round and not by the same one.
        var db = server.ResolveDependency<IServerDbManager>();
        const int round = 91000;
        await db.SaveCathedralMarksAsync(round, last.Write());
        await db.SaveCathedralMarksAsync(round, last.Write());
        var week = DateTime.UtcNow - WGCathedralMemory.Lasts;
        Assert.That(await db.GetCathedralMarksAsync(round + 1, week), Is.EqualTo(last.Write()));
        Assert.That(await db.GetCathedralMarksAsync(round, week), Is.Not.EqualTo(last.Write()));
        Assert.That(await db.GetCathedralMarksAsync(round + 1, DateTime.UtcNow.AddHours(1)), Is.Empty, "What is too old is remembered.");
        await db.ClearCathedralMarksAsync();
        Assert.That(await db.GetCathedralMarksAsync(round + 1, week), Is.Empty);
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever hurt it enough has their portrait hung, and is no stranger near one until the last of them is gone.</summary>
    [Test]
    public async Task ItKnowsAFace()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var faces = entMan.System<WGCathedralFacesSystem>();
        var transform = entMan.System<SharedTransformSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var centre = entMan.GetComponent<WGCathedralLayerComponent>(ground).Centre;
        var viewer = await PlanetFixture.AttachViewer(pair, ground, centre + new Vector2(0.5f, -54f));

        List<Entity<WGPortraitComponent>> Hung()
        {
            var hung = new List<Entity<WGPortraitComponent>>();
            var query = entMan.EntityQueryEnumerator<WGPortraitComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var portrait, out var xform))
            {
                if (portrait.Hangs && xform.MapUid == ground && !entMan.IsQueuedForDeletion(uid))
                    hung.Add((uid, portrait));
            }

            return hung;
        }

        await server.WaitAssertion(() =>
        {
            // Another test may have been here before.
            faces.Forget();

            // One dead pilgrim is not enough, and what nobody did is nobody's.
            faces.Count(viewer, WGFaceTally.Pilgrim);
            faces.Count(null, WGFaceTally.Keystone);
            faces.Settle();
            Assert.That(Hung(), Is.Empty);
            Assert.That(faces.Least(viewer, transform.GetWorldPosition(viewer)), Is.Zero);

            faces.Count(viewer, WGFaceTally.Chapel);
            Assert.That(faces.Worst(), Is.EqualTo(new[] { entMan.GetComponent<MetaDataComponent>(viewer).EntityName }));
            faces.Settle();
        });
        await pair.RunTicksSync(5);

        EntityUid loose = default;
        await server.WaitAssertion(() =>
        {
            // Two chapels with two each, and one in the porch.
            var hung = Hung();
            Assert.That(hung, Has.Count.EqualTo(5));
            foreach (var one in hung)
            {
                var tile = transform.GetGridOrMapTilePosition(one);
                Assert.That(hung.Count(other => transform.GetGridOrMapTilePosition(other) == tile), Is.EqualTo(1), $"Two hang at {tile}.");
                Assert.That(entMan.System<SharedMapSystem>().GetAnchoredEntities((ground, entMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(ground)), tile)
                    .Any(wall => entMan.System<Content.Shared.Tag.TagSystem>().HasTag(wall, "Wall")), Is.True, $"The one at {tile - (Vector2i) centre} hangs on nothing.");
            }

            Assert.That(faces.Least(viewer, transform.GetWorldPosition(viewer)), Is.EqualTo(WGSuspicion.Face), "Nobody knows them by the porch.");
            Assert.That(faces.Least(viewer, centre + new Vector2(0f, 4000f)), Is.Zero);

            // It says who it is once somebody has heard that.
            var nearest = hung.MinBy(one => (transform.GetWorldPosition(one) - transform.GetWorldPosition(viewer)).Length());
            var name = entMan.GetComponent<MetaDataComponent>(viewer).EntityName;
            string Plate() => entMan.System<ExamineSystemShared>().GetExamineText(nearest, viewer).ToString();
            Assert.That(Plate(), Does.Not.Contain(name));
            Assert.That(faces.Called(viewer), Is.Null);

            entMan.SpawnAttachedTo("WGMobPilgrim", entMan.GetComponent<TransformComponent>(viewer).Coordinates.Offset(new Vector2(3f, 0f)));
            entMan.System<ChatSystem>().TrySendInGameICMessage(viewer, "It's only me.", InGameICChatType.Speak, false, ignoreActionBlocker: true);
            Assert.That(Plate(), Does.Contain(name));
            Assert.That(faces.Called(viewer), Is.EqualTo(name));

            // If they are ever locked up they get the cell at the end.
            Assert.That(entMan.System<WGCathedralCellSystem>().Vacant(viewer)?.Last, Is.True);

            // Taken down it is something to carry, and goes up on another wall.
            var taken = new WGTakePortraitDoAfterEvent();
            taken.DoAfter = new Content.Shared.DoAfter.DoAfter(0, new Content.Shared.DoAfter.DoAfterArgs(entMan, viewer, 0, taken, nearest, nearest), TimeSpan.Zero);
            entMan.EventBus.RaiseLocalEvent(nearest, taken);
            loose = entMan.System<SharedHandsSystem>().EnumerateHeld(viewer).Single();
            Assert.That(entMan.GetComponent<WGPortraitComponent>(loose).Face, Is.SameAs(nearest.Comp.Face));
            Assert.That(Hung(), Has.Count.EqualTo(4));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            // With the last of them it has forgotten.
            foreach (var one in Hung())
                entMan.DeleteEntity(one);
            Assert.That(faces.Worst(), Is.Empty);
            Assert.That(faces.Least(viewer, transform.GetWorldPosition(viewer)), Is.Zero, "It knows a face there is no picture of.");

            // One of the Choir is never held to anything.
            entMan.EnsureComponent<Content.Shared._WG.Lattice.WGChoirMemberComponent>(viewer);
            faces.Count(viewer, WGFaceTally.Keystone);
            faces.Settle();
            Assert.That(Hung(), Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    private static int Count(IEntityManager entMan, EntityUid ground, string proto)
    {
        var count = 0;
        var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out _, out var meta, out var xform))
        {
            if (meta.EntityPrototype?.ID == proto && xform.MapUid == ground)
                count++;
        }

        return count;
    }
}
