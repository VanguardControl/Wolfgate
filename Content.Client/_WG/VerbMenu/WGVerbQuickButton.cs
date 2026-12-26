using System.Diagnostics.CodeAnalysis;
using Content.Client._WG.FontAwesome;
using Content.Shared.Verbs;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._WG.VerbMenu;

/// <summary>One button of the quick row. It keeps its place and name when its action isn't on offer, and is greyed.</summary>
public sealed class WGVerbQuickButton : ContainerButton
{
    public const string StyleClassQuick = "WGVerbMenuQuick";
    public const string StyleClassPicked = "WGVerbMenuQuickPicked";

    /// <summary>What a button needs beside its name: its margin, border and padding, and a pixel for rounding on each side.</summary>
    private const float Chrome = 8;

    private readonly BoxContainer _content;
    private readonly Label _glyph;
    private readonly Label _name;
    private readonly Control _nameBox;
    private readonly TextureRect _picture;

    private string _text = string.Empty;
    private string? _tooltip;

    public readonly int Slot;

    /// <summary>Whether the name is too long to be shown whole. The tooltip has it then.</summary>
    public bool Cut { get; private set; }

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
        _nameBox = new Control { Children = { _name } };
        _content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            Children =
            {
                new Control { SetHeight = 20, Children = { _glyph, _picture } },
                _nameBox,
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
        _tooltip = tooltip;
        SetText(name);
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
        SetText(text);
        WGFontAwesome.SetIcon(_glyph, "triangle-exclamation", 14);
        _glyph.Visible = true;
        _picture.Visible = false;
    }

    private void SetText(string text)
    {
        _text = text;
        (Parent as WGVerbQuickRow)?.InvalidateMeasure();
    }

    /// <summary>Whether the name can be measured yet.</summary>
    public bool HasFont()
    {
        return TryGetFont(out _);
    }

    /// <summary>Whether a button of this width shows its whole name.</summary>
    public bool Fits(float width)
    {
        if (!TryGetFont(out var font))
            return true;

        WGVerbQuickText.Fit(_text, width - Chrome, part => TextWidth(font, part), out var cut);
        return !cut;
    }

    /// <summary>Puts the name on the button as it fits this width.</summary>
    public void Fit(float width)
    {
        var cut = false;
        var shown = TryGetFont(out var font)
            ? WGVerbQuickText.Fit(_text, width - Chrome, part => TextWidth(font, part), out cut)
            : _text;
        // Room for two lines, whether or not it takes them. How high they are is up to the font and the UI scale.
        var height = font == null ? 0 : MathF.Ceiling((font.GetHeight(UIScale) + font.GetLineHeight(UIScale)) / UIScale);
        if (_name.Text != shown || !MathHelper.CloseTo(_nameBox.MinHeight, height))
        {
            _name.Text = shown;
            _nameBox.MinHeight = height;

            // The row measures this button next, and that only goes as deep as something has changed.
            _nameBox.InvalidateMeasure();
            _content.InvalidateMeasure();
            InvalidateMeasure();
        }

        Cut = cut;
        ToolTip = !cut || _tooltip?.Contains(_text) == true
            ? _tooltip
            : _tooltip == null ? _text : _text + "\n" + _tooltip;
    }

    /// <summary>The width of a text at the current UI scale, in virtual pixels.</summary>
    private float TextWidth(Font font, string text)
    {
        var width = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (font.TryGetCharMetrics(rune, UIScale, out var metrics))
                width += metrics.Advance;
        }

        return width / UIScale;
    }

    private bool TryGetFont([NotNullWhen(true)] out Font? font)
    {
        return _name.TryGetStyleProperty<Font>(Label.StylePropertyFont, out font);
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
