using Content.Server._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Gravity;
using Robust.Shared.Map;

namespace Content.Server._WG.Psionics.Progression;

/// <summary>The water a shrine floats on: it bears up whoever is looking into the Undertow, and nobody else.</summary>
public sealed partial class WGPsionicShrineSystem
{
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private WGPsionicUndertowSystem _undertow = default!;

    private const float WaterInterval = 0.2f;

    private readonly List<(EntityUid Shrine, MapCoordinates At, float Water)> _waters = new();
    private readonly List<EntityUid> _dropped = new();
    private float _waterTimer;

    private void UpdateWater(float frameTime)
    {
        _waterTimer += frameTime;
        if (_waterTimer < WaterInterval)
            return;

        _waterTimer = 0f;
        _waters.Clear();
        var shrines = EntityQueryEnumerator<WGPsionicShrineComponent, TransformComponent>();
        while (shrines.MoveNext(out var uid, out var shrine, out var xform))
        {
            if (xform.MapID != MapId.Nullspace)
                _waters.Add((uid, _transform.GetMapCoordinates(xform), shrine.Water));
        }

        var looking = EntityQueryEnumerator<WGPsionicLookingComponent, TransformComponent>();
        while (looking.MoveNext(out var uid, out _, out var xform))
        {
            if (!HasComp<WGPsionicAfloatComponent>(uid) && OnWater(xform))
                AddComp<WGPsionicAfloatComponent>(uid);
        }

        _dropped.Clear();
        var afloat = EntityQueryEnumerator<WGPsionicAfloatComponent, TransformComponent>();
        while (afloat.MoveNext(out var uid, out _, out var xform))
        {
            if (!_undertow.IsLooking(uid) || !OnWater(xform))
                _dropped.Add(uid);
        }

        foreach (var uid in _dropped)
        {
            RemComp<WGPsionicAfloatComponent>(uid);
            _gravity.RefreshWeightless(uid);
        }
    }

    /// <summary>Whether there is a shrine's water under someone, and no floor.</summary>
    private bool OnWater(TransformComponent xform)
    {
        if (xform.GridUid != null)
            return false;

        var here = _transform.GetMapCoordinates(xform);
        foreach (var (_, at, water) in _waters)
        {
            if (at.MapId == here.MapId && (at.Position - here.Position).LengthSquared() <= water * water)
                return true;
        }

        return false;
    }
}
