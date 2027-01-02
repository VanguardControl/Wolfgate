#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Numob;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>A cloak hides a visitor from the eyes of the Shard's people as it does from any NPC's. A hound goes by its nose.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralNewsSystem))]
public sealed class CathedralCloakTest
{
    [Test]
    public async Task OnlyTheHoundsKnow()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var em = watch.Ent;
        var table = server.System<WGTimetableSystem>();
        var (viewer, men, squad) = await watch.MeetSquad();
        var mine = watch.Garrison.Squads[squad];
        var wrong = new List<string>();

        // With a gun in plain view they would be hunted in four seconds.
        await server.WaitAssertion(() =>
        {
            em.System<SharedGodmodeSystem>().EnableGodmode(viewer);
            var gun = em.SpawnAttachedTo("WeaponPistolMk58", em.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(viewer, gun, checkActionBlocker: false), Is.True, "Test setup: they can't hold it.");
            Cloak(true);
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitPost(() =>
        {
            if (men.Max(Makes) is var most and > 0f)
                wrong.Add($"they make {most:0} of somebody they can't see");
            Fresh();
            watch.News.Raise(men[0], (viewer, em.GetComponent<WGCathedralVisitorComponent>(viewer)), 40f);
        });
        if (await watch.Until(() => mine.Question != null, 8))
            wrong.Add("they ask somebody they can't see who walks");

        await server.WaitPost(() =>
        {
            Cloak(false);
            Fresh();
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        var hound = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            if (men.Max(Makes) <= 0f)
                wrong.Add("without the cloak they don't see them either");
            Cloak(true);
            Fresh();
            hound = em.SpawnAttachedTo("WGMobCathedralHound", new EntityCoordinates(watch.Ground, watch.Centre + (watch.At(viewer) + watch.At(men[0])) / 2f));
        });
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitPost(() =>
        {
            if (Makes(hound) <= 0f)
                wrong.Add("a hound doesn't smell them");
            if (!em.System<MobSensesSystem>().SeesVisitor(hound, viewer, 8f, 0.5f))
                wrong.Add("a hound can't go for what it smells");
            em.DeleteEntity(hound);
            Fresh();
        });

        // Nobody who goes by has a word for them.
        EntityUid? passes = null;
        var goes = await watch.Until(() =>
        {
            passes = watch.Table.Bodies.FirstOrDefault(body => em.TryGetComponent(body, out WGTimetableWalkerComponent? walker) && walker is { Lost: false, Moving: true, Squad: < 0 });
            return passes != null;
        }, 90);
        await server.WaitAssertion(() =>
        {
            Assert.That(goes, Is.True, "Test setup: nobody goes by.");
            watch.Put(viewer, watch.At(passes!.Value) + new Vector2(1f, 0f));
            if (table.WhoPasses(viewer, 3f) != null)
                wrong.Add("they speak to somebody they can't see");
            Cloak(false);
            if (table.WhoPasses(viewer, 3f) == null)
                wrong.Add("without the cloak they don't speak to them either");
            Assert.That(wrong, Is.Empty, string.Join("; ", wrong));
        });
        await pair.CleanReturnAsync();
        return;

        float Makes(EntityUid who) => watch.News.Suspicion(who, viewer);

        void Cloak(bool on)
        {
            if (!on)
            {
                em.RemoveComponent<StealthComponent>(viewer);
                return;
            }

            em.EnsureComponent<StealthComponent>(viewer);
            em.System<SharedStealthSystem>().SetVisibility(viewer, 0f);
        }

        // Nobody has noticed anything yet.
        void Fresh()
        {
            watch.News.Forgive(viewer);
            mine.Passed.Clear();
            mine.Asked.Clear();
        }
    }
}
