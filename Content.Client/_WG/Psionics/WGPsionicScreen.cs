using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Psionics;

/// <summary>Where on the screen a psionic edge effect or a small panel goes so that it can be seen.</summary>
public static class WGPsionicScreen
{
    /// <summary>
    /// The part of the game view that is on screen, in screen pixels. The view is often drawn larger than its window, and
    /// whatever hugs the edges of <see cref="OverlayDrawArgs.ViewportBounds"/> is cut off then.
    /// </summary>
    public static UIBox2i Seen(in OverlayDrawArgs args)
    {
        return args.ViewportControl is Control control
            ? Seen(args.ViewportBounds, control.GlobalPixelRect)
            : args.ViewportBounds;
    }

    /// <summary>The part of a drawn view that its window shows.</summary>
    public static UIBox2i Seen(UIBox2i view, UIBox2i window)
    {
        return view.Intersection(window) ?? view;
    }

    /// <summary>
    /// The top left corner of a panel at the middle of the area's left side, or just right of the action buttons where
    /// they would be under it. The buttons come from left to right.
    /// </summary>
    public static Vector2 LeftOf(UIBox2 area, Vector2 panel, IEnumerable<UIBox2> buttons, float gap)
    {
        var at = new Vector2(area.Left + gap, MathF.Max(area.Top, area.Center.Y - panel.Y / 2f));
        foreach (var button in buttons)
        {
            if (button.Intersects(UIBox2.FromDimensions(at, panel)))
                at.X = button.Right + gap;
        }

        at.X = MathF.Max(area.Left, MathF.Min(at.X, area.Right - panel.X));
        return at;
    }
}
