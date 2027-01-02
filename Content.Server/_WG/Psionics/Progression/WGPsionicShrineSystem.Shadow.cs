using Content.Server._WG.Psionics.Anomaly;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Undertow;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Progression;

/// <summary>Now and then, while an Esper is at a shrine with Sense on, the sector's own anomaly goes by underneath it.</summary>
public sealed partial class WGPsionicShrineSystem
{
    [Dependency] private WGFieldAnomalySystem _anomaly = default!;

    private const float ShadowInterval = 1f;

    /// <summary>How near a shrine an Esper counts as visiting it, in tiles.</summary>
    private const float VisitRange = 8f;

    /// <summary>Somebody back sooner than this is still on the same visit.</summary>
    private static readonly TimeSpan VisitRest = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan ShadowSoonest = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShadowLatest = TimeSpan.FromSeconds(15);

    /// <summary>When each Esper was last at each shrine.</summary>
    private readonly Dictionary<(EntityUid Esper, EntityUid Shrine), TimeSpan> _visits = new();

    /// <summary>The shrines the anomaly is due under, and when.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _shadows = new();

    /// <summary>The shrines somebody is at now, and whether any of them has a trial or a choice in front of them.</summary>
    private readonly Dictionary<EntityUid, bool> _visited = new();

    private float _shadowTimer;

    private void UpdateShadows(float frameTime)
    {
        _shadowTimer += frameTime;
        if (_shadowTimer < ShadowInterval)
            return;

        _shadowTimer = 0f;
        _visited.Clear();
        var now = _timing.CurTime;
        var chance = Math.Clamp(_cfg.GetCVar(WGPsionicsCVars.ShrineAnomalyChance), 0f, 1f);
        var looking = EntityQueryEnumerator<WGPsionicLookingComponent, TransformComponent>();
        while (looking.MoveNext(out var uid, out _, out var xform))
        {
            if (Visiting(xform) is not { } shrine)
                continue;

            _visited[shrine] = _visited.GetValueOrDefault(shrine) || _open.ContainsKey(uid);
            var visit = (uid, shrine);
            if ((!_visits.TryGetValue(visit, out var last) || now - last > VisitRest) && _random.Prob(chance))
                _shadows.TryAdd(shrine, now + _random.Next(ShadowSoonest, ShadowLatest));
            _visits[visit] = now;
        }

        foreach (var (shrine, busy) in _visited)
        {
            if (busy || !_shadows.TryGetValue(shrine, out var due) || now < due)
                continue;

            _shadows.Remove(shrine);
            _anomaly.TryPassUnder(_transform.GetMapCoordinates(shrine));
        }
    }

    /// <summary>The shrine somebody is at, if they are at one.</summary>
    private EntityUid? Visiting(TransformComponent xform)
    {
        var here = _transform.GetMapCoordinates(xform);
        foreach (var (shrine, at, _) in _waters)
        {
            if (at.MapId == here.MapId && (at.Position - here.Position).LengthSquared() <= VisitRange * VisitRange && !TerminatingOrDeleted(shrine))
                return shrine;
        }

        return null;
    }

    /// <summary>The shrine nearest a place on its map.</summary>
    public EntityUid? NearestTo(MapCoordinates place)
    {
        EntityUid? found = null;
        var nearest = float.MaxValue;
        var shrines = EntityQueryEnumerator<WGPsionicShrineComponent, TransformComponent>();
        while (shrines.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != place.MapId)
                continue;

            var distance = (_transform.GetWorldPosition(xform) - place.Position).LengthSquared();
            if (distance >= nearest)
                continue;

            nearest = distance;
            found = uid;
        }

        return found;
    }
}
