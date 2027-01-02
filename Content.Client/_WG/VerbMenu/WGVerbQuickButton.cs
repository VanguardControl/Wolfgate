using Content.Client._WG.FontAwesome;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.VerbMenu;

/// <summary>
/// One button of the quick row: an icon, with the name in a tooltip. It keeps its place and icon when its action isn't on
/// offer, and is greyed.
/// </summary>
public sealed class WGVerbQuickButton : ContainerButton
{
    public const string StyleClassQuick = "WGVerbMenuQuick";
    public const string StyleClassPicked = "WGVerbMenuQuickPicked";
    public const string StyleClassPointed = "WGVerbMenuQuickPointed";

    private const float ButtonHeight = 38;
    private const int IconSize = 18;

    private Control? _icon;
    private bool _hovered;
    private bool _keyed;

    public readonly int Slot;

    /// <summary>What the button shows.</summary>
    public WGVerbLook Look { get; private set; }

    /// <summary>The verb on offer, or null while there is none.</summary>
    public Verb? Verb;

    /// <summary>When a press counts, in real time. Later than now for a verb that only just arrived.</summary>
    public TimeSpan ReadyAt;

    /// <summary>Whether the next press runs a verb that is asked about first.</summary>
    public bool Asking;

    public WGVerbQuickButton(int slot)
    {
        Slot = slot;
        HorizontalExpand = true;
        SetHeight = ButtonHeight;
        Margin = new Thickness(1);
        TooltipDelay = 0;
        SetOnlyStyleClass(StyleClassQuick);
        OnMouseEntered += _ => SetPointed(true, _keyed);
        OnMouseExited += _ => SetPointed(false, _keyed);
    }

    /// <summary>An icon as the menu draws it, a square of this size in points.</summary>
    public static Control MakeIcon(WGVerbLook look, int size)
    {
        if (look.Picture is { } picture)
        {
            return new TextureRect
            {
                Texture = IoCManager.Resolve<IEntityManager>().System<SpriteSystem>().Frame0(picture),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                SetWidth = size * 4 / 3f,
                SetHeight = size * 4 / 3f,
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
            };
        }

        var glyph = WGFontAwesome.Label(look.Glyph ?? "circle-dot", size);
        glyph.AddStyleClass(WGVerbMenuTop.StyleClassGlyph);
        glyph.HorizontalAlignment = HAlignment.Center;
        glyph.VerticalAlignment = VAlignment.Center;
        return glyph;
    }

    /// <summary>Shows an action.</summary>
    public void Display(WGVerbLook look, string tooltip, Verb? verb, bool greyed)
    {
        Verb = verb;
        Asking = false;
        Disabled = greyed;
        SetLook(look);
        SetTip(tooltip);
    }

    /// <summary>Asks for a second press.</summary>
    public void Ask(string tooltip)
    {
        Asking = true;
        SetLook(new WGVerbLook("triangle-exclamation", null));
        SetTip(tooltip);
    }

    /// <summary>Changes the icon alone.</summary>
    public void SetLook(WGVerbLook look)
    {
        if (_icon == null || look != Look)
        {
            _icon?.Orphan();
            _icon = MakeIcon(look, IconSize);
            AddChild(_icon);
        }

        Look = look;
        _icon.Modulate = Disabled ? Color.White.WithAlpha(0.45f) : Color.White;
    }

    private void SetTip(string text)
    {
        if (ToolTip == text)
            return;

        // One that is up already comes back with the new text.
        ToolTip = text;
        HideTooltip();
    }

    /// <summary>Marks the button whose action is being picked.</summary>
    public void SetPicked(bool picked)
    {
        SetClass(StyleClassPicked, picked);
    }

    /// <summary>Marks the button the arrow keys are on. It looks as it does under the pointer.</summary>
    public void SetKeyed(bool keyed)
    {
        SetPointed(_hovered, keyed);
    }

    private void SetPointed(bool hovered, bool keyed)
    {
        _hovered = hovered;
        _keyed = keyed;
        SetClass(StyleClassPointed, hovered || keyed);
    }

    private void SetClass(string style, bool on)
    {
        if (on)
            AddStyleClass(style);
        else
            RemoveStyleClass(style);
    }
}
