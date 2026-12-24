using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Client.Resources;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Ghost;

/// <summary>
/// The ghost menu's fonts, boxes and marks in one skin. The casing and the readout are the skin's old equipment; the bar, the
/// selection and an opened row are new glass bolted onto it.
/// </summary>
public sealed class GhostOrbitLook
{
    public readonly WolfgateSkin Skin;

    public readonly Font Title;
    public readonly Font Heading;
    public readonly Font Mono;

    public readonly StyleBox Casing;
    public readonly Texture Clamp;
    public readonly StyleBox Plate;
    public readonly StyleBox Readout;
    public readonly StyleBox Header;
    public readonly StyleBox HeaderHover;
    public readonly StyleBox Row;
    public readonly StyleBox RowHover;
    public readonly StyleBox RowPicked;
    public readonly StyleBox Glass;

    /// <summary>An icon button that is switched on, and one that is not.</summary>
    public readonly StyleBox KeyOn;
    public readonly StyleBox KeyOff;

    /// <summary>Whether the casing has seen use, as the retro one has.</summary>
    public bool Worn => Skin == WolfgateSkins.Retro;

    /// <summary>The colour of the one key on a worn casing that came off some other machine.</summary>
    public Color OddKey => Color.InterpolateBetween(Skin.ButtonDefault, Skin.Good, 0.2f);

    private readonly IPrototypeManager _prototypes;
    private readonly SpriteSystem _sprite;

    public GhostOrbitLook(IEntityManager entities)
    {
        var cache = IoCManager.Resolve<IResourceCache>();
        _prototypes = IoCManager.Resolve<IPrototypeManager>();
        _sprite = entities.System<SpriteSystem>();
        Skin = WolfgateSkins.Get(IoCManager.Resolve<IConfigurationManager>().GetCVar(WolfgateCVars.UiStyle));

        Title = cache.GetFont(Skin.DisplayFonts, 14);
        Heading = cache.GetFont(Skin.DisplayFonts, 12);
        Mono = cache.GetFont(Skin.MonoFonts, 9);

        // The chipped corner takes up 16 pixels of the texture.
        var casing = new StyleBoxTexture { Texture = cache.GetTexture(Skin.TexturePath + "casing.png") };
        casing.SetPatchMargin(StyleBox.Margin.All, 18);
        casing.SetContentMarginOverride(StyleBox.Margin.All, 6);
        Casing = casing;
        Clamp = cache.GetTexture(Skin.TexturePath + "casing_clamp.png");

        Plate = Flat(Skin.GlassRaised, Skin.Edge, new Thickness(0, 0, 0, 1), 8, 4);
        Readout = Flat(Skin.Ink, Skin.EdgeSoft, new Thickness(1), 0, 0);
        Header = Flat(Skin.GlassRaised, Skin.EdgeSoft, new Thickness(0, 1, 0, 0), 8, 3);
        HeaderHover = Flat(Skin.GlassLight, Skin.EdgeSoft, new Thickness(0, 1, 0, 0), 8, 3);
        Row = Flat(Color.Transparent, Color.Transparent, new Thickness(3, 0, 0, 0), 8, 2);
        RowHover = Flat(Skin.GlassRaised, Skin.NewEra.WithAlpha(0.5f), new Thickness(3, 0, 0, 0), 8, 2);
        RowPicked = Flat(Skin.GlassRaised, Skin.NewEra, new Thickness(3, 0, 0, 0), 8, 2);
        Glass = Flat(Skin.NewEraGlass, Skin.NewEra, new Thickness(1), 9, 6);
        KeyOff = Flat(Color.Transparent, Color.Transparent, new Thickness(0, 0, 0, 2), 4, 2);
        KeyOn = Flat(Skin.GlassLight, Skin.NewEra, new Thickness(0, 0, 0, 2), 4, 2);
    }

