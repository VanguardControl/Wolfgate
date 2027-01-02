#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Procession;
using Content.Shared._WG.Explosion;
using Content.Shared._WG.Hope;
using Content.Shared._WG.Lattice;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Maps;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The Sultan's hymn on the Shard: who follows whoever carries it, who wakes in the pews, and what ends it.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralProcessionSystem))]
public sealed class CathedralProcessionTest
{
    /// <summary>Thirty people by a lit icon: some follow, kneel when it stops, aren't touched by beadles, and leave at a shot. A blast and a blow end it as well. Nothing beside it is heard again across the world.</summary>
    [Test]
    public async Task TheyFollow()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var procession = entMan.System<WGCathedralProcessionSystem>();
        var news = entMan.System<WGCathedralNewsSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var transform = entMan.System<SharedTransformSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var layer = entMan.GetComponent<WGCathedralLayerComponent>(ground);
        var table = entMan.GetComponent<WGTimetableComponent>(ground);
        var start = layer.Centre + new Vector2(0.5f, -58.5f);
        var viewer = await PlanetFixture.AttachViewer(pair, ground, start);
        await PlanetFixture.RunWorldSeconds(pair, 1f);

        var icon = EntityUid.Invalid;
        var lines = new List<int>();
        bool LeftToChance()
        {
            var left = new WGLeftToChanceEvent(viewer);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref left);
            return left.Free;
        }

        await server.WaitAssertion(() =>
        {
            var lies = entMan.AllEntities<WGSultanIconComponent>().ToList();
            Assert.That(lies, Has.Count.EqualTo(1), "None lies in the Reliquary.");
            Assert.That(entMan.GetComponent<TransformComponent>(lies[0]).MapUid, Is.Not.Null);

            icon = entMan.SpawnAttachedTo("WGSultanIcon", new EntityCoordinates(ground, start));
            Assert.That(hands.TryPickupAnyHand(viewer, icon, checkActionBlocker: false), Is.True, "It can't be picked up.");
            Assert.That(hands.EnumerateHeld(viewer).Count(), Is.EqualTo(2), "It leaves a hand free.");
            Assert.That(procession.Covers(viewer), Is.False, "It sings unlit.");
            Assert.That(LeftToChance(), Is.False);
            entMan.System<WGSultanIconSystem>().SetLit((icon, entMan.GetComponent<WGSultanIconComponent>(icon)), true);
            var people = entMan.System<WGTimetableSystem>();
            for (var i = 0; i < table.Table!.Beadles && lines.Count < 30; i++)
            {
                if (table.Gone[i])
                    continue;

                var at = new EntityCoordinates(ground, start + new Vector2(lines.Count % 6 - 2.5f, -2f - lines.Count / 6));
                if (people.Bring((ground, table), i, at) is not { } one)
                    continue;

                // Their own places are elsewhere: they stay long enough to hear it.
                people.Stand(one, server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromSeconds(30));
                lines.Add(i);
            }

            Assert.That(lines, Has.Count.EqualTo(30));
        });

        await PlanetFixture.RunWorldSeconds(pair, 12f);
        var bodies = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            bodies = lines.Select(line => table.Bodies[line]!.Value).ToList();
            // Those who were still within earshot have stopped to listen.
            Assert.That(bodies.Count(one => entMan.EntityExists(one) && procession.Woken(one)), Is.GreaterThan(10), "They all walk on.");
            var near = bodies.Where(one => entMan.EntityExists(one) && (transform.GetWorldPosition(one) - start).Length() < 9f).ToList();
            Assert.That(near.Select(procession.Woken), Has.All.True, "They hear it and sleep on.");
            Assert.That(bodies.Where(procession.Woken).Select(one => entMan.GetComponent<WGPilgrimComponent>(one).EyesOpen), Has.All.True);
            Assert.That(entMan.GetComponent<WGProcessionComponent>(icon).Followers, Is.Empty, "They follow at once.");
            var visitor = entMan.GetComponent<WGCathedralVisitorComponent>(viewer);
            Assert.That(visitor.Hymn, Is.True);
            Assert.That(visitor.Spared, Is.True);
            Assert.That(LeftToChance(), Is.True, "A die counts in the Sultan's hymn.");
        });

        await PlanetFixture.RunWorldSeconds(pair, 17f);
        var followers = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            followers = entMan.GetComponent<WGProcessionComponent>(icon).Followers.ToList();
            Assert.That(followers, Has.Count.InRange(2, 21), "A third of them follow, more or less.");
        });

        // What each of them was last seen doing, for when one is missing.
        var last = new Dictionary<EntityUid, string>();
        void Watch()
        {
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            foreach (var one in entMan.GetComponent<WGProcessionComponent>(icon).Followers)
            {
                var follows = entMan.GetComponent<WGFollowsHerComponent>(one);
                last[one] = $"at {now.TotalSeconds:0.0} s, {transform.GetWorldPosition(one) - transform.GetWorldPosition(viewer):0.0} from the icon, "
                            + $"{(follows.Seeks ? "seeking" : "walking")}, astray for {(now - (follows.Astray ?? now)).TotalSeconds:0.0} s";
            }
        }

        // Down the road and to a stand: they are behind it, in twos, and go down on their knees.
        for (var step = 0; step < 30; step++)
        {
            var at = start + new Vector2(0f, -0.6f * step);
            await server.WaitPost(() =>
            {
                transform.SetCoordinates(viewer, new EntityCoordinates(ground, at));
                Watch();
            });
            await PlanetFixture.RunWorldSeconds(pair, 0.35f);
        }

        // The last of them come up, but for a stroke in between, in a dozen seconds.
        for (var second = 0; second < 20; second++)
        {
            await PlanetFixture.RunWorldSeconds(pair, 1f);
            var down = false;
            await server.WaitPost(() =>
            {
                Watch();
                var led = entMan.GetComponent<WGProcessionComponent>(icon).Followers;
                down = second > 7 && led.Count(one => entMan.GetComponent<WGPilgrimComponent>(one).Kneeling) >= led.Count * 3 / 4;
            });
            if (down)
                break;
        }

        await server.WaitAssertion(() =>
        {
            var led = entMan.GetComponent<WGProcessionComponent>(icon);
            var at = transform.GetWorldPosition(viewer);
            var gone = followers.Except(led.Followers).Select(one => !entMan.EntityExists(one) ? "gone" : $"{entMan.ToPrettyString(one)} at {(transform.GetWorldPosition(one) - at).Length():0.0} tiles, "
                + $"alive {entMan.System<MobStateSystem>().IsAlive(one)}, line {entMan.GetComponentOrNull<WGTimetableWalkerComponent>(one)?.Line}, last {last.GetValueOrDefault(one)}");
            Assert.That(led.Followers, Has.Count.GreaterThanOrEqualTo(followers.Count),
                $"They fall behind: {string.Join("; ", gone)}. The alarm is {(entMan.System<WGCathedralAlarmSystem>().Rung ? "rung" : "still")}.");
            var length = 1.6f * (led.Followers.Count / 2 + 1) + 2.5f;
            var far = led.Followers.Select(one => (transform.GetWorldPosition(one) - at).Length()).ToList();
            Assert.That(far.Count(off => off <= length), Is.GreaterThanOrEqualTo(led.Followers.Count * 3 / 4), $"They don't keep up: {string.Join(", ", far.Select(off => $"{off:0.0}"))}.");
            Assert.That(led.Followers.Count(one => entMan.GetComponent<WGPilgrimComponent>(one).Kneeling), Is.GreaterThanOrEqualTo(led.Followers.Count / 2), "They stand about.");
            followers = led.Followers.ToList();
        });

        // Whoever has a weapon in their hands is fair game, and whoever has none isn't.
        var beadle = EntityUid.Invalid;
        MobVerdict Judges()
        {
            news.Put(beadle, viewer, WGSuspicion.Most);
            var judged = new MobJudgeHostileEvent(beadle, viewer);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref judged);
            return judged.Verdict;
        }

        await server.WaitAssertion(() =>
        {
            var spot = new EntityCoordinates(ground, transform.GetWorldPosition(viewer) + new Vector2(30f, 0f));
            beadle = entMan.SpawnAttachedTo("MobHuman", spot);
            entMan.EnsureComponent<WGWatcherComponent>(beadle);
            Assert.That(Judges(), Is.EqualTo(MobVerdict.Hold), "They strike one who walks with it.");

            Assert.That(hands.TryDrop(viewer, icon, checkActionBlocker: false), Is.True);
            var gun = entMan.SpawnAttachedTo("WeaponPistolMk58", new EntityCoordinates(ground, transform.GetWorldPosition(viewer)));
            Assert.That(hands.TryPickupAnyHand(viewer, gun, checkActionBlocker: false), Is.True);
            hands.TrySelect(viewer, gun);
        });
        // Not on a stroke, when nobody strikes anybody.
        var stroke = entMan.System<WGCathedralStrokeSystem>();
        for (var second = 0; second < 10 && (second == 0 || stroke.Held); second++)
        {
            await PlanetFixture.RunWorldSeconds(pair, 1f);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGCathedralVisitorComponent>(viewer).Spared, Is.True, "It doesn't sing where it was set down.");
            Assert.That(Judges(), Is.EqualTo(MobVerdict.Engage), "A gun by the icon is let be.");

            // A shot.
            var gun = hands.EnumerateHeld(viewer).First();
            var shot = new MobGunHeardEvent(gun, viewer, false, new EntityCoordinates(ground, start));
            entMan.EventBus.RaiseEvent(EventSource.Local, ref shot);
            var led = entMan.GetComponent<WGProcessionComponent>(icon);
            Assert.That(led.Followers, Is.Empty, "They follow on through a shot.");
            Assert.That(procession.Spares(viewer), Is.False);
            foreach (var one in followers.Where(entMan.EntityExists))
            {
                Assert.That(entMan.HasComponent<WGFollowsHerComponent>(one), Is.False);
                var walker = entMan.GetComponent<WGTimetableWalkerComponent>(one);
                Assert.That((walker.Led, walker.Lost), Is.EqualTo((false, true)), "They have no mind of their own again.");
                Assert.That(table.Gone[walker.Line], Is.False);
            }

            Assert.That(hands.TryDrop(viewer, gun, checkActionBlocker: false), Is.True);
        });

        // By a lamp to which nothing has been done yet.
        async Task Ends(string what, Action deed)
        {
            await server.WaitPost(() =>
            {
                entMan.DeleteEntity(icon);
                icon = entMan.SpawnAttachedTo("WGSultanIcon", new EntityCoordinates(ground, transform.GetWorldPosition(viewer)));
                entMan.System<WGSultanIconSystem>().SetLit((icon, entMan.GetComponent<WGSultanIconComponent>(icon)), true);
            });
            await PlanetFixture.RunWorldSeconds(pair, 0.2f);
            await server.WaitAssertion(() =>
            {
                Assert.That(procession.Spares(viewer), Is.True, "A lamp that has just been lit keeps nobody safe.");
                deed();
                Assert.That(procession.Spares(viewer), Is.False, $"The truce holds through {what}.");
            });
        }

        await Ends("a blast", () =>
        {
            var at = transform.GetMapCoordinates(viewer);
            var blast = new ExplosionShockwaveEvent(at.Offset(new Vector2(20f, 0f)), 3, null);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref blast);
        });
        await Ends("a blow", () => entMan.System<DamageableSystem>().TryChangeDamage(followers.First(entMan.EntityExists),
            new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 5), ignoreResistances: true, origin: viewer));

        // And truce or no truce, nothing that is said or fired beside it is heard again across the world.
        var canon = entMan.System<WGCathedralCanonSystem>();
        await server.WaitAssertion(() =>
        {
            Assert.That(canon.TryAcross(transform.GetMapCoordinates(viewer), out _), Is.False, "It is heard again across the world, though the song doesn't carry there.");
            entMan.DeleteEntity(icon);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() => Assert.That(canon.TryAcross(transform.GetMapCoordinates(viewer), out _), Is.True, "The hymn is over, and nothing is heard again."));
        await pair.CleanReturnAsync();
    }

    /// <summary>A squad that hunts whoever carries the icon keeps level with them out of its truce, and comes once the lamp is out. A Remade stays away as well.</summary>
    [Test]
    public async Task TheyWalkBeside()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var entMan = watch.Ent;
        var hands = entMan.System<SharedHandsSystem>();
        var icons = entMan.System<WGSultanIconSystem>();
        var (viewer, men, squad) = await watch.MeetSquad();
        var start = new Vector2(0.5f, -58.5f);
        var icon = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            icon = entMan.SpawnAttachedTo("WGSultanIcon", new EntityCoordinates(watch.Ground, watch.Centre + start));
            watch.Put(viewer, start);
            // At the same time, or they are put away for being out of sight.
            for (var i = 0; i < men.Count; i++)
            {
                watch.Put(men[i], start + new Vector2(9f + i % 2, i - 2f));
                entMan.System<WGTimetableSystem>().Lose((men[i], entMan.GetComponent<WGTimetableWalkerComponent>(men[i])));
            }

            Assert.That(hands.TryPickupAnyHand(viewer, icon, checkActionBlocker: false), Is.True);
            icons.SetLit((icon, entMan.GetComponent<WGSultanIconComponent>(icon)), true);
        });
        Assert.That(await watch.Until(() => entMan.GetComponentOrNull<WGCathedralVisitorComponent>(viewer)?.Spared == true, 5), Is.True);
        await server.WaitPost(() =>
        {
            foreach (var man in men)
            {
                watch.News.Raise(man, (viewer, entMan.GetComponent<WGCathedralVisitorComponent>(viewer)), WGSuspicion.Most);
            }
        });
        Assert.That(await watch.Until(() => watch.Garrison.Squads[squad].Hymn == viewer, 10), Is.True, $"They don't take up with it: {watch.Doing(men[0], viewer)}.");

        // Down the road at a walk. Nobody comes into the truce.
        var nearest = float.MaxValue;
        for (var step = 0; step < 40; step++)
        {
            await server.WaitPost(() =>
            {
                watch.Put(viewer, start + new Vector2(0f, -0.6f * step));
                nearest = Math.Min(nearest, watch.Men(squad).Min(man => (watch.At(man) - watch.At(viewer)).Length()));
            });
            await PlanetFixture.RunWorldSeconds(pair, 0.35f);
        }

        var level = await watch.Until(() => watch.Men(squad).Count(man => (watch.At(man) - watch.At(viewer)).Length() is > 5f and < 14f) >= 4, 20);
        await server.WaitAssertion(() =>
        {
            Assert.That(level, Is.True, $"They stay behind: {string.Join("; ", watch.Men(squad).Select(man => watch.Doing(man, viewer)))}.");
            Assert.That(nearest, Is.GreaterThan(4f), "They walk into the truce.");
            Assert.That(entMan.System<MobStateSystem>().IsAlive(viewer), Is.True);
        });

        // One that has got up at the Charnel House stands beside them.
        var remade = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            remade = entMan.SpawnAttachedTo("WGRemadeSlasher", new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer) + new Vector2(-3f, 0f)));
        });
        Assert.That(await watch.Until(() => (watch.At(remade) - watch.At(viewer)).Length() >= WGCathedralProcessionSystem.Truce, 15), Is.True,
            $"It comes up to them: {watch.Doing(remade, viewer)}.");
        await server.WaitAssertion(() =>
        {
            var judged = new MobJudgeHostileEvent(remade, viewer);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref judged);
            Assert.That(judged.Verdict, Is.EqualTo(MobVerdict.Hold), "It goes for one who walks with the hymn.");
            entMan.DeleteEntity(remade);
            icons.SetLit((icon, entMan.GetComponent<WGSultanIconComponent>(icon)), false);
        });

        Assert.That(await watch.Until(() => watch.Garrison.Squads[squad].Hymn == null && watch.Men(squad).Exists(man => entMan.System<MobSensesSystem>().InContact(man)), 20), Is.True,
            $"They let them go when the music stops: {watch.Doing(men[0], viewer)}.");
        await pair.CleanReturnAsync();
    }

    /// <summary>The congregation wakes one by one, except while the Precentor leads. Seats stay empty, and a dead Choir member stays down.</summary>
    [Test]
    public async Task SeatsEmpty()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var pews = entMan.System<WGCathedralPewSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 4);
        var layer = entMan.GetComponent<WGCathedralLayerComponent>(ground);
        var middle = layer.Centre + new Vector2(0.5f, -20.5f);
        var viewer = await PlanetFixture.AttachViewer(pair, ground, middle);
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);

        Entity<WGCathedralNaveComponent> nave = default;
        var member = EntityUid.Invalid;
        var icon = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            Assert.That(pews.TryGet(out var found), Is.True);
            nave = found!.Value;
            icon = entMan.SpawnAttachedTo("WGSultanIcon", new EntityCoordinates(ground, middle));
            entMan.System<WGSultanIconSystem>().SetLit((icon, entMan.GetComponent<WGSultanIconComponent>(icon)), true);
            member = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, middle + new Vector2(0f, 2f)));
            entMan.EnsureComponent<WGChoirMemberComponent>(member);
            entMan.System<MobStateSystem>().ChangeMobState(member, MobState.Dead);
        });

        await PlanetFixture.RunWorldSeconds(pair, 45f);
        await server.WaitAssertion(() =>
        {
            Assert.That(nave.Comp!.Count, Is.EqualTo(WGCathedralNave.AtFirst), "They get up while they are led.");
            Assert.That(entMan.HasComponent<WGNaveVisitorComponent>(viewer), Is.False, "Heads turn to one who can't be heard.");
            Assert.That(entMan.GetComponent<WGChoirMemberComponent>(member).NextRise - timing.CurTime, Is.GreaterThan(TimeSpan.FromSeconds(55)), "The song reaches a body that hears the hymn.");
            entMan.DeleteEntity(nave.Comp.Precentor);
        });

        await PlanetFixture.RunWorldSeconds(pair, 24f);
        var one = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            // Those out on the roads come too, and never had a seat.
            var led = entMan.GetComponent<WGProcessionComponent>(icon).Followers.Where(up => entMan.GetComponent<WGFollowsHerComponent>(up).Seat != null).ToList();
            Assert.That(led, Has.Count.GreaterThan(3), "Nobody in the pews wakes.");
            Assert.That(nave.Comp!.Count, Is.EqualTo(WGCathedralNave.AtFirst - led.Count), "They get up, and are in their seats as well.");
            foreach (var up in led)
            {
                var follows = entMan.GetComponent<WGFollowsHerComponent>(up);
                Assert.That(entMan.GetComponent<MetaDataComponent>(up).EntityName, Is.EqualTo(follows.Sitter!.Name));
                Assert.That(entMan.GetComponent<WGCathedralPewComponent>(follows.Seat!.Value).Sitter, Is.Null);
                // It is still them, and as it is sung their seat is empty as well.
                var (body, place) = (entMan.GetComponent<WGFolkComponent>(up), entMan.GetComponent<WGFolkComponent>(follows.Seat.Value));
                Assert.That((body.As, body.Number, place.Away), Is.EqualTo((WGFolkAs.Body, place.Number, true)));
            }

            // One is brought to a station.
            one = led[0];
            var maps = entMan.System<SharedMapSystem>();
            maps.CreateMap(out var id);
            var grid = maps.CreateGridEntity(id);
            maps.SetTile(grid, Vector2i.Zero, new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId));
            entMan.EnsureComponent<StationMemberComponent>(grid);
            entMan.System<SharedTransformSystem>().SetCoordinates(one, new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);

        await server.WaitAssertion(() =>
        {
            var follows = entMan.GetComponent<WGFollowsHerComponent>(one);
            Assert.That(follows.Off, Is.True, "Nobody notices that they are off.");
            Assert.That(follows.Ashore, Is.Not.Null, "They never come to a station.");

            // The lamp goes out: the rest go back to their seats, and one seat stays empty.
            entMan.System<WGSultanIconSystem>().SetLit((icon, entMan.GetComponent<WGSultanIconComponent>(icon)), false);
        });
        // They stand still on a stroke, and some have a way to go.
        for (var second = 0; second < 60 && nave.Comp!.Count <= WGCathedralNave.AtFirst - 4; second++)
        {
            await PlanetFixture.RunWorldSeconds(pair, 1f);
        }

        await PlanetFixture.RunWorldSeconds(pair, 5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(nave.Comp!.Count, Is.LessThan(WGCathedralNave.AtFirst), "A seat that was emptied is filled again.");
            Assert.That(nave.Comp.Count, Is.GreaterThan(WGCathedralNave.AtFirst - 4), "They don't go back.");
            Assert.That(entMan.EntityExists(one), Is.True);
        });
        await pair.CleanReturnAsync();
    }
}
