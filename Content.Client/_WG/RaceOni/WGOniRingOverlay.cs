using System.Numerics;
using Content.Shared._WG.RaceOni.Ring;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.RaceOni;

/// <summary>Draws rings on the floor, under everything that stands on it. White while someone waits, gold during a bout.</summary>
public sealed class WGOniRingOverlay : Overlay
{
    private readonly IEntityManager _entities;
    private readonly SharedTransformSystem _transform;

    private static readonly Color Waiting = Color.FromHex("#f0ece2").WithAlpha(0.8f);
    private static readonly Color Live = Color.FromHex("#f2c14e").WithAlpha(0.95f);

    /// <summary>The line is drawn as this many circles, this far apart, in tiles.</summary>
    private const int Strokes = 5;
    private const float Stroke = 0.02f;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public WGOniRingOverlay(IEntityManager entities)
    {
        ZIndex = (int) DrawDepth.FloorObjects;
        _entities = entities;
        _transform = entities.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return;

        var rings = _entities.EntityQueryEnumerator<WGOniRingComponent, TransformComponent>();
        while (rings.MoveNext(out var ring, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;

            var middle = _transform.GetWorldPosition(xform);
            if (!args.WorldAABB.Enlarged(ring.Radius).Contains(middle))
                continue;

            for (var i = 0; i < Strokes; i++)
            {
                args.WorldHandle.DrawCircle(middle, ring.Radius - i * Stroke, ring.Live ? Live : Waiting, filled: false);
            }
        }
    }
}
