using Content.Client._WG.WithinReach.UI;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Robust.Client.UserInterface.StylesheetHelpers;

namespace Content.Client._WG.Stylesheets;

public sealed partial class StyleWolfgate
{
    /// <summary>The Within Reach window: its frame, column, rows, tiles and small buttons.</summary>
    private StyleRule[] WithinReachRules()
    {
        var small = _resCache.NotoStack(size: 10);
        var name = _resCache.NotoStack(size: 11);

        var header = new StyleBoxFlat { BackgroundColor = GlassRaised, BorderColor = AccentDim, BorderThickness = new Thickness(0, 0, 0, 1) };

        StyleBoxFlat Key(Color background, Color border)
        {
            var box = new StyleBoxFlat { BackgroundColor = background, BorderColor = border, BorderThickness = new Thickness(1) };
            box.SetContentMarginOverride(StyleBox.Margin.Horizontal, 6);
            box.SetContentMarginOverride(StyleBox.Margin.Vertical, 2);
            return box;
        }

        StyleBoxFlat Rail(Color background, Color border)
        {
            var box = new StyleBoxFlat { BackgroundColor = background, BorderColor = border, BorderThickness = new Thickness(3, 0, 0, 0) };
            box.SetContentMarginOverride(StyleBox.Margin.Horizontal, 6);
            box.SetContentMarginOverride(StyleBox.Margin.Vertical, 5);
            return box;
        }

        var row = new StyleBoxFlat { BackgroundColor = Glass, BorderColor = EdgeSoft, BorderThickness = new Thickness(0, 0, 0, 1) };
        var rowHover = new StyleBoxFlat { BackgroundColor = GlassLight, BorderColor = EdgeSoft, BorderThickness = new Thickness(0, 0, 0, 1) };

        return new StyleRule[]
        {
            Element<PanelContainer>().Class(WGWithinReachWindow.StyleClassPanel)
                .Prop(PanelContainer.StylePropertyPanel, SolidBox(Glass, Edge, 0)),
            Element<PanelContainer>().Class(WGWithinReachWindow.StyleClassHeader)
                .Prop(PanelContainer.StylePropertyPanel, header),
            Element<PanelContainer>().Class(WGWithinReachWindow.StyleClassColumn)
                .Prop(PanelContainer.StylePropertyPanel, Flat(Ink)),
            Element<Label>().Class(WGWithinReachWindow.StyleClassTitle)
                .Prop(Label.StylePropertyFont, Display(14))
                .Prop(Label.StylePropertyFontColor, Accent),

            Element<Label>().Class(WGReachRowControl.StyleClassName)
                .Prop(Label.StylePropertyFont, name)
                .Prop(Label.StylePropertyFontColor, Text),
            Element<Label>().Class(WGReachRowControl.StyleClassSmall)
                .Prop(Label.StylePropertyFont, small)
                .Prop(Label.StylePropertyFontColor, TextMuted),
            Element<Label>().Class(WGReachRowControl.StyleClassCount)
                .Prop(Label.StylePropertyFont, small)
                .Prop(Label.StylePropertyFontColor, Caution),

            Element<ContainerButton>().Class(WGReachIconButton.StyleClassKey).Pseudo(ContainerButton.StylePseudoClassNormal)
                .Prop(ContainerButton.StylePropertyStyleBox, Key(ButtonDefault, EdgeSoft))
                .Prop(Control.StylePropertyModulateSelf, Color.White),
            Element<ContainerButton>().Class(WGReachIconButton.StyleClassKey).Pseudo(ContainerButton.StylePseudoClassHover)
                .Prop(ContainerButton.StylePropertyStyleBox, Key(ButtonHovered, Accent))
                .Prop(Control.StylePropertyModulateSelf, Color.White),
            Element<ContainerButton>().Class(WGReachIconButton.StyleClassKey).Pseudo(ContainerButton.StylePseudoClassPressed)
                .Prop(ContainerButton.StylePropertyStyleBox, Key(ButtonPressed, Accent))
                .Prop(Control.StylePropertyModulateSelf, Color.White),
            Element<ContainerButton>().Class(WGReachIconButton.StyleClassKey).Pseudo(ContainerButton.StylePseudoClassDisabled)
                .Prop(ContainerButton.StylePropertyStyleBox, Key(ButtonDisabled, EdgeSoft))
                .Prop(Control.StylePropertyModulateSelf, Color.White),
            Child().Parent(Element<Button>().Class(WGReachIconButton.StyleClassKey)).Child(Element<Label>())
                .Prop(Label.StylePropertyFont, small),

            Element<ContainerButton>().Class(WGReachRailButton.StyleClassRail).Pseudo(ContainerButton.StylePseudoClassNormal)
                .Prop(ContainerButton.StylePropertyStyleBox, Rail(Ink, Ink)),
            Element<ContainerButton>().Class(WGReachRailButton.StyleClassRail).Pseudo(ContainerButton.StylePseudoClassHover)
                .Prop(ContainerButton.StylePropertyStyleBox, Rail(GlassRaised, GlassRaised)),
            Element<ContainerButton>().Class(WGReachRailButton.StyleClassRail).Pseudo(ContainerButton.StylePseudoClassPressed)
                .Prop(ContainerButton.StylePropertyStyleBox, Rail(GlassLight, Accent)),
            Element<ContainerButton>().Class(WGReachRailButton.StyleClassRail).Pseudo(ContainerButton.StylePseudoClassDisabled)
                .Prop(ContainerButton.StylePropertyStyleBox, Rail(Ink, Ink)),

            Element<ContainerButton>().Class(WGReachRowControl.StyleClassRow)
                .Prop(ContainerButton.StylePropertyStyleBox, row),
            Element<ContainerButton>().Class(WGReachRowControl.StyleClassRow).Pseudo(ContainerButton.StylePseudoClassHover)
                .Prop(ContainerButton.StylePropertyStyleBox, rowHover),
            Element<ContainerButton>().Class(WGReachRowControl.StyleClassRow).Pseudo(ContainerButton.StylePseudoClassPressed)
                .Prop(ContainerButton.StylePropertyStyleBox, rowHover),
            Element<ContainerButton>().Class(WGReachRowControl.StyleClassTile)
                .Prop(ContainerButton.StylePropertyStyleBox, SolidBox(Ink, EdgeSoft, 0)),
            Element<ContainerButton>().Class(WGReachRowControl.StyleClassTile).Pseudo(ContainerButton.StylePseudoClassHover)
                .Prop(ContainerButton.StylePropertyStyleBox, SolidBox(GlassLight, Accent, 0)),
            Element<ContainerButton>().Class(WGReachRowControl.StyleClassTile).Pseudo(ContainerButton.StylePseudoClassPressed)
                .Prop(ContainerButton.StylePropertyStyleBox, SolidBox(GlassLight, Accent, 0)),
        };
    }
}
