using System.Diagnostics;
using Content.Server._WG.Performance;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>A shipyard hull that is being made into a wreck, on a paused map of its own where nobody sees it.</summary>
public sealed class WGWreckInMaking
{
    internal WGGridLoad? Load;

    /// <summary>What hasn't been looked at yet for whether it stays. Null until the hull is loaded.</summary>
    internal Queue<EntityUid>? Left;

    /// <summary>The hull, and where her helms and lamps were.</summary>
    public Entity<MapGridComponent> Ship { get; internal set; }
    public readonly List<EntityCoordinates> Helms = new();
    public readonly List<(EntityCoordinates At, Angle Turn)> Lamps = new();

    /// <summary>She is stripped and can be put down, or there is no such hull.</summary>
    public bool Ready { get; internal set; }
    public bool Failed { get; internal set; }

    /// <summary>She was given up while she was loading.</summary>
    internal bool Unwanted;
}

/// <summary>Loads and strips hulls a little each tick. In one go a large one holds the server up for a second or more.</summary>
public sealed partial class WGMirrorDockSystem
{
    /// <summary>Milliseconds a tick may spend on stripping. At least one thing aboard is always looked at.</summary>
    private const double StripMs = 2;

    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private WGGridLoadSystem _loads = default!;

    private readonly List<WGWreckInMaking> _making = new();
    private readonly Stopwatch _spent = new();

    /// <summary>Begins to make a wreck of a hull, or of a dinghy in place of one that is too big or that nobody sells.</summary>
    public WGWreckInMaking Begin(ProtoId<VesselPrototype> hull)
    {
        var wreck = new WGWreckInMaking { Load = Order(hull) ?? Order(Dinghy) };
        wreck.Failed = wreck.Load == null;
        _making.Add(wreck);
        return wreck;
    }

    /// <summary>Gives up a wreck that isn't wanted any more. Half a hull can't be deleted, so one that still loads goes once it is whole.</summary>
    public void Drop(WGWreckInMaking wreck)
    {
        wreck.Unwanted = true;
        if (wreck.Load is not { Finished: false })
            Discard(wreck);
    }

    /// <summary>Deletes what there is of a wreck, a little each tick.</summary>
    private void Discard(WGWreckInMaking wreck)
    {
        if (wreck.Load?.Grid is { } grid)
            _deletes.QueueDel(grid);
        Close(wreck);
        wreck.Failed = true;
    }

    /// <summary>Takes away the map a wreck was made on.</summary>
    private void Close(WGWreckInMaking wreck)
    {
        if (wreck.Load is { } load)
            _loads.Abort(load);
        wreck.Load = null;
    }

    private WGGridLoad? Order(ProtoId<VesselPrototype> hull)
    {
        return _proto.TryIndex(hull, out var vessel) && vessel.ShuttlePath != default
            ? _loads.Begin(hull.Id, WGGridFileReader.ReadAsync(_resources, vessel.ShuttlePath), mapInit: false)
            : null;
    }

    private void Make()
    {
        if (_making.Count == 0)
            return;

        _spent.Restart();
        foreach (var wreck in _making)
        {
            Make(wreck);
        }

        _making.RemoveAll(wreck => wreck.Ready || wreck.Failed);
    }

    private void Make(WGWreckInMaking wreck)
    {
        if (wreck.Failed || wreck.Load is not { Finished: true } load)
            return;

        if (wreck.Unwanted)
        {
            Discard(wreck);
            return;
        }

        if (wreck.Left == null)
        {
            if (load.Grid is { } grid && TryComp<MapGridComponent>(grid, out var plates) && Fits(plates))
            {
                wreck.Ship = (grid, plates);
                Unship(wreck.Ship);
                wreck.Left = new Queue<EntityUid>(Children(grid));
                return;
            }

            Discard(wreck);
            wreck.Load = load.Source == Dinghy.Id ? null : Order(Dinghy);
            wreck.Failed = wreck.Load == null;
            return;
        }

        while (wreck.Left.TryDequeue(out var thing))
        {
            if (!TerminatingOrDeleted(thing))
                Strip(thing, wreck);
            if (_spent.Elapsed.TotalMilliseconds >= StripMs)
                return;
        }

        wreck.Ready = true;
    }

    private static bool Fits(MapGridComponent hull) => hull.LocalAABB is { Width: <= Widest, Height: <= Widest };
}
