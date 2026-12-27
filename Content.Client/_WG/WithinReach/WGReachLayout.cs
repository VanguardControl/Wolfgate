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
    /// The window above the hands. It stands over the storage windows that are open there, in the middle and as wide as
    /// what is left and right of it leaves. Without the height for that it stands beside them.
    /// </summary>
    /// <param name="area">The part of the screen with the hands.</param>
    /// <param name="hands">The upper edge of the hands.</param>
    /// <param name="storages">The storage windows on the hands.</param>
    /// <param name="hud">What else it may not cover.</param>
    public static UIBox2 Tray(UIBox2 area, float hands, IReadOnlyList<UIBox2> storages, IReadOnlyList<UIBox2> hud)
    {
        var floor = hands - Gap;
        var bottom = floor;
        foreach (var storage in storages)
        {
            bottom = MathF.Min(bottom, storage.Top - Gap);
        }

        if (InTheMiddle(area, bottom, hud) is { } above)
            return above;

        if (Beside(area, floor, storages, hud) is { } beside)
            return beside;

        // No room anywhere. The hands and the bags stay clear, and the rest of the HUD doesn't.
        var width = MathF.Min(MinWidth, area.Width);
        var left = area.Center.X - width / 2;
        return new UIBox2(left, MathF.Max(area.Top, bottom - MinHeight), left + width, bottom);
    }

    /// <summary>
    /// The window above the hands, moved off the storage windows that float on the screen: beside those in its way, or else
    /// over them. If there is no such place it stays where it would be without them.
    /// </summary>
    public static UIBox2 Tray(UIBox2 area, float hands, IReadOnlyList<UIBox2> storages, IReadOnlyList<UIBox2> floating,
        IReadOnlyList<UIBox2> hud)
    {
        var home = Tray(area, hands, storages, hud);
        var box = home;
        var inTheWay = new List<UIBox2>(storages);

        // A new place can be in the way of the next window, so each of them gets its turn.
        for (var i = 0; i <= floating.Count; i++)
        {
            var before = inTheWay.Count;
            var bottom = hands - Gap;
            foreach (var window in floating)
            {
                if (Overlap(box, window) && !inTheWay.Contains(window))
                    inTheWay.Add(window);
            }

            if (inTheWay.Count == before)
                return Overlaps(box, floating) ? home : box;

            foreach (var window in inTheWay)
            {
                bottom = MathF.Min(bottom, window.Top - Gap);
            }

            if ((Beside(area, hands - Gap, inTheWay, hud) ?? InTheMiddle(area, bottom, hud)) is not { } next)
                return home;

            box = next;
        }

        return Overlaps(box, floating) ? home : box;
    }

    public static bool Overlap(UIBox2 a, UIBox2 b)
    {
        return a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;
    }

    private static bool Overlaps(UIBox2 box, IReadOnlyList<UIBox2> others)
    {
        foreach (var other in others)
        {
            if (Overlap(box, other))
                return true;
        }

        return false;
    }

    private static UIBox2? InTheMiddle(UIBox2 area, float bottom, IReadOnlyList<UIBox2> hud)
    {
        var middle = area.Center.X;
        var top = TopOf(area, middle - MinWidth / 2, middle + MinWidth / 2, hud);
        if (bottom - top < MinHeight)
            return null;

        var height = MathF.Min(bottom - top, TrayHeight);
        var half = MathF.Min(TrayWidth, area.Width - 2 * Gap) / 2;
        foreach (var part in hud)
        {
            if (part.Bottom <= bottom - height || part.Top >= bottom)
                continue;

            half = MathF.Min(half, part.Center.X < middle ? middle - part.Right - Gap : part.Left - middle - Gap);
        }

        return half * 2 < MinWidth ? null : new UIBox2(middle - half, bottom - height, middle + half, bottom);
    }

    /// <summary>The widest strip over the hands with no storage window or part of the HUD in it.</summary>
    private static UIBox2? Beside(UIBox2 area, float floor, IReadOnlyList<UIBox2> storages, IReadOnlyList<UIBox2> hud)
    {
        var taken = new List<UIBox2>();
        foreach (var part in storages)
        {
            taken.Add(part);
        }

        foreach (var part in hud)
        {
            if (part.Bottom > floor - MinHeight && part.Top < floor)
                taken.Add(part);
        }

        taken.Sort((a, b) => a.Left.CompareTo(b.Left));
        taken.Add(new UIBox2(area.Right, area.Top, area.Right, area.Bottom));
        var start = area.Left + Gap;
        var from = 0f;
        var widest = 0f;
        foreach (var part in taken)
        {
            if (part.Left - Gap - start > widest)
                (from, widest) = (start, part.Left - Gap - start);
            start = MathF.Max(start, part.Right + Gap);
        }

        if (widest < MinWidth)
            return null;

        var width = MathF.Min(widest, TrayWidth);
        var left = Math.Clamp(area.Center.X - width / 2, from, from + widest - width);
        var top = MathF.Max(TopOf(area, left, left + width, hud), floor - TrayHeight);
        return floor - top < MinHeight ? null : new UIBox2(left, top, left + width, floor);
    }

    /// <summary>The lower edge of what hangs from the top of the screen over a strip of it.</summary>
    private static float TopOf(UIBox2 area, float left, float right, IReadOnlyList<UIBox2> hud)
    {
        var top = area.Top + Gap;
        foreach (var part in hud)
        {
            if (part.Right > left - Gap && part.Left < right + Gap && part.Center.Y < area.Center.Y)
                top = MathF.Max(top, part.Bottom + Gap);
        }

        return top;
    }

    /// <summary>Where a window on the screen goes so that all of it is, if it has room at all.</summary>
    public static Vector2 OnScreen(Vector2 position, Vector2 size, Vector2 screen)
    {
        return Vector2.Max(Vector2.Zero, Vector2.Min(position, screen - size));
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
