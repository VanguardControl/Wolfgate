#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Numob;
using Content.Server.Administration.Systems;
using Content.Server.Atmos.Rotting;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Lattice;
using Content.Shared.Access.Components;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Cargo.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Lock;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Paper;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What the Shard keeps: where it lies, what each thing does and what it costs.</summary>
[TestFixture]
[TestOf(typeof(WGRelicSystem))]
public sealed class CathedralRelicTest
{
    private static readonly string[] All =
    {
        "WGRelicTongue", "WGRelicWhistle", "WGRelicNail", "WGRelicReed", "WGRelicShroud", "WGRelicRing", "WGRelicHand", "WGRelicPage",
    };

    /// <summary>Each works off the Shard as well, wherever somebody has taken it.</summary>
    [Test]
    public async Task EachDoesWhatItDoes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var factory = server.ResolveDependency<IComponentFactory>();
        var hands = entMan.System<SharedHandsSystem>();
        var interact = entMan.System<SharedInteractionSystem>();
        var relics = entMan.System<WGRelicSystem>();
        var maps = entMan.System<SharedMapSystem>();

        // What they share.
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var id in All)
                {
                    var one = proto.Index<EntityPrototype>(id);
                    Assert.That(one.TryComp<WGRelicComponent>(out _, factory), Is.True, id);
                    Assert.That(one.TryComp<WGDriftSourceComponent>(out var drift, factory) && drift.Cap <= 60f && drift.Carried is >= 0.5f and <= 1.5f, Is.True, id);
                    Assert.That(one.TryComp<StaticPriceComponent>(out var price, factory) && price.Price is >= 30000 and <= 90000, Is.True, id);
                    Assert.That(one.TryComp<TagComponent>(out var tags, factory) && entMan.System<TagSystem>().HasTag(tags, "SafetyDepositBlacklist"), Is.True, id);
                    Assert.That(one.Name, Is.Not.Empty, id);
                    Assert.That(one.Description, Is.Not.Empty, id);
                }
            });
        });

        EntityUid grid = default, user = default, dead = default, mouse = default, open = default, shut = default, wall = default, ore = default, locker = default;
        await server.WaitPost(() =>
        {
            maps.CreateMap(out var map);
            grid = CathedralTestGround.Create(entMan, tiles, map);
            user = CathedralTestGround.Put(entMan, grid, "MobHuman", 10, 0);
            dead = CathedralTestGround.Put(entMan, grid, "MobHuman", 11, 0);
            mouse = CathedralTestGround.Put(entMan, grid, "MobMouse", 13, 2);
            open = CathedralTestGround.Put(entMan, grid, "AirlockBrigLocked", 12, 3);
            shut = CathedralTestGround.Put(entMan, grid, "AirlockArmoryLocked", 9, 3);
            locker = CathedralTestGround.Put(entMan, grid, "LockerHeadOfPersonnel", 8, 1);
            wall = CathedralTestGround.Put(entMan, grid, "WallSolid", 33, 0);
            ore = CathedralTestGround.Put(entMan, grid, "AsteroidRockGold", 29, 0);
            foreach (var door in new[] { open, shut })
                entMan.System<PowerReceiverSystem>().SetNeedsPower(door, false);
            entMan.System<MobStateSystem>().ChangeMobState(dead, MobState.Dead);
            entMan.EnsureComponent<GodmodeComponent>(user);
        });
        // Power is worked out every half second.
        await PlanetFixture.RunWorldSeconds(pair, 1f);

        EntityUid Hold(string id)
        {
            foreach (var held in hands.EnumerateHeld(user).ToArray())
                entMan.DeleteEntity(held);
            var relic = entMan.SpawnAttachedTo(id, entMan.GetComponent<TransformComponent>(user).Coordinates);
            Assert.That(hands.TryPickupAnyHand(user, relic), Is.True, id);
            return relic;
        }

        // The whistle is dumb until it hurts to blow it.
        var factions = entMan.System<NpcFactionSystem>();
        var aggro = entMan.System<MobAggroSystem>();
        await server.WaitAssertion(() =>
        {
            var whistle = Hold("WGRelicWhistle");
            interact.UseInHandInteraction(user, whistle);
            Assert.That(factions.IsIgnored(mouse, user), Is.False);
            entMan.RemoveComponent<GodmodeComponent>(user);
            entMan.System<DamageableSystem>().TryChangeDamage(user, new DamageSpecifier(proto.Index<DamageTypePrototype>("Blunt"), 20), true);
            aggro.Grudge(mouse, user, null);
            interact.UseInHandInteraction(user, whistle);
            Assert.That(factions.IsIgnored(mouse, user), Is.True, "A beast doesn't heed the whistle.");
            Assert.That(aggro.HasGrudge(mouse, user), Is.False, "It means to come back for them.");
            // Whole again: a hurt arm is slow with everything below.
            entMan.System<RejuvenateSystem>().PerformRejuvenate(user);
            entMan.EnsureComponent<GodmodeComponent>(user);

            // The Tongue opens what it may.
            Assert.That(interact.UseInHandInteraction(user, Hold("WGRelicTongue")), Is.True, "It can't be struck.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(open).State, Is.EqualTo(DoorState.Open));
            Assert.That(entMan.GetComponent<DoorComponent>(shut).State, Is.EqualTo(DoorState.Closed), "It opens an armoury.");
            Assert.That(entMan.System<LockSystem>().TryUnlock(locker, user, skipDoAfter: true), Is.False, "Anybody can open the locker.");
            Hold("WGRelicRing");
        });

        // No lock holds near the Ring, but an armoury's.
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<AccessReaderComponent>(open).Enabled, Is.False);
            Assert.That(entMan.System<LockSystem>().TryUnlock(locker, user, skipDoAfter: true), Is.True, "It opens no locker.");
            Assert.That(entMan.GetComponent<AccessReaderComponent>(shut).Enabled, Is.True);

            // A name on the page is on the first line of it, whole.
            var page = Hold("WGRelicPage");
            entMan.System<PaperSystem>().SetContent((page, entMan.GetComponent<PaperComponent>(page)), "\n Mara Holt\nJon Reyes");
            Assert.That(relics.TornOut("mara holt"), Is.True);
            Assert.That(relics.TornOut("Mara"), Is.False);
            Assert.That(relics.TornOut("Jon Reyes"), Is.False);

            // The dead don't rot under the shroud.
            Assert.That(entMan.System<RottingSystem>().IsRotProgressing(dead, null), Is.True);
            interact.InteractDoAfter(user, Hold("WGRelicShroud"), dead, entMan.GetComponent<TransformComponent>(dead).Coordinates, true);
        });
        await PlanetFixture.RunWorldSeconds(pair, 4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<AccessReaderComponent>(open).Enabled, Is.True, "The lock never holds again.");
            Assert.That(entMan.GetComponent<AccessReaderComponent>(locker).Enabled, Is.True, "The locker's never holds again.");
            Assert.That(entMan.HasComponent<WGShroudedComponent>(dead), Is.True, "The shroud isn't laid.");
            Assert.That(entMan.System<RottingSystem>().IsRotProgressing(dead, null), Is.False, "They rot under it.");

            // The nail remembers the hull.
            entMan.System<SharedTransformSystem>().SetCoordinates(user, new EntityCoordinates(grid, new Vector2(32.5f, 0.5f)));
            var nail = Hold("WGRelicNail");
            interact.InteractDoAfter(user, nail, null, new EntityCoordinates(grid, new Vector2(31.5f, 0.5f)), true);
        });
        await PlanetFixture.RunWorldSeconds(pair, 5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityQuery<WGDrivenNailComponent>().Count(), Is.EqualTo(1), "The nail isn't in.");
            Assert.That(entMan.GetComponent<TransformComponent>(ore).Anchored, Is.True);
            entMan.DeleteEntity(wall);
            entMan.DeleteEntity(ore);

            // Whoever is brought back from under the shroud gets up without it.
            entMan.System<MobStateSystem>().ChangeMobState(dead, MobState.Alive);
            Assert.That(relics.Exists(WGRelicKind.Whistle), Is.True, "There may be another of one that is gone.");
            Assert.That(relics.Exists(WGRelicKind.Hand), Is.False);
            maps.SetTile(grid, entMan.GetComponent<MapGridComponent>(grid), new Vector2i(30, 2), Tile.Empty);
        });
        await PlanetFixture.RunWorldSeconds(pair, 61f);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<MapGridComponent>(grid);
            Assert.That(maps.GetTileRef(grid, comp, new Vector2i(30, 2)).Tile.IsEmpty, Is.False, "The floor isn't back.");
            Assert.That(maps.GetAnchoredEntities(grid, comp, new Vector2i(33, 0)).Any(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "WallSolid"), Is.True, "The wall isn't back.");
            Assert.That(maps.GetAnchoredEntities(grid, comp, new Vector2i(29, 0)), Is.Empty, "The nail grows ore.");
            Assert.That(entMan.HasComponent<WGShroudedComponent>(dead), Is.False);
            var shroud = entMan.AllEntities<WGRelicComponent>().Single(relic => relic.Comp.Kind == WGRelicKind.Shroud);
            Assert.That(entMan.GetComponent<TransformComponent>(shroud).ParentUid, Is.EqualTo(grid), "They walk about in it.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Four lie where they belong, and the Tongue struck there is the stroke itself: whoever is hurt wakes the rest. The Hand stops nobody who
    /// is in a fight, or gets into one.
    /// </summary>
    [Test]
    public async Task TheyLieWhereTheyBelong()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var entMan = watch.Ent;
        var relics = entMan.System<WGRelicSystem>();
        await server.WaitAssertion(() =>
        {
            var lying = entMan.AllEntityQueryEnumerator<WGRelicComponent, TransformComponent, MetaDataComponent>();
            var ids = new List<string>();
            while (lying.MoveNext(out _, out var relic, out var xform, out var meta))
            {
                ids.Add(meta.EntityPrototype!.ID);
                Assert.That(xform.MapUid, Is.EqualTo(watch.Ground));
                Assert.That(relic.Home, Is.Not.Null);
            }

            Assert.That(ids, Is.Unique);
            Assert.That(ids, Has.Count.InRange(2, 4), string.Join(", ", ids));
            Assert.That(relics.Exists(WGRelicKind.Hand), Is.False, "Somebody still has the hand.");
        });

        // Whoever walks the roads stands still for whoever strikes it.
        var stroke = entMan.System<WGCathedralStrokeSystem>();
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + new Vector2(0.5f, -60f));
        EntityUid walker = default;
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 5 and < 50, 40), Is.True);
        await server.WaitAssertion(() =>
        {
            var table = watch.Table.Table!;
            var there = Enumerable.Range(0, table.Beadles).Select(one => table.Lines[one].Where(watch.Now))
                .First(place => place.Doing == WGDoing.Walk && place.At.Length() is > 78f and < 105f).At;
            watch.Put(viewer, there + Vector2.Normalize(new Vector2(-there.Y, there.X)) * 4f);
        });
        // Nobody comes into being in sight, so somebody has to walk up. Those in the crypts and in the pews aren't on the road.
        Assert.That(await watch.Until(() =>
        {
            walker = entMan.AllEntities<WGPilgrimComponent>().Select(one => one.Owner).Where(uid => entMan.GetComponent<TransformComponent>(uid).MapUid == watch.Ground)
                .OrderBy(uid => (watch.At(uid) - watch.At(viewer)).Length()).FirstOrDefault();
            return walker.IsValid() && (watch.At(walker) - watch.At(viewer)).Length() < 18f && WGCathedralBreath.At(watch.Now) is > 5 and < 55;
        }, 150), Is.True, "Nobody comes by.");
        await server.WaitAssertion(() =>
        {
            Assert.That(stroke.HeldAt(walker), Is.False);
            var tongue = entMan.SpawnAttachedTo("WGRelicTongue", entMan.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(viewer, tongue), Is.True);
            entMan.System<SharedInteractionSystem>().UseInHandInteraction(viewer, tongue);
            Assert.That(stroke.HeldAt(walker), Is.True, "They walk on.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(stroke.HeldAt(walker), Is.False, "They never walk again.");

            foreach (var (first, fights) in new[] { (0, false), (watch.Table.Table!.Beadles, true) })
            {
                var one = Bring(first);
                Assert.That(entMan.GetComponent<WGWatcherComponent>(one).Beadle, Is.EqualTo(fights));
                TheHand();
                Assert.That(stroke.HeldAt(one), Is.True, "The Hand stops nobody.");
                watch.News.Put(one, viewer, WGSuspicion.Hunted);
                Assert.That(stroke.HeldAt(one), Is.EqualTo(!fights), "It stops one who is in a fight, or lets one go who isn't.");
                watch.News.Put(one, viewer, 0f);
                stroke.Break(one);
                Assert.That(stroke.HeldAt(one), Is.False, "They stand still while they are being hurt.");
            }
        });

        // Those whose minds are awake are kept from walking and from striking.
        EntityUid pilgrim = default, beadle = default;
        await server.WaitAssertion(() =>
        {
            (pilgrim, beadle) = (Bring(0), Bring(watch.Table.Table!.Beadles));
            foreach (var one in new[] { pilgrim, beadle })
            {
                entMan.System<WGTimetableSystem>().Lose((one, entMan.GetComponent<WGTimetableWalkerComponent>(one)));
            }

            TheHand();
            Assert.That(IsKept(pilgrim) && IsKept(beadle), Is.True, "One who is awake walks on.");
            watch.News.Put(beadle, viewer, WGSuspicion.Hunted);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(IsKept(beadle), Is.False, "They are fought, and stand still.");
            Assert.That(IsKept(pilgrim), Is.True, "One of them is fought, and the rest walk on.");

            watch.News.Put(beadle, viewer, 0f);
            TheHand();
            Assert.That(IsKept(beadle), Is.True);
            watch.News.Put(beadle, viewer, WGSuspicion.Hunted);
            stroke.Break(beadle);
            Assert.That(stroke.HeldAt(pilgrim), Is.False, "One who stood still is hurt, and those beside them stand there.");
        });
        await pair.CleanReturnAsync();
        return;

        bool IsKept(EntityUid one) => entMan.HasComponent<WGHeldComponent>(one);

        void TheHand() => stroke.Hold(watch.Ground, watch.Centre + watch.At(viewer), 5f, TimeSpan.FromSeconds(20), fighters: false);

        // The body of a line from this one on, beside the viewer.
        EntityUid Bring(int first)
        {
            var line = Enumerable.Range(first, WGCathedralTimetable.SquadSize * 8).First(one => !watch.Table.Gone[one] && watch.Table.Bodies[one] == null);
            return entMan.System<WGTimetableSystem>().Bring((watch.Ground, watch.Table), line, entMan.GetComponent<TransformComponent>(viewer).Coordinates)!.Value;
        }
    }
}
