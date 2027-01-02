#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Numob;
using Content.Server.Administration.Systems;
using Content.Server.Body.Components;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Damage;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The Kennel's hounds: how they go about, what stops them and what they follow.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralHoundSystem))]
public sealed class CathedralHoundTest
{
    private static List<EntityUid> Pack(CathedralNewsTest.Watch watch, int pack)
    {
        var first = watch.Table.Table!.LineOf(WGCathedralTimetable.Squads + pack);
        return Enumerable.Range(first, WGCathedralTimetable.PackSize).Select(line => watch.Table.Bodies[line])
            .Where(body => body is { } uid && watch.Ent.EntityExists(uid) && watch.Ent.GetComponent<TransformComponent>(uid).MapUid == watch.Ground)
            .Select(body => body!.Value).ToList();
    }

    /// <summary>Has somebody stand by the way of a pack, out of its sight, until it is there in the flesh.</summary>
    internal static async Task<(EntityUid Viewer, List<EntityUid> Hounds)> Meet(CathedralNewsTest.Watch watch)
    {
        var line = watch.Table.Table!.Lines[watch.Table.Table.LineOf(WGCathedralTimetable.Squads)];
        var then = watch.Now + TimeSpan.FromSeconds(9);
        var at = line.Where(then);
        var side = new Vector2(-at.Facing.Y, at.Facing.X);
        var viewer = await PlanetFixture.AttachViewer(watch.Pair, watch.Ground, watch.Centre + at.At + side * 16f);
        Assert.That(await watch.Until(() => Pack(watch, 0).Count == WGCathedralTimetable.PackSize, 40), Is.True, "The pack never came.");
        return (viewer, Pack(watch, 0));
    }

    /// <summary>They have names and collars. They stop for one, once. They stand and look at a stranger, and all of them hunt whom one hunts.</summary>
    [Test]
    public async Task TheyKnowTheirNames()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var (viewer, hounds) = await Meet(watch);
        var first = watch.Ent.GetComponent<WGHoundComponent>(hounds[0]);
        await server.WaitAssertion(() =>
        {
            var names = hounds.Select(hound => watch.Ent.GetComponent<WGHoundComponent>(hound).Name).ToArray();
            Assert.That(names, Is.Unique);
            Assert.That(names, Has.None.Empty);
            Assert.That(names, Has.None.Contains("wg-cathedral"));
            Assert.That(watch.Ent.GetComponent<MetaDataComponent>(hounds[0]).EntityName, Is.EqualTo(Loc.GetString("wg-cathedral-hound")));
            foreach (var hound in hounds)
                Assert.That(Judge(watch, hound, viewer), Is.EqualTo(MobVerdict.Ignore), "They fight somebody who stands still.");
            Assert.That(hounds.Count(hound => watch.Ent.GetComponent<WGTimetableWalkerComponent>(hound).Lost), Is.Zero,
                $"They have left their road: {string.Join("; ", hounds.Select(hound => watch.Doing(hound, viewer)))}.");
        });

