using System.Numerics;
using Robust.Shared.Maths;

namespace Content.Client._WG.WithinReach;

/// <summary>Where the window goes so that it covers no hands, storage windows, action bar or other parts of the HUD.</summary>
public static class WGReachLayout
{
    public const float Gap = 6f;
    public const float MinWidth = 360f;
    public const float MinHeight = 170f;

    private const float TrayWidth = 690f;
    private const float TrayHeight = 280f;
    private const float DrawerWidth = 360f;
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

    /// <summary>The drawer: at the right edge or beside what stands there, and as high as there is room.</summary>
    /// <param name="hands">The hands and what stands on them.</param>
    public static UIBox2 Drawer(UIBox2 area, UIBox2? hands, IReadOnlyList<UIBox2> hud)
    {
        var width = MathF.Min(DrawerWidth, area.Width - 2 * Gap);
        var right = area.Right - Gap;
        foreach (var part in hud)
        {
            // A chat box over most of the screen can't be stood beside.
            if (part.Center.X > area.Center.X && part.Left - Gap - width > area.Center.X - width / 2)
                right = MathF.Min(right, part.Left - Gap);
        }

        var left = right - width;
        var top = area.Top + Gap;
        var bottom = area.Bottom - Gap;
        foreach (var part in hud)
        {
            if (part.Right <= left || part.Left >= right)
                continue;

            if (part.Center.Y < area.Center.Y && part.Bottom < bottom - MinHeight)
                top = MathF.Max(top, part.Bottom + Gap);
        }

        if (hands is { } low && low.Right > left && low.Left < right)
            bottom = MathF.Max(top + MinHeight, MathF.Min(bottom, low.Top - Gap));

        return new UIBox2(left, top, right, MathF.Max(top + MinHeight, bottom));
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
