using Content.Server._NF.Shuttles.Components;
using Content.Server.Station.Components;
using Content.Shared.Station.Components;

namespace Content.Server._NF.CryoSleep;

public sealed partial class CryoSleepSystem
{
    /// <summary>
    /// Reopens the job of a body put away after its player ghosted or respawned out of it, which leaves it no mind to
    /// read the job from. As with a played body, only a job on an anchored station reopens.
    /// </summary>
    private void WgReopenMindlessJob(EntityUid body)
    {
        // Stored already, by a dialog answered after the pod had put it away: its job is open.
        if (_storageMap is { } stored && Transform(body).MapUid == stored)
            return;

        if (!TryComp<PlayerJobComponent>(body, out var job)
            || job.JobPrototype is not { } held
            || job.SpawnStation is not { } station
            || !HasComp<StationJobsComponent>(station)
            || !TryComp<StationDataComponent>(station, out var data))
            return;

        foreach (var grid in data.Grids)
        {
            if (!HasComp<ForceAnchorComponent>(grid))
                continue;

            _stationJobs.TryAdjustJobSlot(station, held, 1, clamp: true);
            return;
        }
    }
}