        // Something about the visitor: they stop, all four, and none strikes.
        await server.WaitPost(() =>
        {
            watch.Put(viewer, watch.At(hounds[0]) + new Vector2(4f, 0f));
            watch.News.Raise(hounds[0], (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer)), 45f);
        });
        await PlanetFixture.RunWorldSeconds(pair, 0.6f);
        await server.WaitAssertion(() =>
        {
            foreach (var hound in hounds)
            {
                Assert.That(watch.News.Suspicion(hound, viewer), Is.GreaterThanOrEqualTo(WGSuspicion.Stranger), "The others don't know what one of them knows.");
                Assert.That(watch.Ent.GetComponent<WGTimetableWalkerComponent>(hound).Lost, Is.True);
                Assert.That(Judge(watch, hound, viewer), Is.EqualTo(MobVerdict.Hold));
            }
        });
        await PlanetFixture.RunWorldSeconds(pair, 0.6f);
        await server.WaitAssertion(() => Assert.That(watch.Ent.GetComponent<WGHoundComponent>(hounds[0]).Stares, Is.True));

        // They never ask, so somebody who stands still for them is let be.
        var bored = await watch.Until(() => hounds.All(hound => !watch.Ent.GetComponent<WGHoundComponent>(hound).Stares && watch.News.Suspicion(hound, viewer) < WGSuspicion.Settled), 40);
        await server.WaitAssertion(() =>
        {
            Assert.That(bored, Is.True, $"They look at somebody who stands still for ever: {string.Join("; ", hounds.Select(hound => watch.Doing(hound, viewer)))}.");
            Assert.That(watch.Ent.GetComponent<DamageableComponent>(viewer).TotalDamage > 0, Is.False, "They bite somebody who stands still.");
        });

        // Its name, and it sits. The rest don't.
        await server.WaitPost(() =>
        {
            watch.Put(viewer, watch.At(hounds[0]) + new Vector2(4f, 0f));
            foreach (var hound in hounds)
                watch.News.Raise(hound, (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer)), 100f);
            watch.Speak(viewer, $"{first.Name}! Here, {first.Name}.");
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(first.Hears, Is.EqualTo(viewer), "It doesn't know its name.");
            Assert.That(Judge(watch, hounds[0], viewer), Is.EqualTo(MobVerdict.Ignore));
            foreach (var hound in hounds.Skip(1))
                Assert.That(watch.Ent.GetComponent<WGHoundComponent>(hound).Hears, Is.Null);
        });

        var struck = await watch.Until(() => watch.Ent.GetComponent<DamageableComponent>(viewer).TotalDamage > 0, 40);
        await server.WaitAssertion(() => Assert.That(struck, Is.True, $"They hunt somebody and never bite: {string.Join("; ", hounds.Select(hound => watch.Doing(hound, viewer)))}."));

        // Twice is once too often.
        Assert.That(await watch.Until(() => first.Hears == null, 15), Is.True, "It sits for ever.");
        await server.WaitPost(() => watch.Speak(viewer, $"{first.Name}!"));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(first.Hears, Is.Null, "It stops for its name again.");
            // Out of their sight and far off, they have nothing to stay for.
            watch.Put(viewer, -watch.At(viewer));
            watch.News.Forgive(viewer);
        });
        Assert.That(await watch.Until(() => Pack(watch, 0).Count == 0 || Pack(watch, 0).All(hound => !watch.Ent.GetComponent<WGTimetableWalkerComponent>(hound).Lost), 90), Is.True,
            "They never go back to their road.");
        await pair.CleanReturnAsync();
    }

    /// <summary>A pack that comes across blood follows it to whoever is at the end of it.</summary>
    [Test]
    public async Task TheyFollowBlood()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var (viewer, _) = await Meet(watch);
        var hounds = watch.Ent.GetComponent<WGCathedralHoundsComponent>(watch.Ground);
        var trail = new List<Vector2>();
        var line = watch.Table.Table!.Lines[watch.Table.Table.LineOf(WGCathedralTimetable.Squads)];
        await server.WaitPost(() =>
        {
            // Along the road the pack is on, from just beside it to well out of its sight. Where it stops, the trail doesn't.
            for (var ahead = 6; ahead < 200 && trail.Count < 20; ahead++)
            {
                var at = line.Where(watch.Now + TimeSpan.FromSeconds(ahead)).At;
                if (trail.Count == 0 || (at - trail[^1]).Length() >= 1.5f)
                    trail.Add(at);
            }
        });

        // People bleed from their wounds and nothing else.
        await server.WaitPost(() => watch.Ent.System<DamageableSystem>().TryChangeDamage(viewer, new DamageSpecifier { DamageDict = { { "Slash", 20 } } }, true));
        foreach (var at in trail)
        {
            await server.WaitPost(() => watch.Put(viewer, at));
            await PlanetFixture.RunWorldSeconds(pair, 0.6f);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(hounds.Blood, Does.ContainKey(viewer),
                $"Nobody notes where they bleed: {watch.Ent.GetComponent<BloodstreamComponent>(viewer).BleedAmount}, {watch.Ent.GetComponentOrNull<WGCathedralVisitorComponent>(viewer)?.Conduct}.");
            Assert.That(hounds.Blood[viewer], Has.Count.GreaterThan(5));
            for (var i = 1; i < hounds.Blood[viewer].Count; i++)
                Assert.That((hounds.Blood[viewer][i].At - hounds.Blood[viewer][i - 1].At).Length(), Is.GreaterThanOrEqualTo(2.9f));
        });
        // They are told of whoever is at the end of it once, and it fades from then on.
        var follows = await watch.Until(() => hounds.Packs[0].Trail?.Of == viewer || Pack(watch, 0).Any(hound => watch.News.Suspicion(hound, viewer) >= WGSuspicion.Stranger), 30);
        Assert.That(follows, Is.True, "They go by it.");
        var found = await watch.Until(() => Pack(watch, 0).Any(hound => watch.News.Suspicion(hound, viewer) >= WGSuspicion.Stranger), 60);
        await server.WaitAssertion(() => Assert.That(found, Is.True,
            $"They never get there: on the way to {hounds.Packs[0].Trail?.At - watch.Centre}, {string.Join("; ", Pack(watch, 0).Select(hound => watch.Doing(hound, viewer)))}."));

        // Bandaged and gone, there is nothing more to follow.
        await server.WaitPost(() =>
        {
            watch.Ent.System<RejuvenateSystem>().PerformRejuvenate(viewer);
            watch.Put(viewer, -watch.At(viewer));
            watch.News.Forgive(viewer);
        });
        Assert.That(await watch.Until(() => hounds.Packs[0].Trail == null, 60), Is.True, "They never give up.");
        await server.WaitAssertion(() => Assert.That(watch.Table.Sent, Does.Not.Contain(WGCathedralTimetable.Squads)));

        // On the evening the ash lies they need no blood.
        var feasts = watch.Ent.System<WGCathedralFeastSystem>();
        await server.WaitPost(() => feasts.Keep("WGFeastAshes"));
        var from = Vector2.Zero;
        var began = TimeSpan.Zero;
        await server.WaitPost(() => (from, began) = (watch.At(viewer), watch.Now));
        // A few more steps than it takes: something may stand in the way of one.
        for (var step = 1; step <= 6; step++)
        {
            await server.WaitPost(() => watch.Put(viewer, from + new Vector2(0f, step * 3.5f)));
            await PlanetFixture.RunWorldSeconds(pair, 0.6f);
        }

        await server.WaitAssertion(() =>
        {
            feasts.Keep(null);
            Assert.That(hounds.Blood.GetValueOrDefault(viewer)?.Count(print => print.When > began), Is.GreaterThanOrEqualTo(3), "Nobody notes their prints.");
        });
        await pair.CleanReturnAsync();
    }

    private static MobVerdict Judge(CathedralNewsTest.Watch watch, EntityUid mob, EntityUid target)
    {
        var judged = new MobJudgeHostileEvent(mob, target);
        watch.Ent.EventBus.RaiseEvent(EventSource.Local, ref judged);
        return judged.Verdict;
    }
}
