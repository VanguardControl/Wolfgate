using Content.Client.UserInterface.Controls;

namespace Content.Client._WG.Surgery;

/// <summary>One true annulus sector of the surgical wheel, styled from the active Wolfgate skin.</summary>
public sealed class SurgicalRadialButton : RadialMenuTextureButtonWithSector
{
    public SurgicalRadialButton(WGSurgeryTheme theme, bool priority)
    {
        DrawBorder = true;
        BorderColor = priority ? theme.Good : theme.Edge;
        HoverBorderColor = priority ? theme.Good : theme.Accent;
        BackgroundColor = priority
            ? Color.InterpolateBetween(theme.GlassLight, theme.Good, 0.22f)
            : Color.InterpolateBetween(theme.GlassLight, theme.Ink, 0.15f);
        HoverBackgroundColor = priority
            ? Color.InterpolateBetween(theme.ButtonHovered, theme.Good, 0.25f)
            : theme.ButtonHovered;
        SeparatorColor = theme.Edge;
    }
}
