#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Lattice;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Movement.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The open graves: lying in one, the one that is kept for you, and who finds somebody there.</summary>
[TestFixture]
[TestOf(typeof(WGOpenGraveSystem))]
public sealed class CathedralGraveTest
{
    private static readonly Vector2 Middle = new(0.5f, 0.5f);

    /// <summary>Somebody gets into an open grave by hand and out by walking. After a breath there is a blanket over them, and they have paid for it.</summary>
    [Test]
    public async Task SomebodyLiesDown()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var ent = server.EntMan;
        var loc = server.ResolveDependency<ILocalizationManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var graves = ent.System<WGOpenGraveSystem>();
        var news = ent.System<WGCathedralNewsSystem>();
        var examine = ent.System<ExamineSystemShared>();
        var transform = ent.System<SharedTransformSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var land = ent.GetComponent<WGCathedralLandComponent>(ground);
        var open = land.Plan!.Cells.Where(one => one.Value == WGCathedralCell.OpenGrave).Select(one => one.Key).OrderBy(tile => tile.LengthSquared).ToList();
        Assert.That(open, Has.Count.GreaterThan(1), "There are too few open graves.");
        var viewer = await PlanetFixture.AttachViewer(pair, ground, land.Origin + open[0] + Middle - Vector2.UnitY);
        await PlanetFixture.RunWorldSeconds(pair, 3f);

