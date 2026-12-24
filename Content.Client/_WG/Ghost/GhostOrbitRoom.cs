using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Systems.Ghost.Widgets;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Ghost;

/// <summary>Where the ghost menu and its bar fit on the screen without covering the top bar, a vote or the ghost buttons.</summary>
public static class GhostOrbitRoom
{
    /// <summary>How far the menu stays off what it must not cover.</summary>
    public const float Gap = 6;

    /// <summary>The menu buttons along the top, or null when there are none on screen.</summary>
    public static UIBox2? TopBar(IUserInterfaceManager ui) => Shown(ui.GetActiveUIWidgetOrNull<GameTopMenuBar>());

    /// <summary>Return to Body, Ghost Warp and the buttons beside them, or null when they aren't on screen.</summary>
    public static UIBox2? Buttons(IUserInterfaceManager ui) => Shown(ui.GetActiveUIWidgetOrNull<GhostGui>()?.Children.FirstOrDefault());

    /// <summary>
    /// The top and bottom of the space a window of some width has at some place across: under the top bar and any votes, and
    /// over the ghost buttons, each only where the window would reach it. Votes don't count when they would leave less than
    /// <paramref name="least"/>.
    /// </summary>
    public static (float Top, float Bottom) Between(UIBox2? topBar, UIBox2? buttons, float height, float left, float width,
        UIBox2? votes = null, float least = 0f)
    {
        var top = topBar is { } bar && Meets(bar) ? bar.Bottom + Gap : Gap;
        var bottom = buttons is { } row && Meets(row) ? row.Top - Gap : height - Gap;
        if (votes is { } polls && Meets(polls) && bottom - polls.Bottom - Gap >= least)
            top = MathF.Max(top, polls.Bottom + Gap);

        return (top, bottom);

        bool Meets(UIBox2 box) => box.Left < left + width && box.Right > left;
    }

    /// <summary>Where a control is, or null when it isn't on screen or has no place there yet.</summary>
    public static UIBox2? Shown(Control? control)
    {
        return control is { VisibleInTree: true } && control.Size is { X: > 0f, Y: > 0f } ? control.GlobalRect : null;
    }
}
