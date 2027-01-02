using System.Numerics;
using Content.Client._WG.Psionics.Progression;
using Robust.Client.Graphics;

namespace Content.Client.Shuttles.UI;

public partial class ShuttleNavControl
{
    private const float WgShrineRingSeconds = 4.5f;
    private static readonly Color WgShrineCrest = Color.FromHex("#B9E2F2");

    /// <summary>
    /// The nearest shrine, on any scope an Esper with Sense on looks at and for nobody else: a small light with rings going
    /// out from it as on water, held at the rim on its true bearing while it is out of range.
    /// </summary>
    private void DrawWgShrineLight(DrawingHandleScreen handle, Matrix3x2 worldToView, EntityUid? map)
    {
        var lanterns = EntManager.System<WGPsionicLanternSystem>();
        if (map is not { } on || !lanterns.TryGetLight(on, out var shrine, out var colour))
            return;

        var half = new Vector2(PixelSize.X, PixelSize.Y) / 2f;
        var rim = half - new Vector2(11f * UIScale);
        if (rim.X <= 0f || rim.Y <= 0f)
            return;

        var offset = Vector2.Transform(shrine, worldToView) - half;
        var beyond = (offset / rim).Length();
        var at = half + (beyond > 1f ? offset / beyond : offset);
        var burn = lanterns.Waiting ? 1f : 0.55f;
        var clock = EntManager.System<WGPsionicShrineViewSystem>().Clock;
        var ring = Color.InterpolateBetween(colour, WgShrineCrest, 0.3f);
        for (var i = 0; i < 3; i++)
        {
            var along = clock / WgShrineRingSeconds + i / 3f;
            along -= MathF.Floor(along);
            var fade = (1f - along) * Math.Min(1f, along * 5f);
            handle.DrawCircle(at, (4f + 15f * along) * UIScale, ring.WithAlpha(0.7f * burn * fade), false);
        }

        handle.DrawCircle(at, 7f * UIScale, colour.WithAlpha(0.15f * burn));
        handle.DrawCircle(at, 3.4f * UIScale, colour.WithAlpha(0.8f * burn));
        handle.DrawCircle(at, 1.5f * UIScale, Color.White.WithAlpha(burn));
    }
}
