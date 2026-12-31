using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>Tooltips of what is in a menu, which go beside the menu: over it they would hide what there is to choose.</summary>
public static class StudioTips
{
    private const float MaxWidth = 260;
    private const float Gap = 4;

    /// <summary>Has the tooltips of all that is in a control be shown beside a menu.</summary>
    /// <param name="hooked">What was seen to already.</param>
    public static void KeepBeside(Control menu, Control within, HashSet<Control> hooked)
    {
        if (hooked.Add(within))
            within.OnShowTooltip += (_, _) => PutBeside(menu, within);

        foreach (var child in within.Children)
        {
            KeepBeside(menu, child, hooked);
        }
    }

    private static void PutBeside(Control menu, Control pointed)
    {
        if (pointed.SuppliedTooltip is not { } tip || pointed.Root is not { } root)
            return;

        tip.MaxWidth = MaxWidth;
        tip.Measure(new Vector2(MaxWidth, float.PositiveInfinity));
        LayoutContainer.SetPosition(tip, Place(root.Size, UIBox2.FromDimensions(menu.GlobalPosition, menu.Size), pointed.GlobalPosition.Y, tip.DesiredSize));
    }

    /// <summary>Where a tooltip goes: right or left of a menu, level with what is pointed at, or else under or over the menu.</summary>
    public static Vector2 Place(Vector2 screen, UIBox2 menu, float level, Vector2 tip)
    {
        var down = Math.Clamp(level, 0, MathF.Max(0, screen.Y - tip.Y));
        if (menu.Right + Gap + tip.X <= screen.X)
            return new Vector2(menu.Right + Gap, down);

        if (menu.Left - Gap - tip.X >= 0)
            return new Vector2(menu.Left - Gap - tip.X, down);

        var across = Math.Clamp(menu.Left, 0, MathF.Max(0, screen.X - tip.X));
        return new Vector2(across, menu.Bottom + Gap + tip.Y <= screen.Y ? menu.Bottom + Gap : MathF.Max(0, menu.Top - Gap - tip.Y));
    }
}
