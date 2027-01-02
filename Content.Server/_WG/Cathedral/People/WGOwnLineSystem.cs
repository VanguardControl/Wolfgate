using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Sight;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Lattice;
using Content.Shared.Examine;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.People;

/// <summary>On a visitor who walks the line that is kept for them.</summary>
[RegisterComponent, Access(typeof(WGOwnLineSystem))]
public sealed partial class WGInOwnPlaceComponent : Component
{
    /// <summary>Since when they have walked it, and when they were last in their place.</summary>
    [ViewVariables]
    public TimeSpan Since, Last;
}

/// <summary>What it does to a visitor to walk the line that is kept for them, and who can be told apart by those who see it as it is sung.</summary>
public sealed partial class WGOwnLineSystem : EntitySystem
{
    /// <summary>The Drift that a second of it costs.</summary>
    private const float Costs = 0.1f;

    /// <summary>Tiles across and up or down from which it is seen who walks it.</summary>
    private const float Across = 10f, Up = 7f;

    /// <summary>A whole turn of the hand, and how long somebody can be out of their place on the way round.</summary>
    private static readonly TimeSpan Whole = TimeSpan.FromSeconds(WGTimetableLine.Turn), Strays = TimeSpan.FromSeconds(6);

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralHintSystem _hints = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGExchangeSystem _exchange = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGStayedComponent, ExaminedEvent>(OnExamined);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        if (!_world.TryGetGround(out var ground) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        foreach (var (_, mob) in _world.Visitors())
        {
            if (!TryComp<WGCathedralVisitorComponent>(mob, out var visitor) || _table.PlaceOf(mob, now) is not { } place)
                continue;

            var at = _transform.GetWorldPosition(mob) - layer.Centre;
            var off = place.At - at;
            if (!visitor.Quiet && WGTimetableSystem.IsAt(place, at, WGTimetableSystem.OwnPlace) && _chapels.Kept(WGCathedralChapelKind.Kennel))
            {
                Walks(mob, place, now);
                continue;
            }

            if (TryComp<WGInOwnPlaceComponent>(mob, out var was) && now - was.Last > Strays)
                RemComp<WGInOwnPlaceComponent>(mob);

            if (!visitor.Quiet && place.Doing != WGDoing.Home && _sight.IsShut(mob) && Math.Abs(off.X) < Across && Math.Abs(off.Y) < Up && !_hints.Knows(mob, WGCathedralHint.Line)
                && _examine.InRangeUnOccluded(mob, new EntityCoordinates(ground.Value, layer.Centre + place.At), Across + Up))
                _hints.Tell(mob, WGCathedralHint.Line);
        }
    }

    /// <summary>A second in their place. Once they have been all the way round, the song asks them, as it does in their seat.</summary>
    private void Walks(EntityUid mob, WGTimetablePlace place, TimeSpan now)
    {
        if (!EnsureComp<WGInOwnPlaceComponent>(mob, out var walks))
            walks.Since = now;
        walks.Last = now;
        // Indoors there is nobody to be.
        if (place.Doing != WGDoing.Home)
            _drift.Add(mob, Costs, WGDriftFlavour.Unmooring);

        if (now - walks.Since < Whole)
            return;

        walks.Since = now;
        _exchange.Take(mob, "wg-cathedral-kept-round");
    }

    private void OnExamined(Entity<WGStayedComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Name.Length > 0 && _sight.IsShut(args.Examiner))
            args.PushMarkup(Loc.GetString("wg-cathedral-stayed", ("name", FormattedMessage.EscapeText(ent.Comp.Name)), ("entity", ent.Owner)));
    }
}
