using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Planets;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Rooms;
using Content.Shared._WG.Planets;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>Keeps every visitor told of what kind of place they are in, and of which part of the song is theirs.</summary>
public sealed partial class WGCathedralPlaceSystem : EntitySystem
{
    /// <summary>Tiles from its middle that a chapel's part is heard, and from a road's middle that whoever walks it is.</summary>
    private const float ChapelReach = 20f;
    private const int RoadReach = 5;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private readonly HashSet<EntityUid> _here = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = WGCathedralTurns.Next(_timing.CurTime, LookEvery);
        _here.Clear();
        foreach (var (_, mob) in _world.Visitors())
        {
            _here.Add(mob);
            if (!TryComp<WGCathedralPlaceComponent>(mob, out var place))
            {
                place = AddComp<WGCathedralPlaceComponent>(mob);
                place.Part = _world.Belongs(mob) ? null : Fewest();
                Dirty(mob, place);
            }

            var (kind, index) = Where(mob);
            var kept = HasComp<WGNamelessComponent>(mob) ? string.Empty : CompOrNull<WGPlaceKeptComponent>(mob)?.Name ?? string.Empty;
            if (place.Place == kind && place.Index == index && place.Kept == kept)
                continue;

            place.Place = kind;
            place.Index = index;
            place.Kept = kept;
            Dirty(mob, place);
        }

        var gone = EntityQueryEnumerator<WGCathedralPlaceComponent>();
        while (gone.MoveNext(out var uid, out _))
        {
            if (!_here.Contains(uid))
                RemCompDeferred<WGCathedralPlaceComponent>(uid);
        }
    }

    /// <summary>The part the fewest others are missing, so that two who came together lack different ones.</summary>
    private WGSongPart Fewest()
    {
        Span<int> have = stackalloc int[4];
        var places = EntityQueryEnumerator<WGCathedralPlaceComponent>();
        while (places.MoveNext(out _, out var place))
        {
            if (place.Part is { } part)
                have[(int) part]++;
        }

        // The tenors have the first tune: whoever comes alone hears the hole soonest.
        var best = WGSongPart.Tenor;
        foreach (var part in Enum.GetValues<WGSongPart>())
        {
            if (have[(int) part] < have[(int) best])
                best = part;
        }

        return best;
    }

    /// <summary>What kind of place somebody is in, and which chapel or floor.</summary>
    public (WGCathedralPlace Place, int Index) Where(EntityUid mob)
    {
        var xform = Transform(mob);
        if (!TryComp<WGCathedralLayerComponent>(xform.MapUid, out var layer))
            return (WGCathedralPlace.Fields, 0);

        if (layer.Under)
            return (WGCathedralPlace.Crypts, 0);

        if (!layer.Ground)
        {
            var floor = TryComp<WGPlanetLayerComponent>(xform.MapUid, out var level) && TryGetEntity(level.Network, out var network)
                && TryComp<WGPlanetNetworkComponent>(network, out var net) ? net.Layers.IndexOf(xform.MapUid.Value) : 1;
            return (WGCathedralPlace.Steeple, floor);
        }

        if (CompOrNull<WGCathedralLandComponent>(xform.MapUid)?.Plan is not { } plan)
            return (WGCathedralPlace.Fields, 0);

        var at = _transform.GetWorldPosition(xform) - layer.Centre;
        return Where(plan, at);
    }

    /// <summary>The same for a spot on the ground, in tiles from the middle of the church.</summary>
    public static (WGCathedralPlace Place, int Index) Where(WGCathedralPlan plan, Vector2 at)
    {
        var tile = new Vector2i((int) MathF.Round(at.X), (int) MathF.Round(at.Y));
        if (plan.Church.Contains(tile))
            return (WGCathedralPlace.Church, 0);

        if (plan.Cells.TryGetValue(tile, out var ground) && ground is WGCathedralCell.Marsh or WGCathedralCell.Reeds or WGCathedralCell.Bridge)
            return (WGCathedralPlace.Marsh, 0);

        foreach (var chapel in plan.Chapels)
        {
            if ((at - chapel.Centre).Length() < ChapelReach)
                return (WGCathedralPlace.Chapel, chapel.Road);
        }

        foreach (var site in plan.Sites)
        {
            if (!site.Bounds.Contains(tile))
                continue;

            switch (site.Kind)
            {
                case WGCathedralSiteKind.Village:
                    return (WGCathedralPlace.Village, 0);
                case WGCathedralSiteKind.Yard:
                    return (WGCathedralPlace.Yard, 0);
                case WGCathedralSiteKind.Hut:
                    return (WGCathedralPlace.Marsh, 0);
            }
        }

        for (var step = 0; step <= RoadReach; step += RoadReach)
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            if (plan.Cells.TryGetValue(tile + new Vector2i(x, y) * step, out var cell) && cell == WGCathedralCell.Road)
                return (WGCathedralPlace.Road, 0);
        }

        return (WGCathedralPlace.Fields, 0);
    }
}
