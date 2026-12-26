using System.Numerics;
using Robust.Shared.Maths;

namespace Content.Client._WG.WithinReach;

/// <summary>Where the window goes so that it covers no hands, storage windows, action bar or other parts of the HUD.</summary>
public static class WGReachLayout
{
    public const float Gap = 6f;
    public const float MinWidth = 360f;
    public const float MinHeight = 250f;

    private const float TrayWidth = 690f;
    private const float TrayHeight = 280f;
    private const float DrawerWidth = 360f;

    /// <summary>A drawer this high is high enough not to look for a better place.</summary>
    private const float DrawerHeight = 420f;

    /// <summary>Below this height, a narrow window can't spare several lines for the filters and buttons.</summary>
    private const float CompactHeight = 330f;
    private static readonly Vector2 PointerSize = new(392, 470);

    /// <summary>
    /// The size of the window above the hands: centred, as wide as what stands left and right of it leaves, and as high as
    /// what is above it leaves.
    /// </summary>
    /// <param name="area">The part of the screen with the hands.</param>
    /// <param name="bottom">Where the window's lower edge is.</param>
    /// <param name="above">Height of the storage windows that stand on top of it.</param>
    /// <param name="hud">What it may not cover.</param>
    public static Vector2 Tray(UIBox2 area, float bottom, float above, IReadOnlyList<UIBox2> hud)
    {
        var middle = area.Center.X;
        var top = area.Top + Gap + above;

        // What reaches in over the middle can only be kept clear of from below.
        foreach (var part in hud)
        {
            if (part.Right > middle - MinWidth / 2 - Gap && part.Left < middle + MinWidth / 2 + Gap && part.Bottom < bottom - MinHeight)
                top = MathF.Max(top, part.Bottom + Gap + above);
        }

        var height = Math.Clamp(bottom - top, MinHeight, TrayHeight);
        var half = MathF.Min(TrayWidth, area.Width - 2 * Gap) / 2;
        foreach (var part in hud)
        {
            if (part.Bottom <= bottom - height || part.Top >= bottom)
                continue;

            if (part.Center.X < middle)
                half = MathF.Min(half, middle - part.Right - Gap);
            else
                half = MathF.Min(half, part.Left - middle - Gap);
        }

        return new Vector2(MathF.Max(MathF.Min(MinWidth, area.Width), half * 2), height);
    }

    /// <summary>Whether a window of this size has to do with one line each for the filters and the buttons.</summary>
    public static bool IsCompact(Vector2 size)
    {
        return size.Y < CompactHeight && (size.X < 640f || size.Y < 270f);
    }

    /// <summary>
    /// The drawer: at the right edge, or else beside what stands there, or on a small screen at the left. The first of
    /// these with enough height is taken, and if none has it, the highest.
    /// </summary>
    /// <param name="hud">What it may not cover, the hands and the storage windows on them included.</param>
    public static UIBox2 Drawer(UIBox2 area, IReadOnlyList<UIBox2> hud)
    {
        var width = MathF.Min(DrawerWidth, area.Width - 2 * Gap);
        var lefts = new List<float> { area.Right - Gap - width };
        foreach (var part in hud)
        {
            if (part.Center.X > area.Center.X)
                lefts.Add(part.Left - Gap - width);
        }

        // From the right edge inwards.
        lefts.Sort((a, b) => b.CompareTo(a));
        lefts.Add(area.Left + Gap);
        foreach (var part in hud)
        {
            if (part.Center.X <= area.Center.X)
                lefts.Add(part.Right + Gap);
        }

        var enough = MathF.Min(DrawerHeight, area.Height * 0.55f);
        UIBox2? best = null;
        foreach (var left in lefts)
        {
            if (left < area.Left || left + width > area.Right)
                continue;

            var box = Column(area, left, width, hud);
            if (box.Height >= enough)
                return box;

            if (best == null || box.Height > best.Value.Height)
                best = box;
        }

        // Something covers all of the screen. A window is wanted all the same.
        if (best is not { Height: >= MinHeight })
            best = new UIBox2(area.Right - Gap - width, area.Top + Gap, area.Right - Gap, area.Bottom - Gap);
        return best.Value;
    }

    /// <summary>The free height between what stands above and below in a strip of the screen.</summary>
    private static UIBox2 Column(UIBox2 area, float left, float width, IReadOnlyList<UIBox2> hud)
    {
        var top = area.Top + Gap;
        var bottom = area.Bottom - Gap;
        foreach (var part in hud)
        {
            if (part.Right <= left || part.Left >= left + width)
                continue;

            if (part.Center.Y < area.Center.Y)
                top = MathF.Max(top, part.Bottom + Gap);
            else
                bottom = MathF.Min(bottom, part.Top - Gap);
        }

        return new UIBox2(left, top, left + width, MathF.Max(top, bottom));
    }
    /// <summary>Beside the pointer, and all of it on the screen. The spot under the pointer stays in view.</summary>
    public static UIBox2 Pointer(Vector2 pointer, Vector2 screen)
    {
        const float beside = 48f;
        var size = Vector2.Min(PointerSize, screen - new Vector2(2 * Gap));
        var left = pointer.X + beside + size.X <= screen.X - Gap ? pointer.X + beside : pointer.X - beside - size.X;
        var at = new Vector2(left, pointer.Y - size.Y / 3);
        at = Vector2.Max(new Vector2(Gap), Vector2.Min(at, screen - size - new Vector2(Gap)));
        return UIBox2.FromDimensions(at, size);
    }
}
