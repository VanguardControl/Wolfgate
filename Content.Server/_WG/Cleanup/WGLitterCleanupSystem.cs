using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.WorldBudget;
using Content.Shared._WG.Cleanup;
using Content.Shared.GameTicking;
using Content.Shared.Item;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Content.Server._WG.Cleanup;

/// <summary>
/// Deletes the rubbish and the cheap things left lying on floors. Space cleanup only takes what floats in space, so on a
/// floor they stay for the round.
/// </summary>
/// <remarks>
/// Once a minute it looks over every floor, a little a tick, and notes what lies where and since when. What was there at
/// the first look is part of the place and never goes. A player who comes and goes between two looks isn't noticed. By
/// default it only logs what it would delete (<see cref="WGFloorCleanupCVars.LitterDryRun"/>).
/// </remarks>
public sealed partial class WGLitterCleanupSystem : EntitySystem
{
    [Dependency] private CleanupHelperSystem _cleanup = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGWorldBudgetSystem _worldBudget = default!;
    [Dependency] private EntityQuery<ItemComponent> _itemQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private static readonly TimeSpan PassEvery = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ReportEvery = TimeSpan.FromMinutes(10);

    /// <summary>Things looked at between two looks at the clock.</summary>
    private const int Batch = 64;

    /// <summary>Most things deleted in one tick.</summary>
    private const int DeletedPerTick = 10;

    /// <summary>Metres a thing has to be away from its spot to have been moved.</summary>
    private const float MovedBy = 0.1f;

    /// <summary>How a loose thing came to lie where it is.</summary>
    private enum Origin : byte
    {
        /// <summary>It lay there when the floor was first looked at.</summary>
        Placed,
        /// <summary>It was made there, such as a spent casing or a snack's wrapper.</summary>
        Made,
        /// <summary>Somebody left it there.</summary>
        Dropped,
    }

    private struct Lying
    {
        public EntityUid Floor;
        public Vector2 Spot;
        public Origin Origin;
        public TimeSpan Since;
        /// <summary>When somebody was last near.</summary>
        public TimeSpan Alone;
        /// <summary>For one that had to stay: when it is looked at again.</summary>
        public TimeSpan NotBefore;
        /// <summary>Whether a dry run has counted it.</summary>
        public bool Counted;
        public uint Pass;
    }

    private readonly Dictionary<EntityUid, Lying> _lying = new();
    private readonly Dictionary<EntityUid, GameTick> _lookedAt = new();
    private readonly Queue<EntityUid> _due = new();
    private readonly WGCleanupTally _taken = new();
    private readonly WGCleanupTally _left = new();

    /// <summary>The floors still to look at in this pass.</summary>
    private readonly Stack<EntityUid> _floors = new();

    /// <summary>The floor being looked at, what stood and lay on it when it came up, and how far the look has got.</summary>
    private readonly List<EntityUid> _children = new();
    private EntityUid _floor;
    private GameTick _lastLook;
    private bool _firstLook;
    private int _nextChild;

    private bool _walking;
    private uint _pass;
    private TimeSpan _nextPass;
    private TimeSpan _nextReport;
    private float _minutes;
    private float _range;
    private float _value;
    private float _budget;
    private bool _dryRun;

    /// <summary>Things deleted since the server started, for tests and tuning.</summary>
    public int Taken { get; private set; }

    /// <summary>Things a dry run would have deleted since the server started.</summary>
    public int WouldTake { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGFloorCleanupCVars.LitterMinutes, value => _minutes = value, true);
        Subs.CVar(_cfg, WGFloorCleanupCVars.LitterRange, value => _range = value, true);
        Subs.CVar(_cfg, WGFloorCleanupCVars.LitterValue, value => _value = value, true);
        Subs.CVar(_cfg, WGFloorCleanupCVars.LitterBudgetMs, value => _budget = value, true);
        Subs.CVar(_cfg, WGFloorCleanupCVars.LitterDryRun, OnDryRun, true);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    /// <summary>Starts looking over the floors on the next update; for tests and admins.</summary>
    public void PassNow()
    {
        _nextPass = TimeSpan.Zero;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        Forget();
        _taken.Clear();
        _left.Clear();
    }

