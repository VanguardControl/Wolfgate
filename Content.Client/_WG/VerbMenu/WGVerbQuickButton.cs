using Content.Client._WG.FontAwesome;
using Content.Shared.Verbs;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.VerbMenu;

/// <summary>One button of the quick row. It keeps its place and name when its action isn't on offer, and is greyed.</summary>
public sealed class WGVerbQuickButton : ContainerButton
{
    public const string StyleClassQuick = "WGVerbMenuQuick";
    public const string StyleClassPicked = "WGVerbMenuQuickPicked";

    private readonly BoxContainer _content;
    private readonly Label _glyph;
    private readonly Label _name;
    private readonly TextureRect _picture;

    public readonly int Slot;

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
        SetHeight = 42;
        Margin = new Thickness(1, 0);
        SetOnlyStyleClass(StyleClassQuick);

        _glyph = new Label { HorizontalAlignment = HAlignment.Center, StyleClasses = { WGVerbMenuTop.StyleClassGlyph } };
        _picture = new TextureRect
        {
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetWidth = 18,
            SetHeight = 18,
            HorizontalAlignment = HAlignment.Center,
        };
        _name = new Label
        {
            ClipText = true,
            Align = Label.AlignMode.Center,
            StyleClasses = { WGVerbMenuTop.StyleClassSmall },
        };
        _content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            Children =
            {
                new Control { SetHeight = 20, Children = { _glyph, _picture } },
                _name,
            },
        };
        AddChild(_content);
    }

    /// <summary>Shows an action by its name and its glyph, or else its picture.</summary>
    public void Display(string name, string? icon, Texture? picture, Verb? verb, string? tooltip)
    {
        Verb = verb;
        Asking = false;
        Disabled = verb == null || verb.Disabled;
        ToolTip = tooltip;
        _name.Text = name;
        _picture.Texture = picture;
        _picture.Visible = icon == null && picture != null;
        _glyph.Visible = !_picture.Visible;
        WGFontAwesome.SetIcon(_glyph, icon ?? "circle-dot", 14);
        _content.Modulate = Disabled ? Color.White.WithAlpha(0.45f) : Color.White;
    }

    /// <summary>Asks for a second press.</summary>
    public void Ask(string text)
    {
        Asking = true;
        _name.Text = text;
        WGFontAwesome.SetIcon(_glyph, "triangle-exclamation", 14);
        _glyph.Visible = true;
        _picture.Visible = false;
    }

    /// <summary>Marks the button whose action is being picked.</summary>
    public void SetPicked(bool picked)
    {
        if (picked)
            AddStyleClass(StyleClassPicked);
        else
            RemoveStyleClass(StyleClassPicked);
    }
}
