using Content.Server.Pointing.Components;
using Robust.Shared.Map;

namespace Content.Server.Pointing.EntitySystems;

internal sealed partial class PointingSystem
{
    /// <summary>Has somebody nobody plays point at a place, as a player does and for as long.</summary>
    public void PointAt(EntityUid pointer, EntityCoordinates at)
    {
        var place = _transform.ToMapCoordinates(at);
        _rotateToFaceSystem.TryFaceCoordinates(pointer, place.Position);
        var arrow = SpawnAttachedTo("PointingArrow", at);
        if (!TryComp<PointingArrowComponent>(arrow, out var pointing))
            return;

        pointing.StartPosition = _transform.ToCoordinates((arrow, Transform(arrow)), _transform.GetMapCoordinates(pointer)).Position;
        pointing.EndTime = _gameTiming.CurTime + PointDuration;
        Dirty(arrow, pointing);
    }
}