    /// <summary>What was counted until now is logged for what it was.</summary>
    private void OnDryRun(bool dryRun)
    {
        if (dryRun != _dryRun)
            ReportTaken();

        _dryRun = dryRun;
    }

    private void Forget()
    {
        _lying.Clear();
        _lookedAt.Clear();
        _due.Clear();
        _floors.Clear();
        _children.Clear();
        _nextChild = 0;
        _walking = false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!(_minutes > 0f))
        {
            if (_lookedAt.Count > 0)
                Forget();

            return;
        }

        var now = _timing.CurTime;
        var start = Stopwatch.GetTimestamp();
        var budget = TimeSpan.FromMilliseconds(Math.Max(_budget, 0.05f));
        for (var deleted = 0; _due.Count > 0;)
        {
            if (Judge(_due.Dequeue(), now))
                deleted++;

            if (deleted >= DeletedPerTick || Stopwatch.GetElapsedTime(start) >= budget)
                return;
        }

        if (_walking)
        {
            if (!StepWalk(start, budget, now))
                return;

            _walking = false;
            EndPass();
        }
        else if (now >= _nextPass)
        {
            _nextPass = now + PassEvery;
            Report(now);
            BeginPass();
        }
    }

    private void BeginPass()
    {
        _pass++;
        _walking = true;
        _floors.Clear();
        _children.Clear();
        _nextChild = 0;

        // The sleeping ones too, as what was there at the first look has to be known from everything that comes later.
        var grids = AllEntityQuery<MapGridComponent>();
        while (grids.MoveNext(out var uid, out _))
        {
            _floors.Push(uid);
        }
    }

    /// <summary>Forgets what no longer lies on a floor that was looked at.</summary>
    private void EndPass()
    {
        foreach (var uid in _lying.Where(pair => pair.Value.Pass != _pass).Select(pair => pair.Key).ToList())
        {
            _lying.Remove(uid);
        }

        foreach (var floor in _lookedAt.Keys.Where(floor => Deleted(floor)).ToList())
        {
            _lookedAt.Remove(floor);
        }
    }

    /// <summary>Looks at loose things until the time is up. True once every floor has been looked over.</summary>
    private bool StepWalk(long start, TimeSpan budget, TimeSpan now)
    {
        while (true)
        {
            if (_nextChild >= _children.Count && !NextFloor())
                return true;

            var end = Math.Min(_nextChild + Batch, _children.Count);
            for (; _nextChild < end; _nextChild++)
            {
                var uid = _children[_nextChild];
                // Most of what is on a floor is bolted down. One picked up since the floor came up is looked at when it lies again.
                if (_xformQuery.TryComp(uid, out var xform) && !xform.Anchored && xform.ParentUid == _floor && _itemQuery.HasComp(uid))
                    Look(uid, xform, now);
            }

            if (Stopwatch.GetElapsedTime(start) >= budget)
                return false;
        }
    }

    /// <summary>Takes up the next floor litter may be taken off. False once there is none.</summary>
    private bool NextFloor()
    {
        _children.Clear();
        _nextChild = 0;
        while (_floors.TryPop(out var floor))
        {
            // Once it is nobody's again, its first look comes again too: what lies there then is part of the place.
            if (TerminatingOrDeleted(floor) || !IsPublic(floor))
            {
                _lookedAt.Remove(floor);
                continue;
            }

            _floor = floor;
            _firstLook = !_lookedAt.TryGetValue(floor, out _lastLook);
            _lookedAt[floor] = _timing.CurTick;
            var children = _xformQuery.GetComponent(floor).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                _children.Add(child);
            }

            return true;
        }

        return false;
    }

    /// <summary>Notes where a thing lies and since when, and lists it once it has lain there for long enough.</summary>
    private void Look(EntityUid uid, TransformComponent xform, TimeSpan now)
    {
        ref var item = ref CollectionsMarshal.GetValueRefOrAddDefault(_lying, uid, out var known);
        var spot = xform.LocalPosition;
        if (!known || item.Floor != _floor)
        {
            item = new Lying { Floor = _floor, Origin = OriginOf(uid) };
            Restart(ref item, spot, now);
            return;
        }

        if (HasMoved(item, spot))
        {
            // What is part of the place may just have been knocked about.
            if (item.Origin == Origin.Made)
                item.Origin = Origin.Dropped;

            Restart(ref item, spot, now);
            return;
        }

        item.Pass = _pass;
        if (item.Origin == Origin.Placed || _metaQuery.GetComponent(uid).EntityPaused)
            return;

        if (item.Origin == Origin.Dropped && _cleanup.WGNearestPlayerDistance(xform.Coordinates) <= _range)
            item.Alone = now;

        if (HasLain(item, now) && now >= item.NotBefore)
            _due.Enqueue(uid);
    }

    /// <summary>Whether a thing has lain in its spot for long enough, which takes less time while the server is busy.</summary>
    private bool HasLain(in Lying item, TimeSpan now)
    {
        return (now - item.Since).TotalMinutes >= _minutes * _worldBudget.WaitShare;
    }

    private static bool HasMoved(in Lying item, Vector2 spot)
    {
        return Vector2.DistanceSquared(item.Spot, spot) > MovedBy * MovedBy;
    }

    private Origin OriginOf(EntityUid uid)
    {
        if (_firstLook)
            return Origin.Placed;

        return _metaQuery.GetComponent(uid).CreationTick >= _lastLook ? Origin.Made : Origin.Dropped;
    }

    private void Restart(ref Lying item, Vector2 spot, TimeSpan now)
    {
        item.Spot = spot;
        item.Since = now;
        item.Alone = now;
        item.NotBefore = TimeSpan.Zero;
        item.Counted = false;
        item.Pass = _pass;
    }

    /// <summary>Deletes a thing that has lain for long enough, unless it has to stay. Whether it did.</summary>
    private bool Judge(EntityUid uid, TimeSpan now)
    {
        // Since it was listed it may have been picked up or moved, its floor may have become somebody's, or the wait longer.
        if (TerminatingOrDeleted(uid)
            || Paused(uid)
            || !_lying.TryGetValue(uid, out var item)
            || !HasLain(item, now)
            || !IsPublic(item.Floor)
            || !LiesLoose(uid, item.Floor)
            || HasMoved(item, Transform(uid).LocalPosition)
            || _cleanup.WGIsAnyoneNear(Transform(uid).Coordinates, _range))
            return false;

        var wait = TimeSpan.FromMinutes(_minutes * _worldBudget.WaitShare);
        item.NotBefore = now + wait;
        var sort = Sort(uid, item);
        if (sort == Litter.None)
        {
            _left.Add(Prototype(uid)?.ID);
        }
        else if (sort == Litter.Cheap && now - item.Alone < wait)
        {
            item.NotBefore = item.Alone + wait;
        }
        else if (!_dryRun)
        {
            Taken++;
            _taken.Add(Prototype(uid)?.ID);
            _lying.Remove(uid);
            QueueDel(uid);
            return true;
        }
        else if (!item.Counted)
        {
            WouldTake++;
            _taken.Add(Prototype(uid)?.ID);
            item.Counted = true;
        }

        _lying[uid] = item;
        return false;
    }

    /// <summary>Every ten minutes: what was deleted or would have been, and what had to stay.</summary>
    private void Report(TimeSpan now)
    {
        if (now < _nextReport)
            return;

        _nextReport = now + ReportEvery;
        ReportTaken();
        if (_left.Total > 0)
            Log.Info($"Left lying, as no rule lets them go: {_left}.");

        _left.Clear();
    }

    private void ReportTaken()
    {
        if (_taken.Total > 0)
        {
            Log.Info($"{(_dryRun ? "Dry run: would have deleted" : "Deleted")} {_taken.Total} of the {_lying.Count} things lying " +
                     $"on {_lookedAt.Count} floors since the last report: {_taken}.");
        }

        _taken.Clear();
    }
}
