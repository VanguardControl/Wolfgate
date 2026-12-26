using System.Linq;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.EngineCompat;
using Content.Shared._Mono.Ships.Components;
using Content.Shared.GameTicking;

namespace Content.Server._WG.Cleanup;

/// <summary>What the sweep says in the log: the hulls a dry run would delete, the ones it keeps, and encounter ships left idle.</summary>
public sealed partial class WGHullSweepSystem
{
    /// <summary>Hulls a dry run would delete, as last judged, and how many entities each holds.</summary>
    private readonly Dictionary<EntityUid, int> _would = new();

    /// <summary>Every hull a dry run has logged, so each is logged once.</summary>
    private readonly HashSet<EntityUid> _listed = new();

    private bool _dryRun;
    private TimeSpan _nextReport;

    /// <summary>Hulls the dry run would delete if it were off, for tests.</summary>
    public IReadOnlyDictionary<EntityUid, int> WouldSweep => _would;

    /// <summary>Turned off, what the dry run listed is judged again at the next pass, not after its wait.</summary>
    private void OnDryRun(bool dryRun)
    {
        _dryRun = dryRun;
        if (dryRun)
            return;

        foreach (var grid in _would.Keys)
        {
            _notBefore.Remove(grid);
        }

        _would.Clear();
        _listed.Clear();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _candidates.Clear();
        _notBefore.Clear();
        _kept.Clear();
        _would.Clear();
        _listed.Clear();
        _adminStays.Clear();
    }

    /// <summary>What a hull is and why it qualifies, for the log.</summary>
    private string Describe(EntityUid grid, int aboard, WGStasisGrid rec)
    {
        var idle = (_timing.CurTime - rec.IdleSince!.Value).TotalMinutes;
        return $"the hull {ToPrettyString(grid)} ({SourceOf(grid)}) at {_transform.GetMapCoordinates(grid)} with {aboard} entities: "
               + $"nobody's, never boarded, asleep with nobody near for {idle:0} minutes and nobody within {_range:0} m";
    }

    /// <summary>Where a hull came from, as far as it says. A grid does not keep the path of its map file.</summary>
    private string SourceOf(EntityUid grid)
    {
        if (Prototype(grid) is { } prototype)
            return $"prototype {prototype.ID}";

        if (TryComp<VesselComponent>(grid, out var vessel))
            return $"vessel {vessel.VesselId}";

        if (TryComp<WGEncounterGridComponent>(grid, out var marker))
            return $"encounter ship {marker.Key}";

        return TryComp<WGGridSplitOriginComponent>(grid, out var origin)
            ? $"broke off {ToPrettyString(origin.Source)}"
            : "source unknown";
    }

    /// <summary>Notes that a hull would go, and logs it the first time.</summary>
    private void NoteDryRun(EntityUid grid, int aboard, WGStasisGrid rec)
    {
        _would[grid] = aboard;
        _notBefore[grid] = _timing.CurTime + JudgeAgainAfter;
        if (_listed.Add(grid))
            Log.Info($"Dry run: would delete {Describe(grid, aboard, rec)}.");
    }

    /// <summary>Every ten minutes: what stayed and why, what a dry run would have deleted, and encounter ships left idle.</summary>
    private void Report(TimeSpan now)
    {
        _lapsed.Clear();
        foreach (var (grid, until) in _notBefore)
        {
            if (now >= until || TerminatingOrDeleted(grid))
                _lapsed.Add(grid);
        }

        foreach (var grid in _lapsed)
        {
            _notBefore.Remove(grid);
        }

        if (now < _nextReport)
            return;

        _nextReport = now + JudgeAgainAfter;
        ReportEncounterShips(now);

        if (_dryRun && _listed.Count > 0)
            ReportDryRun(now);

        if (_kept.Count == 0)
            return;

        Log.Info("Hulls asleep for long that had to stay: "
                 + string.Join("; ", _kept.Select(pair => $"{pair.Value.Hulls} ({pair.Value.Asleep} things asleep) {pair.Key}")));
        _kept.Clear();
    }

    /// <summary>Logs the dry run's total. One that woke again is a hull somebody came back to, which the sweep would have cost them.</summary>
    private void ReportDryRun(TimeSpan now)
    {
        _lapsed.Clear();
        foreach (var grid in _would.Keys)
        {
            if (TerminatingOrDeleted(grid) || !_stasis.Grids.TryGetValue(grid, out var rec) || !IsDue(rec, now))
                _lapsed.Add(grid);
        }

        foreach (var grid in _lapsed)
        {
            _would.Remove(grid);
        }

        var gone = _listed.Count(grid => TerminatingOrDeleted(grid));
        Log.Info($"Dry run: would have deleted {_would.Count} hulls still there, with {_would.Values.Sum()} entities. "
                 + $"Listed so far: {_listed.Count}; no longer due, as after someone came near: {_listed.Count - _would.Count - gone}; deleted by something else: {gone}.");
    }

    /// <summary>Logs how many ships of unfinished encounters stand asleep, how much they hold and how long the longest has.</summary>
    private void ReportEncounterShips(TimeSpan now)
    {
        var ships = 0;
        var entities = 0;
        var longest = TimeSpan.Zero;
        foreach (var (grid, rec) in _stasis.Grids)
        {
            if (rec.State != WGGridStasisState.Paused
                || rec.IdleSince is not { } since
                || TerminatingOrDeleted(grid)
                || !TryComp<WGEncounterGridComponent>(grid, out var marker)
                || !TryComp<WGEncounterComponent>(marker.Encounter, out var encounter)
                || encounter.Resolution != null)
                continue;

            ships++;
            entities += CountAboard(grid);
            if (now - since > longest)
                longest = now - since;
        }

        if (ships > 0)
            Log.Info($"Ships of unfinished encounters asleep with nobody near: {ships}, with {entities} entities, the longest for {longest.TotalMinutes:0} minutes.");
    }

    /// <summary>Everything on a grid and in it.</summary>
    private int CountAboard(EntityUid grid)
    {
        _tree.Clear();
        _tree.Add(grid);
        for (var i = 0; i < _tree.Count; i++)
        {
            var children = Transform(_tree[i]).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                _tree.Add(child);
            }
        }

        return _tree.Count - 1;
    }
}
