using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Shared._WG.CCVar;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Content.Client._WG.Surgery;

/// <summary>Colours, textures and fonts for the surgery windows, taken from the active Wolfgate skin.</summary>
public sealed class WGSurgeryTheme
{
    public readonly WolfgateSkin Skin;
    public readonly IResourceCache Cache;

    public readonly Color Accent;
    public readonly Color AccentDim;
    public readonly Color Text;
    public readonly Color Muted;
    public readonly Color Disabled;
    public readonly Color Ink;
    public readonly Color Glass;
    public readonly Color GlassRaised;
    public readonly Color GlassLight;
    public readonly Color Edge;
    public readonly Color EdgeSoft;
    public readonly Color EdgeLight;
    public readonly Color Good;
    public readonly Color Caution;
    public readonly Color Danger;
    public readonly Color Selection;
    public readonly Color ButtonDefault;
    public readonly Color ButtonHovered;
    public readonly Color ButtonPressed;
    public readonly Color ButtonDisabled;
    public readonly Color ButtonTanDefault;
    public readonly Color ButtonTanHovered;
    public readonly Color ButtonTanPressed;
    public readonly Color ButtonTanDisabled;
    public readonly Color ButtonTanText;

    public WGSurgeryTheme()
    {
        Skin = WolfgateSkins.Get(IoCManager.Resolve<IConfigurationManager>().GetCVar(WolfgateCVars.UiStyle));
        Cache = IoCManager.Resolve<IResourceCache>();

        Accent = Skin.Accent;
        AccentDim = Skin.AccentDim;
        Text = Skin.Text;
        Muted = Skin.TextMuted;
        Disabled = Skin.TextDisabled;
        Ink = Skin.Ink;
        Glass = Skin.Glass;
        GlassRaised = Skin.GlassRaised;
        GlassLight = Skin.GlassLight;
        Edge = Skin.Edge;
        EdgeSoft = Skin.EdgeSoft;
        EdgeLight = Skin.EdgeLight;
        Good = Skin.Good;
        Caution = Skin.Caution;
        Danger = Skin.Danger;
        Selection = Skin.Selection;
        ButtonDefault = Skin.ButtonDefault;
        ButtonHovered = Skin.ButtonHovered;
        ButtonPressed = Skin.ButtonPressed;
        ButtonDisabled = Skin.ButtonDisabled;
        ButtonTanDefault = Skin.ButtonTanDefault;
        ButtonTanHovered = Skin.ButtonTanHovered;
        ButtonTanPressed = Skin.ButtonTanPressed;
        ButtonTanDisabled = Skin.ButtonTanDisabled;
        ButtonTanText = Skin.ButtonTanText;
    }

    public Font Display(int size) => Cache.GetFont(Skin.DisplayFonts, size);
    public Font Mono(int size) => Cache.GetFont(Skin.MonoFonts, size);
    public Font Sans(int size) => Cache.GetFont(Skin.MenuFonts, size);
    public Font Bold(int size) => new StackedFont(Cache.GetFont(Skin.MenuFonts, size),
        Cache.NotoStack(variation: "Bold", size: size));

    public Texture Texture(string name) => Cache.GetTexture(Skin.TexturePath + name);

    /// <summary>A nine-patch skin texture, with content margins kept inside its border.</summary>
    public StyleBoxTexture TextureBox(string file, float patch, Thickness? content = null, Color? modulate = null)
    {
        var box = new StyleBoxTexture
        {
            Texture = Texture(file),
            Modulate = modulate ?? Color.White,
        };
        box.SetPatchMargin(StyleBox.Margin.All, patch);
        if (content is { } margins)
        {
            box.ContentMarginLeftOverride = margins.Left;
            box.ContentMarginTopOverride = margins.Top;
            box.ContentMarginRightOverride = margins.Right;
            box.ContentMarginBottomOverride = margins.Bottom;
        }
        return box;
    }

    public StyleBoxTexture WindowBox() => TextureBox("window_panel.png", 9, new Thickness(0));

    public StyleBoxTexture HeaderBox()
    {
        return new StyleBoxTexture
        {
            Texture = Texture("window_header.png"),
            PatchMarginLeft = 10,
            PatchMarginRight = 2,
            PatchMarginTop = 6,
            PatchMarginBottom = 4,
            ContentMarginLeftOverride = 8,
            ContentMarginTopOverride = 3,
            ContentMarginRightOverride = 6,
            ContentMarginBottomOverride = 4,
        };
    }

    public StyleBoxTexture PanelBox(bool highlighted = false)
    {
        return TextureBox("panel_bordered.png", 3, new Thickness(8),
            highlighted ? Color.InterpolateBetween(Color.White, Good, 0.35f) : Color.White);
    }

    public StyleBoxTexture ButtonBox(Color tint, float padX = 9, float padY = 4)
    {
        var box = TextureBox("button.png", 10, new Thickness(0), tint);
        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, padX);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, padY);
        return box;
    }

    public StyleBoxTexture InputBox()
    {
        var box = TextureBox("lineedit.png", 4, new Thickness(0));
        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, 6);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, 2);
        return box;
    }

    public StyleBoxTexture BarBackground() => TextureBox("pill_bordered.png", 4, new Thickness(0), Glass);

    public StyleBoxTexture BarFill(Color color) => TextureBox("pill.png", 4, new Thickness(0), color);

    public StyleBoxFlat Flat(Color background, Color border, Thickness thickness, Thickness content)
    {
        return new StyleBoxFlat
        {
            BackgroundColor = background,
            BorderColor = border,
            BorderThickness = thickness,
            ContentMarginLeftOverride = content.Left,
            ContentMarginTopOverride = content.Top,
            ContentMarginRightOverride = content.Right,
            ContentMarginBottomOverride = content.Bottom,
        };
    }

    public Control Rule(Color color, float height = 2f)
    {
        return new PanelContainer
        {
            PanelOverride = Flat(color, Color.Transparent, new Thickness(0), new Thickness(0)),
            MinSize = new Vector2(0, height),
            HorizontalExpand = true,
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
    }

    public Color StateColor(string state) => state switch
    {
        "good" => Good,
        "average" => Caution,
        _ => Danger,
    };
}
