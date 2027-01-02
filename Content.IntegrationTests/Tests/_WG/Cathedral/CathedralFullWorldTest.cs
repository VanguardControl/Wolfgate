#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._NF.Radio;
using Content.Server._WG.Cathedral.Beds;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Cathedral.Slipway;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Encounters;
using Content.Server._WG.Lattice;
using Content.Server._WG.Numob;
using Content.Server._WG.Remade.Conversion;
using Content.Server.Atmos.Rotting;
using Content.Server.Mind;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Planets;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Climbing.Systems;
using Content.Shared.Clothing.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Flash;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Radio;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>A world large enough for all six chapels, for the two that a small one hasn't: the Slipway and the Kennel.</summary>
[TestFixture]
[TestOf(typeof(WGSlipwaySystem))]
[TestOf(typeof(WGCathedralHoundSystem))]
public sealed class CathedralFullWorldTest
{
    private const int Radius = 200;

    [Test]
    public async Task SlipwayAndKennel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var watch = await CathedralNewsTest.Build(pair, 3, Radius);
        await TheLongRoadIsTheSame(watch);
        await ShipsAreBuilt(watch);
        await RaidersBringThemIn(watch);
        await HoundsAreFed(watch);
        await TheOneRoom(watch);
        await TheDeadWalk(watch);
        await TheDeadGetUp(watch);
        await TheDeadAreKept(watch);
        await PutToBed(watch);
        await pair.CleanReturnAsync();
    }

    /// <summary>The Long Road has the same ground by each third, with the same growing on it, and people take the same to stand there. The chart and the client know of it.</summary>
    private static async Task TheLongRoadIsTheSame(CathedralNewsTest.Watch watch)
    {
        var ent = watch.Ent;
        var middle = Vector2i.Zero;
        var third = Vector2i.Zero;
        await watch.Pair.Server.WaitAssertion(() =>
        {
            var land = ent.GetComponent<WGCathedralLandComponent>(watch.Ground);
            (middle, third) = (land.Origin, land.Plan!.LongRoad!.Value.Third);
            var step = new Vector2(third.X, third.Y);
            var biome = ent.GetComponent<BiomeComponent>(watch.Ground);
            var ground = new Entity<MapGridComponent>(watch.Ground, ent.GetComponent<MapGridComponent>(watch.Ground));
            var biomes = ent.System<SharedBiomeSystem>();
            var stands = ent.System<WGTimetableSystem>().Rocks(watch.Ground, middle)!;
            var wrong = new List<string>();
            var seen = 0;
            for (var x = -Radius; x <= Radius; x++)
            for (var y = -Radius; y <= Radius; y++)
            {
                var cell = new Vector2i(x, y);
                var (along, off) = WGLongRoad.Where(new Vector2(x + 0.5f, y + 0.5f), step, WGLongRoad.From);
                if (off > 17f || along < 6f || along > step.Length() * 2f - 1f)
                    continue;

                // On a world this small a chapel and its yard come up to it, and are there once.
                var (planned, copied) = (land.Plan.Cells.TryGetValue(cell, out var here), land.Plan.Cells.TryGetValue(cell + third, out var there));
                if ((planned, here) != (copied, there) || InChapel(cell) || InChapel(cell + third))
                    continue;

                seen++;
                biomes.TryGetBiomeTile(cell + middle, biome.Layers, biome.Seed, ground, out var tile);
                biomes.TryGetBiomeTile(cell + middle + third, biome.Layers, biome.Seed, ground, out var copy);
                if (tile != copy)
                    wrong.Add($"{cell} is {tile}, and its copy {copy}");
                if (planned)
                    continue;

                biomes.TryGetEntity(cell + middle, biome, ground, out var grows);
                biomes.TryGetEntity(cell + middle + third, biome, ground, out var grew);
                if (grows != grew || stands(cell) != stands(cell + third))
                    wrong.Add($"{cell} has {grows}, and its copy {grew}");
            }

            Assert.That(wrong, Is.Empty, $"{wrong.Count} of {seen}");
            Assert.That(seen, Is.GreaterThan(600));
            var net = ent.GetNetEntity(watch.Ground);
            Assert.That(ent.AllEntities<WGOrbitLayerComponent>().Single(orbit => orbit.Comp.RadarGround == net).Comp.RadarLayers, Is.EqualTo(biome.Layers), "The chart shows other ground.");
            return;

            bool InChapel(Vector2i tile) => land.Plan.Chapels.Any(chapel => Math.Abs(tile.X - chapel.Centre.X) <= 13 && Math.Abs(tile.Y - chapel.Centre.Y) <= 13);
        });
        await watch.Pair.RunTicksSync(5);
        var client = watch.Pair.Client;
        await client.WaitAssertion(() =>
        {
            var biome = client.EntMan.GetComponent<BiomeComponent>(watch.Pair.ToClientUid(watch.Ground));
            Assert.That(biome.Layers[^1], Is.TypeOf<WGBiomeRepeatLayer>(), "The client's ground doesn't repeat.");
            var repeat = (WGBiomeRepeatLayer) biome.Layers[^1];
            var tile = middle + WGLongRoad.At(third, 1.5f, 3f).Floored();
            Assert.That(repeat.Source(tile), Is.EqualTo(tile - third));
            Assert.That(repeat.Source(tile + third), Is.EqualTo(tile - third));
        });
    }

    /// <summary>Somebody asleep outdoors wakes in a bed in the nearest shut house, with their boots at its door.</summary>
    private static async Task PutToBed(CathedralNewsTest.Watch watch)
    {
        var server = watch.Pair.Server;
        var ent = watch.Ent;
        var beds = ent.System<WGCathedralBedSystem>();
        var doors = ent.System<SharedDoorSystem>();
        var land = ent.GetComponent<WGCathedralLandComponent>(watch.Ground);
        var village = land.Plan!.Sites.First(site => site.Kind == WGCathedralSiteKind.Village);
        // Out beyond the last house.
        var viewer = await PlanetFixture.AttachViewer(watch.Pair, watch.Ground, land.Origin + village.Bounds.BottomLeft - Vector2.One * 2f);
        EntityUid other = default, chair = default;
        await server.WaitAssertion(() =>
        {
            // They can't walk, and have got out of their wheelchair to sleep.
            ent.EnsureComponent<LegsParalyzedComponent>(viewer);
            chair = ent.SpawnAttachedTo("VehicleWheelchair", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            var boots = ent.SpawnAttachedTo("ClothingShoesColorBlack", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(ent.System<InventorySystem>().TryEquip(viewer, boots, "shoes", true, true), Is.True);
            other = ent.SpawnAttachedTo("MobHuman", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(ent.System<SleepingSystem>().TrySleeping(viewer), Is.True);
        });
        Assert.That(await watch.Until(() => ent.HasComponent<WGCathedralAsleepComponent>(viewer), 6), Is.True, "Nobody notices that they sleep.");
        await server.WaitAssertion(() =>
        {
            Assert.That(beds.DoorOf(viewer), Is.Null);
            Assert.That(beds.PutToBed((viewer, ent.GetComponent<WGCathedralAsleepComponent>(viewer)), (watch.Ground, land), watch.Now), Is.True, "There is no bed for them.");
            var tucked = ent.GetComponent<WGTuckedInComponent>(viewer);
            Assert.That(ent.GetComponent<BuckleComponent>(viewer).BuckledTo, Is.EqualTo(tucked.Bed));
            Assert.That((watch.At(chair) - watch.At(viewer)).Length(), Is.LessThan(1.5f), "Their wheelchair isn't by the bed.");
            Assert.That(new Box2(village.Bounds.BottomLeft + land.Origin, village.Bounds.TopRight + land.Origin).Contains(watch.At(viewer) + watch.Centre), Is.True, "It is in another village.");
            var front = beds.DoorOf(viewer);
            Assert.That(front, Is.Not.Null);
            var at = ent.System<SharedTransformSystem>();
            Assert.That(ent.AllEntities<ClothingComponent>().Any(one => ent.GetComponent<MetaDataComponent>(one).EntityPrototype?.ID == "ClothingShoesColorBlack"
                && (at.GetWorldPosition(one) - at.GetWorldPosition(tucked.Door)).Length() < 1.2f), Is.True, "Their boots aren't by the door.");
            at.SetCoordinates(other, front!.Value);
            Assert.That(doors.CanOpen(tucked.Door, user: other), Is.True, "Nobody can get to them.");
            ent.RemoveComponent<SleepingComponent>(viewer);
        });
        // Nobody gets up in the moment they have lain down.
        await PlanetFixture.RunWorldSeconds(watch.Pair, 1.5f);
        await server.WaitAssertion(() => Assert.That(ent.System<SharedBuckleSystem>().TryUnbuckle(viewer, viewer), Is.True));
        var door = ent.AllEntities<WGSleepersDoorComponent>().MinBy(one => (watch.At(one) - watch.At(viewer)).LengthSquared());
        await watch.Pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.HasComponent<WGTuckedInComponent>(viewer), Is.False);
            Assert.That(doors.CanOpen(door, user: other), Is.False, "It opens to anybody.");
            Assert.That(doors.CanOpen(door, user: viewer), Is.True, "They are shut in.");
        });
    }

    /// <summary>
    /// Each village's five doors share one room. Walking out changes village, running doesn't, and a weapon or a flash empties the table. With
    /// the Sultan's hymn there every door is only itself.
    /// </summary>
    private static async Task TheOneRoom(CathedralNewsTest.Watch watch)
    {
        var server = watch.Pair.Server;
        var ent = watch.Ent;
        var transform = ent.System<SharedTransformSystem>();
        var viewer = await PlanetFixture.AttachViewer(watch.Pair, watch.Ground, Vector2.Zero);
        var kept = string.Empty;
        WGOneRoomComponent room = default!;
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.TryGetComponent(watch.Ground, out WGOneRoomComponent? found), Is.True, "There is no One Room.");
            room = found!;
            var villages = ent.GetComponent<WGCathedralLandComponent>(watch.Ground).Plan!.Sites.Count(site => site.Kind == WGCathedralSiteKind.Village && site.Map is { ID: not "WGCathedralVillage4" });
            Assert.That(room.Ways, Has.Count.EqualTo(3 * WGOneRoomSystem.Each), "Some of its doors lead nowhere.");
            Assert.That(room.Ways.Select(way => way.Inside), Is.Unique);
            var both = room.Ways.Where(way => !way.OnlyOut).ToArray();
            Assert.That(both, Has.Length.EqualTo(villages * WGOneRoomSystem.Each).And.Not.Empty);
            Assert.That(both.Select(way => way.Outside), Is.Unique);
            Assert.That(room.Places, Has.Count.EqualTo(27));
            Assert.That(room.Head, Is.Not.Null);
            var land = ent.GetComponent<WGCathedralLandComponent>(watch.Ground);
            Assert.That(both.GroupBy(way => land.Plan!.Sites.First(site => site.Kind == WGCathedralSiteKind.Village
                && new Box2(site.Bounds.BottomLeft + land.Origin, site.Bounds.TopRight + land.Origin).Contains(way.OutsideAt)).Map!.ID).Select(village => village.Count()),
                Is.All.EqualTo(WGOneRoomSystem.Each), "A village has more doors to it than another.");
            Stand(room.Ways[0].OutsideAt - room.Ways[0].HouseWard * 1.5f, watch.Ground);
        });
        Assert.That(await watch.Until(() => ent.TryGetComponent(viewer, out WGPlaceKeptComponent? place) && (kept = place.Name).Length > 0, 10), Is.True, "No place is kept for them.");

        await server.WaitPost(() => ent.System<SharedDoorSystem>().StartOpening(room.Ways[0].Outside));
        await Go(room.Ways[0], false);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<TransformComponent>(viewer).MapUid, Is.EqualTo(room.Level), "They are in the cottage.");
            Assert.That((transform.GetWorldPosition(viewer) - room.Ways[0].InsideAt).Length(), Is.LessThan(1.6f));
            Assert.That(room.Guests, Has.Count.EqualTo(5));
            Assert.That(room.Guests.Select(guest => ent.GetComponent<BuckleComponent>(guest).BuckledTo), Is.Unique.And.All.Not.Null, "They don't all sit.");
            var cups = room.Places.Where(place => place.Cup != null).Select(place => ent.GetComponent<MetaDataComponent>(place.Cup!.Value).EntityName).ToArray();
            Assert.That(cups, Has.Length.EqualTo(7), "The table isn't laid for those who are there and one more.");
            Assert.That(cups.Count(name => name.Contains(kept)), Is.EqualTo(1), $"No cup is {kept}'s.");
            Assert.That(room.Places.Count(place => place.Bread != null), Is.EqualTo(7));
        });

        Assert.That(await watch.Until(() => new[] { room.Ways[0].Outside, room.Ways[0].Inside }.All(door => ent.GetComponent<DoorComponent>(door).State == DoorState.Closed), 10), Is.True,
            "The doors stand open behind them.");

        // One that lies the way they were going is shut when they come out, or they would be in again before they had looked round.
        var back = room.Ways.First(way => !way.OnlyOut && Vector2.Dot(-way.RoomWard, way.HouseWard) > 0.5f);
        await Go(back, true);
        await server.WaitPost(() => CathedralTestGround.Hold(ent, viewer, -back.RoomWard));
        await PlanetFixture.RunWorldSeconds(watch.Pair, 2f);
        await server.WaitAssertion(() =>
        {
            CathedralTestGround.Hold(ent, viewer);
            Assert.That(ent.GetComponent<TransformComponent>(viewer).MapUid, Is.EqualTo(watch.Ground), "They came out and went straight in again.");
        });
        await Go(room.Ways[0], false);

        // Out by another door, and in again by that one.
        await Go(room.Ways[4], true);
        await server.WaitAssertion(() => Assert.That((watch.At(viewer) + watch.Centre - room.Ways[4].OutsideAt).Length(), Is.LessThan(1.8f), "They aren't where that door is."));
        await Go(room.Ways[4], false);
        // Whoever runs begins again.
        await Go(room.Ways[2], true, true);
        await server.WaitAssertion(() => Assert.That((watch.At(viewer) + watch.Centre - room.Ways[4].OutsideAt).Length(), Is.LessThan(2.5f), "They ran, and got somewhere."));

        await server.WaitPost(() => ent.System<SharedPhysicsSystem>().SetLinearVelocity(viewer, Vector2.Zero));
        await Go(room.Ways[4], false);
        EntityUid icon = default, knife = default;
        await server.WaitAssertion(() =>
        {
            Stand(room.Ways[2].InsideAt + room.Ways[2].RoomWard * 2f, room.Level);
            icon = CathedralTestGround.Icon(ent, ent.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(ent.System<SharedHandsSystem>().TryPickupAnyHand(viewer, icon, checkActionBlocker: false), Is.True);
        });
        await watch.Pair.RunTicksSync(3);
        await Go(room.Ways[2], true);
        await server.WaitAssertion(() => Assert.That((watch.At(viewer) + watch.Centre - room.Ways[4].OutsideAt).Length(), Is.LessThan(2.5f), "They come out somewhere else, though the song doesn't carry there."));
        await Go(room.Ways[4], false);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<TransformComponent>(viewer).MapUid, Is.EqualTo(watch.Ground), "They are in the One Room, though the song doesn't carry there.");
            ent.DeleteEntity(icon);
            Stand(room.Ways[4].OutsideAt - room.Ways[4].HouseWard * 2f, watch.Ground);
        });
        await watch.Pair.RunTicksSync(3);
        await Go(room.Ways[4], false);
        await server.WaitAssertion(() =>
        {
            knife = ent.SpawnAttachedTo("CombatKnife", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(ent.System<SharedHandsSystem>().TryPickupAnyHand(viewer, knife), Is.True);
        });
        Assert.That(await watch.Until(() => room.Broken != null, 5), Is.True, "Nobody minds a knife.");
        Assert.That(await watch.Until(() => room.Guests.Count == 0, 15), Is.True, "They stay where they are.");
        Assert.That(await watch.Until(() => room.Beadles.Count == 3, 15), Is.True, "Nobody comes.");
        await server.WaitPost(() =>
        {
            ent.DeleteEntity(knife);
            Stand(Vector2.Zero, watch.Ground);
        });
        Assert.That(await watch.Until(() => room.Broken == null && room.Beadles.Count == 0, 30), Is.True, "It is never as it was.");

        await Go(room.Ways[4], false);
        await watch.Pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(room.Guests, Is.Not.Empty);
            Assert.That(room.Broken, Is.Null, "They get up for somebody with nothing in their hands.");
            ent.System<SharedFlashSystem>().Flash(room.Guests[0], viewer, null, TimeSpan.FromSeconds(4), 0.8f);
        });
        Assert.That(await watch.Until(() => room.Broken != null, 5), Is.True, "One of them is flashed, and they sit there.");
        await server.WaitPost(() => Stand(Vector2.Zero, watch.Ground));
        return;

        void Stand(Vector2 at, EntityUid map) => transform.SetCoordinates(viewer, new EntityCoordinates(map, at));

        // Puts them in a doorway, from outside or from in there.
        async Task Go(WGRoomWay way, bool leaves, bool runs = false)
        {
            await server.WaitPost(() =>
            {
                Stand(leaves ? way.InsideAt - way.RoomWard * 0.2f : way.OutsideAt + way.HouseWard * 0.4f, leaves ? room.Level : watch.Ground);
                ent.System<SharedPhysicsSystem>().SetLinearVelocity(viewer, Vector2.Zero);
            });
            for (var i = 0; i < 8; i++)
            {
                await server.WaitPost(() =>
                {
                    if (!runs || ent.GetComponent<TransformComponent>(viewer).MapUid != room.Level)
                        return;

                    CathedralTestGround.Hold(ent, viewer, -way.RoomWard);
                    ent.System<SharedPhysicsSystem>().SetLinearVelocity(viewer, -way.RoomWard);
                });
                await watch.Pair.RunTicksSync(1);
            }

            await server.WaitPost(() => CathedralTestGround.Hold(ent, viewer));
        }
    }

    /// <summary>The third length completes the ship, which moves to the steeple. A broken cradle drops what lies on it.</summary>
    private static async Task ShipsAreBuilt(CathedralNewsTest.Watch watch)
    {
        var server = watch.Pair.Server;
        var ent = watch.Ent;
        var ships = ent.System<WGSlipwaySystem>();
        var slip = ent.GetComponent<WGSlipwayComponent>(watch.Ground);
        await server.WaitAssertion(() =>
        {
            Assert.That(slip.Lengths.Select(length => length.Pieces.Count), Is.EqualTo(new[] { 15, 22, 45 }), "Tiles of the bow, the middle and the stern.");
            Assert.That(slip.Lengths.Select(length => length.Stands), Is.EqualTo(new[] { true, true, false }));
            Assert.That(Standing(ent, slip), Is.EqualTo(new[] { 15, 22, 0 }));
            Assert.That(ent.System<WGCathedralChapelSystem>().Has(WGCathedralChapelKind.Slipway), Is.True, "Nobody is at work there.");
            ships.HandOver();
            Assert.That(slip.Work, Is.EqualTo(WGSlipWork.Raises));
        });
        Assert.That(await watch.Until(() => slip.Lengths[2].Stands, 80), Is.True, "The third length never goes up.");
        await server.WaitAssertion(() =>
        {
            Assert.That(Standing(ent, slip), Is.EqualTo(new[] { 15, 22, 45 }));
            ships.HandOver();
            Assert.That(slip.Work, Is.EqualTo(WGSlipWork.Launches));
        });
        Assert.That(await watch.Until(() => slip.Moored.Count > 0, 110), Is.True, "She is never at the top.");
        await server.WaitAssertion(() =>
        {
            Assert.That(Standing(ent, slip), Is.All.Zero, "The hall isn't empty.");
            var ship = slip.Moored.Single();
            var deck = ent.GetComponent<WGCathedralLandComponent>(watch.Ground).Decks[4];
            var docks = ent.System<DockingSystem>();
            Assert.That(ship.Ours, Is.False);
            Assert.That(ent.GetComponent<MetaDataComponent>(ship.Grid).EntityName, Is.EqualTo(ship.As.Name).And.Not.Contains("wg-cathedral"));
            Assert.That(docks.GetDocks(ship.Grid).Any(dock => dock.Comp.DockedWith is { } with && ent.GetComponent<TransformComponent>(with).GridUid == deck), Is.True,
                "She isn't tied up at the steeple.");
            Assert.That(ent.AllEntities<ShipyardSellConditionComponent>().Any(one => one.Comp.BlockSale && ent.GetComponent<TransformComponent>(one).GridUid == ship.Grid), Is.True,
                "She could be sold.");

            // The bow is first again.
            ships.HandOver();
            Assert.That((slip.Work, slip.Next), Is.EqualTo((WGSlipWork.Raises, 0)));
        });
        Assert.That(await watch.Until(() => slip.Lengths[0].Stands, 80), Is.True, "They stop after the first.");

        // The cradle under her is struck through in front of somebody.
        ent.System<WGCathedralChapelSystem>().TryGet(WGCathedralChapelKind.Slipway, out _, out var chapel);
        var cradle = chapel!.Parts[0];
        var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
        var viewer = await PlanetFixture.AttachViewer(watch.Pair, watch.Ground, Vector2.Zero);
        await server.WaitPost(() =>
        {
            var under = cradle.Pieces[0].At;
            ent.System<SharedTransformSystem>().SetCoordinates(viewer, under.Offset(Beside(ent, slip, under)));
            ent.System<DamageableSystem>().TryChangeDamage(cradle.Pieces[0].Uid!.Value, new DamageSpecifier(blunt, 500), ignoreResistances: true);
        });
        Assert.That(cradle.State, Is.EqualTo(WGPartState.Through));
        var fell = await watch.Until(() =>
        {
            // The next length is what they are at when it goes.
            if (cradle.State != WGPartState.Gone && slip.Work == WGSlipWork.None && !slip.Lengths[1].Stands)
                ships.HandOver();
            var to = cradle.Pieces[0].At.Position - ent.GetComponent<TransformComponent>(viewer).Coordinates.Position;
            ent.System<SharedTransformSystem>().SetLocalRotation(viewer, to.ToWorldAngle());
            return cradle.State == WGPartState.Gone;
        }, 80);
        await watch.Pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(fell, Is.True, $"The cradle is {cradle.State}.");
            Assert.That(Standing(ent, slip)[0], Is.Zero, "What lay on it is still up.");
            Assert.That(slip.Lengths[0].Stands, Is.False);
            Assert.That(slip.Work, Is.EqualTo(WGSlipWork.None), "They go on with a length that has nothing before it.");
            ships.HandOver();
            Assert.That(slip.Work, Is.EqualTo(WGSlipWork.None), "They put a length up on nothing.");
            ent.DeleteEntity(viewer);
        });
    }

    /// <summary>Whoever the Slipway's ships carry off wakes locked in the Cells. Another ship's prisoner is none of theirs.</summary>
    private static async Task RaidersBringThemIn(CathedralNewsTest.Watch watch)
    {
        var ent = watch.Ent;
        var cells = ent.System<WGCathedralCellSystem>();
        var slip = ent.GetComponent<WGSlipwayComponent>(watch.Ground);
        await watch.Pair.Server.WaitAssertion(() =>
        {
            var raid = ent.Spawn();
            var taken = ent.Spawn("MobHuman");
            Assert.That(CarryOff(), Is.False, "They take in somebody else's prisoner.");

            slip.Raiders.Add(raid);
            Assert.That(CarryOff(), Is.True, "Nobody takes the prisoner in.");
            Assert.That(cells.Of(taken) is { } cell && cells.IsLocked(cell), Is.True, "They aren't locked in a cell.");
            Assert.That(ent.HasComponent<WGCathedralPrisonerComponent>(taken), Is.True);

            slip.Raiders.Remove(raid);
            ent.DeleteEntity(taken);
            ent.DeleteEntity(raid);

            bool CarryOff()
            {
                var ev = new WGAbductCarriedOffEvent(raid, raid, taken);
                ent.EventBus.RaiseEvent(EventSource.Local, ref ev);
                return ev.Handled;
            }
        });
    }

    /// <summary>Tiles of each length that are there.</summary>
    private static int[] Standing(IEntityManager ent, WGSlipwayComponent slip)
    {
        return slip.Lengths.Select(length => length.Pieces.Count(piece => piece.Uid is { } uid && ent.EntityExists(uid))).ToArray();
    }

    /// <summary>The way to step from a cradle so as not to be in the hull or in a wall.</summary>
    private static Vector2 Beside(IEntityManager ent, WGSlipwayComponent slip, EntityCoordinates at)
    {
        var lookup = ent.System<EntityLookupSystem>();
        for (var away = 1; away < 7; away++)
        {
            foreach (var way in new[] { new Vector2(away, 0), new Vector2(-away, 0), new Vector2(0, away), new Vector2(0, -away) })
            {
                var to = at.Offset(way);
                if (slip.Lengths.SelectMany(length => length.Pieces).All(piece => (piece.At.Position - to.Position).Length() > 0.8f)
                    && !lookup.GetEntitiesInRange<Robust.Shared.Physics.Components.PhysicsComponent>(to, 0.4f, LookupFlags.Static).Any(body => body.Comp is { CanCollide: true, Hard: true }))
                    return way;
            }
        }

        Assert.Fail("There is no room by the cradle.");
        return default;
    }

    /// <summary>
    /// Whoever dies here gets up as something else a breath later, except a player who may come back to their body, those who were made dead, and those who
    /// have been in a pew meanwhile. Beside the Sultan's hymn nobody does, and the organ isn't heard on a radio there.
    /// </summary>
    private static async Task TheDeadGetUp(CathedralNewsTest.Watch watch)
    {
        var server = watch.Pair.Server;
        var ent = watch.Ent;
        var chapels = ent.System<WGCathedralChapelSystem>();
        var minds = ent.System<MindSystem>();
        var mobs = ent.System<MobStateSystem>();
        const string words = "There are four of us left and the light is going out on the road behind the church.";
        Assert.That(await watch.Until(() => chapels.Has(WGCathedralChapelKind.CharnelHouse), 150), Is.True, "Nobody washes them.");
        Assert.That(await watch.Until(() => chapels.Has(WGCathedralChapelKind.OrganLoft), 150), Is.True, "Nobody is at the bellows.");
        EntityUid nobodys = default, somebodys = default, seated = default, made = default, mind = default, icon = default;
        var others = new List<EntityUid>();
        await server.WaitPost(() => (nobodys, somebodys, seated) = (Body("MobHuman"), Body("MobHuman"), Body("MobHuman")));
        await watch.Pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            foreach (var body in new[] { nobodys, somebodys, seated })
                mobs.ChangeMobState(body, MobState.Dead);
            made = Body("WGCathedralMirrorPilot");
            Assert.That(mobs.IsDead(made), Is.True, "The one from the wreck is alive.");
            mind = minds.CreateMind(watch.Pair.Player!.UserId);
            minds.TransferTo(mind, somebodys, ghostCheckOverride: true);
            ent.EnsureComponent<WGCathedralVisitorComponent>(seated);
            Assert.That(ent.System<WGCathedralPewSystem>().TakeIn(seated), Is.True, "There is no seat for them.");
            Stroke(30);
            Assert.That(GetsUp(nobodys), Is.False, "They haven't lain there for a breath.");
            Assert.That(OnTheRadio(), Is.Not.EqualTo(words), "Nobody hears the organ on the radio.");
            icon = CathedralTestGround.Icon(ent, At());
        });
        await watch.Pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Stroke(70);
            Assert.Multiple(() =>
            {
                Assert.That(GetsUp(nobodys), Is.False, "They get up beside the hymn.");
                Assert.That(OnTheRadio(), Is.EqualTo(words), "The organ is on the radio beside the hymn as well.");
            });
            ent.DeleteEntity(icon);
            // As many as there may be for a few people.
            for (var i = 0; i < WGCathedralCrowd.Risen(ent.System<WGCathedralWorldSystem>().Crowd()); i++)
            {
                others.Add(Body("MobMouse"));
                ent.AddComponent<WGCathedralRemainsComponent>(others[i]);
            }
        });
        await PlanetFixture.RunWorldSeconds(watch.Pair, 2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.System<WGCathedralRemainsSystem>().Up, Is.GreaterThanOrEqualTo(others.Count));
            Stroke(70);
            Assert.That(GetsUp(nobodys), Is.False, "There is no end to them.");
            foreach (var one in others)
                ent.DeleteEntity(one);
        });
        await PlanetFixture.RunWorldSeconds(watch.Pair, 2.5f);
        await server.WaitAssertion(() =>
        {
            Stroke(70);
            Assert.That(GetsUp(nobodys), Is.True, "They stay where they are.");
            Assert.That(GetsUp(somebodys), Is.False, "A player could have come back to that one.");
            Assert.That(GetsUp(seated), Is.False, "They get up from the pew.");
            Assert.That(ent.System<SharedContainerSystem>().TryRemoveFromContainer(seated, true), Is.True);
            minds.SetUserId(mind, null);
            Stroke(70);
            Assert.That(GetsUp(somebodys), Is.True, "Nobody is coming back to it.");
            Assert.That(GetsUp(seated), Is.False, "They get up as soon as somebody lifts them out of the pew.");
            Assert.That(GetsUp(made), Is.False, "Somebody who was never alive gets up.");
            foreach (var body in new[] { nobodys, somebodys, seated, made })
                ent.DeleteEntity(body);
        });
        return;

        EntityCoordinates At() => new(watch.Ground, watch.Centre + new Vector2(0.5f, -48.5f));
        EntityUid Body(string proto) => ent.SpawnAttachedTo(proto, At());
        bool GetsUp(EntityUid body) => ent.HasComponent<WGRemadeConvertingComponent>(body);

        void Stroke(double later) => typeof(WGCathedralChapelSystem).GetMethod("Raise", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(chapels, new object[] { watch.Now + TimeSpan.FromSeconds(later) });

        string OnTheRadio()
        {
            var said = new RadioTransformMessageEvent(server.ProtoMan.Index<RadioChannelPrototype>("Handheld"), nobodys, "Somebody", words, nobodys);
            ent.EventBus.RaiseEvent(EventSource.Local, ref said);
            return said.Message;
        }
    }

    /// <summary>On one evening something gets up in a graveyard for whoever is in it, and leaves them alone in a grave or outside. Every sarcophagus opens.</summary>
    private static async Task TheDeadWalk(CathedralNewsTest.Watch watch)
    {
        var server = watch.Pair.Server;
        var ent = watch.Ent;
        var feasts = ent.System<WGCathedralFeastSystem>();
        var land = ent.GetComponent<WGCathedralLandComponent>(watch.Ground);
        var yard = land.Plan!.Sites.First(site => site.Kind == WGCathedralSiteKind.Yard).Bounds;
        var bounds = new Box2(yard.BottomLeft, yard.TopRight).Enlarged(2f);
        var viewer = await PlanetFixture.AttachViewer(watch.Pair, watch.Ground, land.Origin + yard.Center);
        EntityUid tomb = default, shut = default;
        await server.WaitAssertion(() =>
        {
            ent.System<SharedGodmodeSystem>().EnableGodmode(viewer);
            Assert.That(ent.AllEntities<WGOutOfTheDarkComponent>(), Is.Empty);
            tomb = ent.SpawnAttachedTo("WGCathedralSarcophagusPlain", ent.GetComponent<TransformComponent>(viewer).Coordinates.Offset(new Vector2(0f, 9f)));
            shut = ent.SpawnAttachedTo("WGCathedralSarcophagusBlanket", ent.GetComponent<TransformComponent>(viewer).Coordinates.Offset(new Vector2(0f, 7f)));
        });
        await PlanetFixture.RunWorldSeconds(watch.Pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.EntityExists(tomb), Is.True, "It opens on any evening.");
            feasts.Keep("WGFeastOpenGraves");
        });

        EntityUid? came = null;
        Assert.That(await watch.Until(() =>
        {
            came = ent.AllEntities<WGOutOfTheDarkComponent>().Select(one => (EntityUid?) one.Owner).FirstOrDefault();
            return came != null;
        }, 40), Is.True, "Nothing gets up.");
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.EntityExists(tomb), Is.False, "The sarcophagus stays shut.");
            Assert.That(ent.EntityExists(shut), Is.True, "Somebody sleeps on that one.");
            Assert.That(bounds.Contains(watch.At(came!.Value)), Is.True, "It gets up outside the yard.");
            Assert.That((watch.At(came.Value) - watch.At(viewer)).Length(), Is.GreaterThan(10f));
        });
        bool Hunts() => ent.GetComponentOrNull<MobSensesComponent>(came)?.Hostile == viewer;
        Assert.That(await watch.Until(Hunts, 20), Is.True, "It doesn't find them.");

        // Whoever lies in a grave is one of them.
        EntityUid grave = default;
        await server.WaitAssertion(() =>
        {
            grave = ent.SpawnAttachedTo("WGCathedralOpenGrave", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(ent.System<WGOpenGraveSystem>().LieDown((grave, ent.GetComponent<WGOpenGraveComponent>(grave)), viewer), Is.True);
        });
        Assert.That(await watch.Until(() => !Hunts(), 6), Is.True, "It digs them out.");
        await server.WaitAssertion(() => Assert.That(ent.System<WGOpenGraveSystem>().GetOut(viewer), Is.True));
        Assert.That(await watch.Until(Hunts, 20), Is.True,
            $"It doesn't come back for them: {(ent.EntityExists(came) ? $"it is at {watch.At(came!.Value)}, they are at {watch.At(viewer)}" : "it is gone")}.");

        // It keeps to the yard.
        await server.WaitPost(() => ent.System<SharedTransformSystem>().SetCoordinates(viewer, new EntityCoordinates(watch.Ground, land.Origin + yard.BottomLeft - Vector2.One * 6f)));
        Assert.That(await watch.Until(() => !Hunts(), 6), Is.True, "It follows them out.");
        await server.WaitPost(() =>
        {
            feasts.Keep(null);
            foreach (var one in new[] { came!.Value, shut, grave })
                ent.DeleteEntity(one);
        });
    }

    /// <summary>
    /// Whoever is laid on a bier of the turned Charnel House doesn't rot, and is left at Lantern Post as the world sinks. One of the Choir doesn't get up
    /// from it, and stays with their world.
    /// </summary>
    private static async Task TheDeadAreKept(CathedralNewsTest.Watch watch)
    {
        var server = watch.Pair.Server;
        var ent = watch.Ent;
        var chapels = ent.System<WGCathedralChapelSystem>();
        var choir = ent.System<WGChoirSystem>();
        var rotting = ent.System<RottingSystem>();
        var station = await watch.Pair.CreateTestMap();
        EntityUid laid = default, left = default, theirs = default;
        await server.WaitAssertion(() =>
        {
            ent.EnsureComponent<BecomesStationComponent>(station.Grid);
            ent.System<MetaDataSystem>().SetEntityName(station.Grid, "ASF Lantern Post ZX-1");
            ent.SpawnAttachedTo("SpawnPointLatejoin", station.GridCoords);
            Assert.That(chapels.TryGet(WGCathedralChapelKind.CharnelHouse, out _, out var chapel), Is.True);
            var bier = chapel!.Parts[0].Pieces[0];
            laid = ent.SpawnAttachedTo("MobHuman", bier.At);
            left = ent.SpawnAttachedTo("MobHuman", chapel.Centre);
            var next = chapel.Parts[1].Pieces[0];
            theirs = ent.SpawnAttachedTo("MobHuman", next.At);
            choir.Join(theirs);
            foreach (var body in new[] { laid, left, theirs })
                ent.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            ent.System<ClimbSystem>().ForciblySetClimbing(laid, bier.Uid!.Value);
            ent.System<ClimbSystem>().ForciblySetClimbing(theirs, next.Uid!.Value);
            Assert.That(rotting.IsRotProgressing(laid, null), Is.True);
            Assert.That(choir.StaysDead(theirs), Is.False, "Something else keeps them down.");
            chapels.TurnFor(WGCathedralChapelKind.CharnelHouse, laid);
        });
        await PlanetFixture.RunWorldSeconds(watch.Pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(rotting.IsRotProgressing(laid, null), Is.False, "They rot on the bier.");
            Assert.That(rotting.IsRotProgressing(left, null), Is.True);
            Assert.That(choir.StaysDead(theirs), Is.True, "One of the Choir gets up from it.");
            typeof(WGCathedralChapelSystem).GetMethod("SendKept", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(chapels, null);
            Assert.That(ent.GetComponent<TransformComponent>(laid).GridUid, Is.EqualTo((EntityUid?) station.Grid), "They sink with it.");
            Assert.That(ent.GetComponent<TransformComponent>(left).MapUid, Is.EqualTo((EntityUid?) watch.Ground));
            Assert.That(ent.GetComponent<TransformComponent>(theirs).MapUid, Is.EqualTo((EntityUid?) watch.Ground), "One of the Choir is left at Lantern Post.");
            ent.System<SharedTransformSystem>().SetCoordinates(theirs, ent.GetComponent<TransformComponent>(left).Coordinates);
        });
        await PlanetFixture.RunWorldSeconds(watch.Pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(choir.StaysDead(theirs), Is.False, "They stay down once they are lifted off it.");
            foreach (var body in new[] { left, theirs })
                ent.DeleteEntity(body);
        });
    }

    /// <summary>Feeding the hounds through the bars turns the Kennel. Two follow whoever fed them and the packs stop hunting.</summary>
    private static async Task HoundsAreFed(CathedralNewsTest.Watch watch)
    {
        var server = watch.Pair.Server;
        var ent = watch.Ent;
        var hounds = ent.GetComponent<WGCathedralHoundsComponent>(watch.Ground);
        ent.System<WGCathedralChapelSystem>().TryGet(WGCathedralChapelKind.Kennel, out _, out var kennel);
        Assert.That(kennel, Is.Not.Null, "There is no Kennel.");
        var gate = kennel!.Parts[0].Pieces[0];
        var viewer = await PlanetFixture.AttachViewer(watch.Pair, watch.Ground, Vector2.Zero);
        await server.WaitAssertion(() =>
        {
            var behind = Of(ent, WGHoundMood.Pen);
            Assert.That(behind.GroupBy(hound => hound.Comp.Pen).ToDictionary(pen => pen.Key, pen => pen.Count()),
                Is.EqualTo(Enumerable.Range(0, 4).ToDictionary(pen => pen, _ => WGCathedralHoundSystem.EachPen)));
            var names = behind.Select(hound => hound.Comp.Name).ToArray();
            var beds = ent.AllEntities<WGHoundBedComponent>().Select(bed => bed.Comp.Name).ToArray();
            Assert.That(names, Is.Unique);
            Assert.That(beds.Where(name => name.Length > 0), Is.Unique.And.Exactly(WGCathedralHoundSystem.Names).Items, "There aren't as many beds with a name as there are hounds.");
            Assert.That(names, Is.SubsetOf(beds));
            Assert.That(ent.AllEntities<WGKennelCatComponent>().Count(), Is.EqualTo(1), "There is one cat.");

            // One of the beds that are left is for a visitor who is an animal, once and by name.
            var dog = ent.SpawnAttachedTo("MobCorgi", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            var system = ent.System<WGCathedralHoundSystem>();
            ent.System<MetaDataSystem>().SetEntityName(dog, "a stray");
            Assert.That(system.MakeUp(dog), Is.False, "Nobody has named it.");
            ent.System<MetaDataSystem>().SetEntityName(dog, "Biscuit");
            Assert.That(system.MakeUp(dog) && system.MakeUp(dog), Is.True);
            Assert.That(ent.AllEntities<WGHoundBedComponent>().Count(bed => bed.Comp.Name == "Biscuit"), Is.EqualTo(1));
            ent.DeleteEntity(dog);

            // On the side of the gate that visitors are.
            var way = kennel.Centre.Position - gate.At.Position;
            way = MathF.Abs(way.X) > MathF.Abs(way.Y) ? new Vector2(MathF.Sign(way.X), 0) : new Vector2(0, MathF.Sign(way.Y));
            ent.System<SharedTransformSystem>().SetCoordinates(viewer, gate.At.Offset(way));
        });

        for (var meal = 1; meal <= WGCathedralHoundSystem.Meals; meal++)
        {
            await server.WaitAssertion(() =>
            {
                var meat = ent.SpawnAttachedTo("FoodMeat", ent.GetComponent<TransformComponent>(viewer).Coordinates);
                Assert.That(ent.System<SharedHandsSystem>().TryPickupAnyHand(viewer, meat), Is.True);
                ent.System<SharedInteractionSystem>().InteractUsing(viewer, meat, gate.Uid!.Value, gate.At);
                Assert.That(ent.IsQueuedForDeletion(meat), Is.True, $"Meal {meal} isn't eaten.");
                Assert.That(kennel.State, Is.EqualTo(meal < WGCathedralHoundSystem.Meals ? WGChapelState.Stands : WGChapelState.Turned));
            });
            await watch.Pair.RunTicksSync(3);
        }

        await server.WaitAssertion(() =>
        {
            var with = Of(ent, WGHoundMood.With);
            Assert.That(with, Has.Count.EqualTo(2));
            foreach (var hound in with)
            {
                Assert.That(hound.Comp.Of, Is.EqualTo(viewer));
                Assert.That(hound.Comp.Leads, Is.True);
                var judged = new MobJudgeHostileEvent(hound, viewer);
                ent.EventBus.RaiseEvent(EventSource.Local, ref judged);
                Assert.That(judged.Verdict, Is.EqualTo(MobVerdict.Ignore));
            }

            Assert.That(hounds.Fed, Is.Zero, "The next to feed them would have less to do.");
            // Out of the door, and away.
            var quarter = ent.GetComponent<WGCathedralLandComponent>(watch.Ground).Plan!.Chapels.First(site => site.Kind == WGCathedralChapelKind.Kennel).Quarter;
            var way = Angle.FromDegrees(90 * quarter).RotateVec(new Vector2(0.5f, -19f));
            watch.Put(viewer, ent.System<SharedTransformSystem>().ToMapCoordinates(kennel.Centre).Position - watch.Centre + way);
        });
        var near = await watch.Until(() => Of(ent, WGHoundMood.With).All(hound => (watch.At(hound) - watch.At(viewer)).Length() < 6f), 40);
        await server.WaitAssertion(() => Assert.That(near, Is.True,
            $"They don't follow: {string.Join("; ", Of(ent, WGHoundMood.With).Select(hound => watch.Doing(hound, viewer)))}."));
    }

    private static List<Entity<WGHoundComponent>> Of(IEntityManager ent, WGHoundMood mood)
    {
        return ent.AllEntities<WGHoundComponent>().Where(hound => hound.Comp.Mood == mood).ToList();
    }
}