        // One of them is kept for whoever has a place here, with the name of it. This is about another.
        var (kept, spot) = (Vector2.Zero, Vector2.Zero);
        await server.WaitAssertion(() =>
        {
            Assert.That(graves.TryGetKept(viewer, out var at), Is.True, "No grave is kept for them.");
            kept = at!.Value;
            spot = open.Select(tile => land.Origin + tile + Middle).First(one => one != kept);
            Assert.That(ent.GetComponent<WGShutEyesComponent>(viewer).Place, Is.EqualTo(kept));
            var place = ent.GetComponent<WGPlaceKeptComponent>(viewer);
            Set(place, nameof(WGPlaceKeptComponent.Name), "Marsh");
            Set(place, nameof(WGPlaceKeptComponent.Whole), "Ada Marsh");
            transform.SetCoordinates(viewer, new EntityCoordinates(ground, spot - Vector2.UnitY));
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);

        Entity<WGOpenGraveComponent>? At(Vector2 at) => ent.AllEntities<WGOpenGraveComponent>().Cast<Entity<WGOpenGraveComponent>?>()
            .FirstOrDefault(one => ent.GetComponent<TransformComponent>(one!.Value).MapUid == ground && (transform.GetWorldPosition(one.Value) - at).Length() < 0.1f);

        Entity<WGOpenGraveComponent> grave = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(At(spot), Is.Not.Null, "Nothing is in an open grave to lie down in.");
            grave = At(spot)!.Value;
            Assert.That(Text(viewer), Does.Contain(loc.GetString("wg-cathedral-stone-blank")));
            ent.System<SharedInteractionSystem>().InteractHand(viewer, grave);
        });
        await PlanetFixture.RunWorldSeconds(pair, 2.5f);

        var paid = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(grave.Comp!.Body.ContainedEntity, Is.EqualTo(viewer), "They can't get in.");
            Assert.That(news.IsHidden(viewer), Is.True, "They can be seen from the road.");
            var other = ent.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, spot + Vector2.UnitY));
            Assert.That(Text(other), Does.Contain(loc.GetString("wg-cathedral-grave-holds")));
            Assert.That(Text(viewer), Does.Not.Contain(loc.GetString("wg-cathedral-grave-holds")), "They are told that they are in it.");
            Assert.That(graves.LieDown(grave, other), Is.False, "Two of them lie in one grave.");
            var tool = ent.SpawnAttachedTo("Crowbar", new EntityCoordinates(ground, spot));
            Assert.That(ent.System<Robust.Shared.Containers.SharedContainerSystem>().CanInsert(tool, grave.Comp.Body), Is.False);
            ent.DeleteEntity(tool);

            // Nearly a whole breath later.
            paid = ent.GetComponentOrNull<WGDriftComponent>(viewer)?.Mind ?? 0f;
            Set(ent.GetComponent<WGLiesInGraveComponent>(viewer), nameof(WGLiesInGraveComponent.Since), timing.CurTime - TimeSpan.FromSeconds(WGCathedralBreath.Length - 1.5));
        });
        await PlanetFixture.RunWorldSeconds(pair, 4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<WGLiesInGraveComponent>(viewer).Breaths, Is.EqualTo(1));
            Assert.That(ent.GetComponent<WGDriftComponent>(viewer).Mind - paid, Is.InRange(9f, 12f));
            Assert.That(ent.GetComponent<DamageableComponent>(viewer).TotalDamage.Float(), Is.Zero, "There is no air in there.");
            var moves = new ContainerRelayMovementEntityEvent(viewer);
            ent.EventBus.RaiseLocalEvent(grave, ref moves);
            Assert.That(grave.Comp!.Body.ContainedEntity, Is.Null, "They can't get out.");
            Assert.That(ent.HasComponent<WGLiesInGraveComponent>(viewer), Is.False);
            Assert.That(ent.AllEntities<MetaDataComponent>().Any(one => one.Comp.EntityPrototype is { } proto && proto.ID == grave.Comp.Blanket && (transform.GetWorldPosition(one) - transform.GetWorldPosition(grave)).Length() < 0.6f), Is.True,
                "There is no blanket.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(news.IsHidden(viewer), Is.False);
            transform.SetCoordinates(viewer, new EntityCoordinates(ground, kept - Vector2.UnitY));
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);

        // The light of the others shows who is in them, once the world stands open. It doesn't reach into that one.
        for (var second = 0; second < 75 && !await Now(() => graves.Lit); second++)
        {
            await PlanetFixture.RunWorldSeconds(pair, 1f);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(graves.Lit, Is.True, "It never gets light in there.");
            Assert.That(At(kept), Is.Not.Null);
            var own = At(kept)!.Value;
            var other = ent.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, kept + Vector2.UnitY));
            Assert.That(examine.GetExamineText(own, viewer).ToString(), Does.Contain(loc.GetString("wg-cathedral-grave-yours", ("name", "Ada Marsh"))));
            Assert.That(examine.GetExamineText(own, other).ToString(), Does.Contain(loc.GetString("wg-cathedral-stone-old", ("name", "Ada Marsh"))));
            Assert.That(graves.LieDown(own, viewer), Is.True);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<WGCathedralVisitorComponent>(viewer).Hides, Is.Zero, "The light shows them in their own.");
            Assert.That(graves.GetOut(viewer), Is.True);
            var pits = ent.SpawnAttachedTo("WGCathedralOpenGrave", new EntityCoordinates(ground, kept + new Vector2(0f, -3f)));
            Assert.That(graves.LieDown((pits, ent.GetComponent<WGOpenGraveComponent>(pits)), viewer), Is.True);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<WGCathedralVisitorComponent>(viewer).Hides, Is.EqualTo(3f), "The light doesn't show them.");
            graves.GetOut(viewer);

            // In the nave it is their seat that they are shown the way to.
            transform.SetCoordinates(viewer, new EntityCoordinates(ground, ent.GetComponent<WGCathedralLayerComponent>(ground).Centre + new Vector2(0.5f, -20.5f)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.System<WGCathedralPewSystem>().TryGetKeptSeat(viewer, out var seat), Is.True, "No seat is kept for them.");
            Assert.That(ent.GetComponent<WGShutEyesComponent>(viewer).Place, Is.EqualTo(seat));
        });
        await pair.CleanReturnAsync();
        return;

        string Text(EntityUid who) => examine.GetExamineText(grave, who).ToString();

        async Task<bool> Now(Func<bool> so)
        {
            var is_ = false;
            await server.WaitPost(() => is_ = so());
            return is_;
        }
    }

    /// <summary>Whoever is after somebody and saw them get in pulls them out. If nobody saw it they are gone, and nobody knows where to, but for a hound.</summary>
    [Test]
    public async Task WhoFindsThem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var ent = watch.Ent;
        var graves = ent.System<WGOpenGraveSystem>();
        var senses = ent.System<MobSensesSystem>();
        var (viewer, men, squad) = await watch.MeetSquad();
        EntityUid grave = default;
        await server.WaitAssertion(() =>
        {
            // One of them has begun to wonder, and looks on as they get in.
            grave = ent.SpawnAttachedTo("WGCathedralOpenGrave", new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer)));
            Raise(35f);
            Assert.That(graves.LieDown((grave, ent.GetComponent<WGOpenGraveComponent>(grave)), viewer), Is.True);
        });
        Assert.That(await watch.Until(() => Visitor().Hides != null, 3), Is.True, "It makes no difference that they lie in a grave.");
        await server.WaitAssertion(() =>
        {
            Assert.That(Visitor().Found, Is.True, "They looked on and don't know.");
            Assert.That(watch.News.IsHidden(viewer), Is.False);
            Raise(WGSuspicion.Most);
        });
        Assert.That(await watch.Until(() =>
        {
            // They have been hurt by then, and no worse is to come of it.
            ent.System<DamageableSystem>().SetAllDamage(viewer, ent.GetComponent<DamageableComponent>(viewer), 0);
            return !ent.HasComponent<WGLiesInGraveComponent>(viewer);
        }, 40), Is.True, () => $"Nobody pulls them out. {string.Join("; ", men.Where(ent.EntityExists).Select(man => watch.Doing(man, viewer)))}");

        // Out of everybody's sight nobody knows it.
        var last = Vector2.Zero;
        await server.WaitAssertion(() =>
        {
            ent.DeleteEntity(grave);
            last = watch.At(viewer);
            watch.Put(viewer, last + Vector2.Normalize(last) * -30f);
            grave = ent.SpawnAttachedTo("WGCathedralOpenGrave", new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer)));
            Raise(WGSuspicion.Most);
            Assert.That(graves.LieDown((grave, ent.GetComponent<WGOpenGraveComponent>(grave)), viewer), Is.True);
        });
        Assert.That(await watch.Until(() => watch.News.IsHidden(viewer), 3), Is.True, "They are found where nobody saw them go.");
        await server.WaitAssertion(() =>
        {
            var hound = ent.SpawnAttachedTo("MobHuman", new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer) + Vector2.UnitX));
            ent.AddComponent<WGWatcherComponent>(hound);
            Assert.That(Senses(hound), Is.False);
            ent.AddComponent<WGHoundComponent>(hound);
            Assert.That(Senses(hound), Is.True, "A hound doesn't smell them.");
            ent.DeleteEntity(hound);
        });
        await PlanetFixture.RunWorldSeconds(pair, 6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.HasComponent<WGLiesInGraveComponent>(viewer), Is.True);
            foreach (var man in men.Where(ent.EntityExists))
            {
                if (senses.GetKnown(man, viewer) is not { } known)
                    continue;

                var thinks = ent.System<SharedTransformSystem>().ToMapCoordinates(known.Position).Position - watch.Centre;
                Assert.That((thinks - watch.At(viewer)).Length(), Is.GreaterThan(10f), $"{ent.ToPrettyString(man)} knows where they went.");
            }
        });
        await pair.CleanReturnAsync();
        return;

        WGCathedralVisitorComponent Visitor() => ent.GetComponent<WGCathedralVisitorComponent>(viewer);

        void Raise(float by)
        {
            foreach (var man in men.Where(ent.EntityExists))
            {
                watch.News.Raise(man, (viewer, Visitor()), by);
            }
        }

        bool Senses(EntityUid who)
        {
            var ev = new MobSenseHostilesEvent(new List<EntityUid> { viewer }, new List<MobKnownHostile>(), new HashSet<EntityUid>());
            ent.EventBus.RaiseLocalEvent(who, ref ev);
            return ev.Hostiles.Contains(viewer);
        }
    }

    private static void Set(object on, string field, object? value) => on.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.SetValue(on, value);
}
