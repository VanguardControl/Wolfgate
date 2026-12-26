using Content.Client._Onyx.Medical.HealthAnalyzer;
using Content.Client._WG.VerbMenu;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Robust.Client.UserInterface.StylesheetHelpers;

namespace Content.Client._WG.Stylesheets;

public sealed partial class StyleWolfgate
{
    /// <summary>The right-click menu: a header strip in the display face, the quick buttons and the headings.</summary>
    private StyleRule[] VerbMenuRules()
    {
        var top = new StyleBoxFlat
        {
            BackgroundColor = GlassRaised,
            BorderColor = AccentDim,
            BorderThickness = new Thickness(0, 0, 0, 1),
        };

        StyleBoxFlat Quick(Color background, Color border)
        {
            var box = new StyleBoxFlat { BackgroundColor = background, BorderColor = border, BorderThickness = new Thickness(1) };
            box.SetContentMarginOverride(StyleBox.Margin.All, 2);
            return box;
        }

        var normal = Quick(ButtonDefault, EdgeSoft);
        var hover = Quick(ButtonHovered, Accent);
        var pressed = Quick(ButtonPressed, Accent);
        var disabled = Quick(ButtonDisabled, EdgeSoft);

        return new StyleRule[]
        {
            Element<PanelContainer>().Class(WGVerbMenuTop.StyleClassTop)
                .Prop(PanelContainer.StylePropertyPanel, top),

            Element<ContainerButton>().Class(WGVerbQuickButton.StyleClassQuick)
                .Prop(ContainerButton.StylePropertyStyleBox, normal),
            Element<ContainerButton>().Class(WGVerbQuickButton.StyleClassQuick).Pseudo(ContainerButton.StylePseudoClassHover)
                .Prop(ContainerButton.StylePropertyStyleBox, hover),
            Element<ContainerButton>().Class(WGVerbQuickButton.StyleClassQuick).Pseudo(ContainerButton.StylePseudoClassPressed)
                .Prop(ContainerButton.StylePropertyStyleBox, pressed),
            Element<ContainerButton>().Class(WGVerbQuickButton.StyleClassQuick).Pseudo(ContainerButton.StylePseudoClassDisabled)
                .Prop(ContainerButton.StylePropertyStyleBox, disabled),

            // One the pointer or the arrow keys are on is lit up, also when it is greyed.
            Element<ContainerButton>().Class(WGVerbQuickButton.StyleClassPointed)
                .Prop(ContainerButton.StylePropertyStyleBox, hover),
            Element<ContainerButton>().Class(WGVerbQuickButton.StyleClassPointed).Pseudo(ContainerButton.StylePseudoClassDisabled)
                .Prop(ContainerButton.StylePropertyStyleBox, hover),

            // The button being changed looks pressed, whatever the pointer does.
            Element<ContainerButton>().Class(WGVerbQuickButton.StyleClassPicked)
                .Prop(ContainerButton.StylePropertyStyleBox, pressed),
            Element<ContainerButton>().Class(WGVerbQuickButton.StyleClassPicked).Pseudo(ContainerButton.StylePseudoClassHover)
                .Prop(ContainerButton.StylePropertyStyleBox, pressed),
            Element<ContainerButton>().Class(WGVerbQuickButton.StyleClassPicked).Pseudo(ContainerButton.StylePseudoClassDisabled)
                .Prop(ContainerButton.StylePropertyStyleBox, pressed),

            Element<Label>().Class(WGVerbMenuTop.StyleClassGlyph)
                .Prop(Label.StylePropertyFontColor, Accent),
            Element<EllipsisLabel>().Class(WGVerbMenuTop.StyleClassName)
                .Prop(Label.StylePropertyFont, Display(16))
                .Prop(Label.StylePropertyFontColor, Text),
            Element<EllipsisLabel>().Class(WGVerbMenuTop.StyleClassSmall)
                .Prop(Label.StylePropertyFont, Menu(10))
                .Prop(Label.StylePropertyFontColor, TextMuted),
            Element<Label>().Class(WGVerbMenuTop.StyleClassSmall)
                .Prop(Label.StylePropertyFont, Menu(10))
                .Prop(Label.StylePropertyFontColor, TextMuted),
            Element<Label>().Class(WGVerbMenuHeading.StyleClassHeading)
                .Prop(Label.StylePropertyFont, Menu(10))
                .Prop(Label.StylePropertyFontColor, Accent),
        };
    }
}