    private static StyleBoxFlat Flat(Color background, Color border, Thickness thickness, float horizontal, float vertical)
    {
        var box = new StyleBoxFlat { BackgroundColor = background, BorderColor = border, BorderThickness = thickness };
        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, horizontal);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, vertical);
        return box;
    }

    /// <summary>A line of text. Clipped text takes what room there is and asks for none.</summary>
    public static Label Text(Color color, Font? font = null, bool clip = false)
    {
        return new Label
        {
            FontColorOverride = color,
            FontOverride = font,
            ClipText = clip,
            HorizontalExpand = clip,
        };
    }

    /// <summary>Changes a label only when it says something else, so an update that brings nothing new costs no layout.</summary>
    public static void Set(Label label, string text)
    {
        if (label.Text != text)
            label.Text = text;
    }

    /// <summary>A row of controls with a gap between them.</summary>
    public static BoxContainer Across(int gap = 6)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = gap };
    }

    /// <summary>A column of controls with a gap between them.</summary>
    public static BoxContainer Down(int gap = 0)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = gap };
    }

    public static WrapContainer Wrap(int gap = 4)
    {
        return new WrapContainer { SeparationOverride = gap, CrossSeparationOverride = gap };
    }

    /// <summary>A small button with a caption.</summary>
    public static Button Key(string text, Action pressed, string? tooltip = null, bool toggle = false)
    {
        var key = new Button { Text = text, ToolTip = tooltip, ToggleMode = toggle };
        key.AddStyleClass("ButtonSmall");
        key.OnPressed += _ => pressed();
        return key;
    }

    /// <summary>A button with nothing but an icon on it, whose tooltip says what it does.</summary>
    public ContainerButton IconKey(string icon, string tooltip, Action pressed)
    {
        var label = WGFontAwesome.Label(icon, 10);
        label.FontColorOverride = Skin.TextMuted;
        var key = new ContainerButton
        {
            StyleBoxOverride = KeyOff,
            ToolTip = tooltip,
            VerticalAlignment = Control.VAlignment.Center,
            Children = { label },
        };
        key.OnMouseEntered += _ => label.FontColorOverride = Skin.NewEra;
        key.OnMouseExited += _ => label.FontColorOverride = Skin.TextMuted;
        key.OnPressed += _ => pressed();
        return key;
    }

    /// <summary>A thin health bar; <see cref="SetHealth"/> fills it.</summary>
    public ProgressBar HealthBar(float width)
    {
        return new ProgressBar
        {
            MinValue = 0f,
            MaxValue = 1f,
            MinWidth = width,
            SetHeight = 5,
            VerticalAlignment = Control.VAlignment.Center,
            BackgroundStyleBoxOverride = new StyleBoxFlat(Skin.EdgeSoft),
            ForegroundStyleBoxOverride = new StyleBoxFlat(Skin.Good),
        };
    }

    public void SetHealth(ProgressBar bar, float? damage)
    {
        bar.Visible = damage != null;
        if (damage is not { } lost)
            return;

        bar.Value = 1f - lost;
        if (bar.ForegroundStyleBoxOverride is StyleBoxFlat fill)
            fill.BackgroundColor = HealthColor(lost);
    }

    public Color HealthColor(float damage)
    {
        return damage < 0.5f
            ? Color.InterpolateBetween(Skin.Good, Skin.Caution, damage * 2f)
            : Color.InterpolateBetween(Skin.Caution, Skin.Danger, (damage - 0.5f) * 2f);
    }

    public Color UrgencyColor(WGLiveEventUrgency urgency)
    {
        return urgency switch
        {
            WGLiveEventUrgency.Urgent => Skin.Danger,
            WGLiveEventUrgency.Notable => Skin.Caution,
            _ => Skin.TextMuted,
        };
    }

    /// <summary>The job, caste or prototype icon of a target, or null for a glyph from <see cref="Glyph"/>.</summary>
    public Texture? Icon(GhostOrbitTarget target)
    {
        if (Content.Client._WG.Companies.WGCompanyRankIcons.Get(target.CompanyRank) is { } rankIcon)
            return rankIcon;
        if (target.JobIcon is { } job && _prototypes.TryIndex(job, out var jobIcon))
            return _sprite.Frame0(jobIcon.Icon);
        if (target.Category is GhostOrbitCategory.Interest or GhostOrbitCategory.Ghost)
            return null;

        return target.Prototype is { } proto && _prototypes.HasIndex<EntityPrototype>(proto) ? _sprite.GetPrototypeIcon(proto).Default : null;
    }

    /// <summary>The Font Awesome icon that stands for a target with no picture of its own.</summary>
    public static string Glyph(GhostOrbitTarget target)
    {
        return target.Category switch
        {
            GhostOrbitCategory.Interest => target.Urgency switch
            {
                WGLiveEventUrgency.Urgent => "triangle-exclamation",
                WGLiveEventUrgency.Notable => "circle-exclamation",
                _ => "bell",
            },
            GhostOrbitCategory.Ship => "anchor",
            GhostOrbitCategory.Location or GhostOrbitCategory.PlanetPoi => "house",
            GhostOrbitCategory.Ghost => "ghost",
            GhostOrbitCategory.Npc => "paw",
            _ => "user",
        };
    }

    /// <summary>How long ago something began, in the largest unit that fits.</summary>
    public static string Ago(TimeSpan since)
    {
        if (since.TotalMinutes < 1)
            return Loc.GetString("wg-ghost-orbit-ago-now");

        return since.TotalHours < 1
            ? Loc.GetString("wg-ghost-orbit-ago-minutes", ("minutes", (int) since.TotalMinutes))
            : Loc.GetString("wg-ghost-orbit-ago-hours", ("hours", (int) since.TotalHours));
    }
}

/// <summary>A faction's few letters beside a strip of its own colour. The letters keep the skin's, so any colour can be read.</summary>
public sealed class GhostOrbitTag : BoxContainer
{
    private readonly Label _text;
    private readonly StyleBoxFlat _strip;

    public GhostOrbitTag(GhostOrbitLook look)
    {
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 3;
        VerticalAlignment = VAlignment.Center;
        _strip = new StyleBoxFlat(look.Skin.EdgeLight);
        AddChild(new PanelContainer { PanelOverride = _strip, SetSize = new Vector2(3, 11), VerticalAlignment = VAlignment.Center });
        _text = GhostOrbitLook.Text(look.Skin.Text, look.Mono);
        AddChild(_text);
    }

    public void Set(string? tag, Color? color, Color fallback)
    {
        Visible = tag != null;
        GhostOrbitLook.Set(_text, tag ?? string.Empty);
        _strip.BackgroundColor = color ?? fallback;
    }
}
