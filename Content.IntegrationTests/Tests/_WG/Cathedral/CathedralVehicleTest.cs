#nullable enable
using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.IntegrationTests.Tests._WG.Vehicles;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Cathedral.Rooms;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Damage;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>Visitors in a vehicle whose inside is a map of its own.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralNewsSystem))]
public sealed class CathedralVehicleTest
{
    private const string Vehicle = "WGNpcTargetTestVehicle";

    /// <summary>The Shard's people stay round a vehicle with somebody in it, hunt it for what they do from there, and know them again once they get out.</summary>
    [Test]
    public async Task ACrewIsSeenAndHunted()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var (visitor, _, squad) = await watch.MeetSquad();
        var entMan = server.EntMan;
        var interiors = server.System<VehicleInteriorSystem>();
        var table = server.System<WGTimetableSystem>();
        EntityUid vehicle = default;
        await server.WaitAssertion(() =>
        {
            var at = watch.At(visitor);
            vehicle = entMan.SpawnAttachedTo(Vehicle, new EntityCoordinates(watch.Ground, watch.Centre + at + new Vector2(-1f, 0f)));
            Assert.That(interiors.TryNpcEnter(vehicle, visitor), Is.True, "Test setup: the door doesn't open.");
        });
        Assert.That(await watch.Until(() => entMan.HasComponent<VehicleInteriorOccupantComponent>(visitor), 5), Is.True, "Test setup: they never got in.");

        await PlanetFixture.RunWorldSeconds(pair, 6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Men(squad), Has.Count.EqualTo(WGCathedralTimetable.SquadSize), "They have gone, as if nobody were there.");
            var near = server.System<SharedTransformSystem>().GetMapCoordinates(vehicle).Offset(new Vector2(0f, 6f));
            Assert.That(table.IsUnseen(near), Is.False, "Somebody could come out of nothing beside the vehicle.");
            Assert.That(watch.News.Heard(visitor, WGSuspicion.Shot, WGSuspicion.ShotReach, walls: false), Is.True, "Nobody hears what is done from inside.");
            Assert.That(watch.Men(squad).Select(man => watch.News.Suspicion(man, vehicle)), Has.All.GreaterThanOrEqualTo(WGSuspicion.Hunted), "They don't know it was the vehicle.");
        });

        Assert.That(await watch.Until(() => entMan.GetComponent<DamageableComponent>(vehicle).TotalDamage > 0, 90), Is.True, "They hunt it and never strike.");

        await server.WaitAssertion(() =>
        {
            Assert.That(interiors.TryExitVehicle(vehicle, visitor), Is.True, "Test setup: they can't get out.");
            // They jumped off, and it is far away by the time anybody looks again.
            server.System<WGNoEdgeSystem>().Shift(vehicle, new Vector2(-12f, 0f));
        });
        Assert.That(await watch.Until(() => watch.Men(squad).Any(man => watch.News.Suspicion(man, visitor) >= WGSuspicion.Hunted), 3), Is.True, "Whoever gets out is a stranger to them.");
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGCathedralVisitorComponent>(vehicle), Is.False, "They still mind the empty vehicle."));
        await pair.CleanReturnAsync();
    }

    /// <summary>What is cut gives before the eyes of a crew as it does before anybody's, and it is held against them.</summary>
    [Test]
    public async Task ACrewBreaksAChapel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 5);
        var entMan = server.EntMan;
        var faces = server.System<WGCathedralFacesSystem>();
        var interiors = server.System<VehicleInteriorSystem>();
        WGCathedralChapel chapel = default!;
        WGChapelPart bolt = default!;
        WGCell cell = default!;
        await server.WaitPost(() =>
        {
            faces.Forget();
            cell = entMan.GetComponent<WGCathedralCellsComponent>(watch.Ground).Cells[0];
            chapel = entMan.GetComponent<WGCathedralChapelsComponent>(watch.Ground).Chapels.First(one => one.Kind == WGCathedralChapelKind.Cells);
            bolt = chapel.Parts.First(part => part.Index == cell.Part);
        });
        // Beside its door.
        var visitor = await PlanetFixture.AttachViewer(pair, watch.Ground, cell.Front.Position + Vector2.UnitX);
        await server.WaitAssertion(() =>
        {
            var vehicle = entMan.SpawnAttachedTo(Vehicle, cell.Front);
            Assert.That(interiors.TryNpcEnter(vehicle, visitor), Is.True, "Test setup: the door doesn't open.");
        });
        Assert.That(await watch.Until(() => entMan.HasComponent<VehicleInteriorOccupantComponent>(visitor), 5), Is.True, "Test setup: they never got in.");

        // The last bolt is cut, and the others have gone already.
        await server.WaitPost(() => chapel.Parts.ForEach(part => part.State = part == bolt ? WGPartState.Through : WGPartState.Gone));
        Assert.That(await watch.Until(() => chapel.State == WGChapelState.Broken, 75, penitent: true), Is.True, "Nothing goes before the eyes of a crew.");
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponentOrNull<WGPenitentComponent>(visitor)?.Shunned ?? TimeSpan.Zero, Is.GreaterThan(watch.Now), "Nobody hears who broke it.");
            Assert.That(faces.Worst(), Has.Count.EqualTo(1), "It is held against nobody.");
            faces.Forget();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>One that the Long Road or the edge of the world puts elsewhere drives on from there as fast as it was.</summary>
    [Test]
    public async Task ItDrivesOnFromWhereItIsPut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var rig = await VehicleRigs.Build(pair, facingRight: true);
        await VehicleRigs.Seat(rig);
        await server.WaitPost(() => VehicleRigs.Hold(rig, MoveButtons.Right));
        for (var ticks = 0; ticks < 300 && VehicleRigs.Mover(rig).CurrentSpeed < 3f; ticks++)
        {
            await pair.RunTicksSync(1);
        }

        var back = new Vector2(-6f, 0f);
        var (speed, at) = (0f, Vector2.Zero);
        await server.WaitAssertion(() =>
        {
            (speed, at) = (VehicleRigs.Mover(rig).CurrentSpeed, VehicleRigs.LocalPosition(rig));
            Assert.That(speed, Is.GreaterThanOrEqualTo(3f), "Test setup: it never gets going.");
            server.System<WGNoEdgeSystem>().Shift(rig.Vehicle, back);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(VehicleRigs.Mover(rig).CurrentSpeed, Is.GreaterThanOrEqualTo(speed - 0.1f), "It has stopped.");
            Assert.That(VehicleRigs.LocalPosition(rig).X - at.X - back.X, Is.InRange(0.1f, 2f), "It isn't where it was put.");
        });
        await pair.CleanReturnAsync();
    }
}
