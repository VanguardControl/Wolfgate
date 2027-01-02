using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Lattice;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>Where the song doesn't carry. Of all the laws only the bell is left there: nothing is answered or done again, and a die is only a die.</summary>
public sealed partial class WGCathedralQuietSystem : EntitySystem
{
    /// <summary>Tiles round a working relay that it keeps quiet, and the noise the world hears from it every second.</summary>
    public const float Relay = 30f;
    private const float Noise = 5f;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralProcessionSystem _procession = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private readonly List<(EntityUid Map, Vector2 At)> _relays = new();

    /// <summary>The torn chapel and the hut in the marsh, and the rooms in the crypts where somebody hides, of the plan they were read from.</summary>
    private readonly List<Box2i> _plain = new(), _hides = new();
    private WGCathedralPlan? _plan;
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent((ref WGLeftToChanceEvent args) => args.Free |= IsQuiet(args.Thing));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        _relays.Clear();
        var relays = EntityQueryEnumerator<WGLatticeRelayComponent, WGLatticeAnchorComponent, TransformComponent>();
        while (relays.MoveNext(out _, out _, out var anchor, out var xform))
        {
            if (!anchor.Active || xform.MapUid is not { } map || !TryComp<WGCathedralLayerComponent>(map, out var layer))
                continue;

            var at = _transform.GetWorldPosition(xform);
            _relays.Add((map, at));
            if (layer.Ground)
                _garrison.Noise(at, Noise);
        }
    }

    /// <summary>Whether the song doesn't carry to somebody or something.</summary>
    public bool IsQuiet(EntityUid uid) => _procession.Covers(uid) || IsPlain(uid);

    /// <summary>Whether it doesn't for another reason than the Sultan's hymn: there the Coda is as it is anywhere.</summary>
    public bool IsPlain(EntityUid uid)
    {
        var xform = Transform(uid);
        // A crew's own ship is its own ground, for as long as it is steadied.
        if (xform.GridUid is { } grid && grid != xform.MapUid && CompOrNull<WGLatticeShelterComponent>(grid)?.StopsTaking == true)
            return true;

        return xform.MapUid is { } map && IsPlain(map, _transform.GetWorldPosition(xform));
    }

    /// <summary>Whether the song doesn't carry to a place on one of the Shard's levels, whoever is there.</summary>
    public bool IsQuiet(EntityUid map, Vector2 at) => _procession.Covers(new MapCoordinates(at, Transform(map).MapID)) || IsPlain(map, at);

    private bool IsPlain(EntityUid map, Vector2 at)
    {
        if (!TryComp<WGCathedralLayerComponent>(map, out var layer) || layer.Still)
            return true;

        foreach (var relay in _relays)
        {
            if (relay.Map == map && (relay.At - at).LengthSquared() <= Relay * Relay)
                return true;
        }

        if (!_world.TryGetGround(out var ground) || ground.Value.Comp.Plan is not { } plan)
            return false;

        if (_plan != plan)
        {
            _plan = plan;
            _plain.Clear();
            _hides.Clear();
            _plain.AddRange(plan.Sites.Where(site => site.Kind is WGCathedralSiteKind.Torn or WGCathedralSiteKind.Hut).Select(site => site.Bounds));
            _hides.AddRange(plan.CryptSites.Where(site => site.Kind == WGCathedralSiteKind.Hide).Select(site => site.Bounds));
        }

        var tile = at.Floored() - ground.Value.Comp.Origin;
        if (map == ground.Value.Comp.Below)
            return Within(_hides, tile);

        return map == ground.Value.Owner
               && (plan.Cells.GetValueOrDefault(tile) is WGCathedralCell.Marsh or WGCathedralCell.Reeds or WGCathedralCell.Bridge || Within(_plain, tile));
    }

    private static bool Within(List<Box2i> places, Vector2i tile)
    {
        foreach (var place in places)
        {
            if (place.Contains(tile))
                return true;
        }

        return false;
    }
}
