#nullable enable
using Content.Server._NF.CryoSleep;
using Content.Server._NF.Shuttles.Components;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Roles;

/// <summary>A body its player has left still gives its job back when it is put into cryosleep (report 2626).</summary>
[TestFixture]
[TestOf(typeof(CryoSleepSystem))]
public sealed class MindlessCryoJobTest
{
    private const string Job = "MMCLiason";

    [Test]
    public async Task AbandonedBodyReopensItsJob()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var jobs = entMan.System<StationJobsSystem>();
            EntityUid grid = map.Grid;
            entMan.EnsureComponent<ForceAnchorComponent>(grid);
            var station = entMan.Spawn(null, MapCoordinates.Nullspace);
            entMan.EnsureComponent<StationDataComponent>(station);
            entMan.EnsureComponent<StationJobsComponent>(station);
            entMan.System<StationSystem>().AddGridToStation(station, grid);
            Assert.That(jobs.TrySetJobSlot(station, Job, 0, createSlot: true), Is.True);

            var pod = entMan.SpawnAttachedTo("MachineCryoSleepPod", map.GridCoords);
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var held = entMan.EnsureComponent<PlayerJobComponent>(body);
            held.JobPrototype = Job;
            held.SpawnStation = station;

            entMan.System<CryoSleepSystem>().CryoStoreBody(body, pod);

            Assert.That(jobs.TryGetJobSlot(station, Job, out var open), Is.True);
            Assert.That(open, Is.EqualTo(1), "The job of a body without a mind did not reopen.");

            entMan.DeleteEntity(body);
            entMan.DeleteEntity(pod);
            entMan.DeleteEntity(station);
        });

        await pair.CleanReturnAsync();
    }
}
