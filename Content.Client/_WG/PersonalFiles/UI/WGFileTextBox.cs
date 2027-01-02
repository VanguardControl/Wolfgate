using Content.Client._WG.ChatFormatting;
using Content.Client._WG.ChatInput;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Shared._WG.ChatFormatting;
using Content.Shared._WG.ChatInput;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.PersonalFiles.UI;

/// <summary>A box for free text with the chat's formatting buttons over it and a counter under it.</summary>
public sealed class WGFileTextBox : BoxContainer
{
    private readonly TextEdit _text;
    private readonly Label _counter;
    private readonly BoxContainer _tools;
    private readonly WGColorSwatch _swatch = new(new[] { 0xFF4040 });
    private readonly int _max;
    private WGStylePickerWindow? _colors;

    /// <summary>The player changed the text.</summary>
    public event Action<string>? OnTyped;

    public string Text => Rope.Collapse(_text.TextRope);

    public WGFileTextBox(string title, int max, float height)
    {
        _max = max;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        HorizontalExpand = true;

        _text = new TextEdit { HorizontalExpand = true, VerticalExpand = true };
        _text.OnTextChanged += _ => Typed();
        _counter = new Label { HorizontalAlignment = HAlignment.Right, StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel } };

        _tools = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        AddTool("bold", WGFontAwesome.Label("bold"), StyleBase.ButtonOpenRight, () => Format(WGChatFormatEdit.Bold));
        AddTool("italic", WGFontAwesome.Label("italic"), StyleBase.ButtonOpenBoth, () => Format(WGChatFormatEdit.Italic));
        AddTool("small", WGFormatButton.SmallIcon(), StyleBase.ButtonOpenBoth, () => Format(WGChatFormatEdit.Small));
        AddTool("color", WGFormatButton.ColorIcon(_swatch), StyleBase.ButtonOpenLeft, PickColor);

        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            Children =
            {
                new Label { Text = title, HorizontalExpand = true, ClipText = true, StyleClasses = { StyleWolfgate.StyleClassCreatorHeading } },
                _tools,
            },
        });
        AddChild(new PanelContainer
        {
            StyleClasses = { StyleWolfgate.StyleClassCreatorInset },
            HorizontalExpand = true,
            Children =
            {
                // The box keeps its height and scrolls, so a long text doesn't push the rest away.
                new ScrollContainer { HScrollEnabled = false, MinHeight = height, MaxHeight = height, HorizontalExpand = true, Children = { _text } },
            },
        });
        AddChild(_counter);
        Count();
    }

    /// <summary>Shows a text without raising <see cref="OnTyped"/>.</summary>
    public void Show(string text)
    {
        if (Text != text)
            Set(text, text.Length, text.Length);

        Count();
    }

    public void SetEditable(bool editable)
    {
        _text.Editable = editable;
        foreach (var tool in _tools.Children)
        {
            if (tool is BaseButton button)
                button.Disabled = !editable;
        }
    }

    private void AddTool(string key, Control icon, string style, Action pressed)
    {
        var button = new WGFormatButton(icon, style) { ToolTip = Loc.GetString($"wg-chat-compose-{key}-tooltip") };
        button.OnPressed += _ => pressed();
        _tools.AddChild(button);
    }

    private void Format(char delimiter)
    {
        Apply(WGChatFormatEdit.Toggle(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index, delimiter));
    }

    private void PickColor()
    {
        if (_colors == null)
        {
            _colors = new WGStylePickerWindow(Loc.GetString("wg-chat-style-color-title"), 1, 1);
            _colors.SetColors(_swatch.Colors);
            _colors.OnApplied += colors =>
            {
                _swatch.Colors = colors;
                Apply(WGChatStyleEdit.Toggle(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index, WGChatStyle.ColorTag, WGChatStyle.Hex(colors[0])));
            };
            _colors.OnRemoved += () => Apply(WGChatStyleEdit.Remove(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index, colors: true));
        }

        _colors.OpenCentered();
    }

    /// <summary>Closes the color picker, whose choice is for the text shown now.</summary>
    public void CloseColors()
    {
        _colors?.Close();
    }

    private void Apply(WGChatFormatResult result)
    {
        Set(result.Text, result.SelectionStart, result.SelectionEnd);

        // The button took the focus when it was clicked.
        _text.GrabKeyboardFocus();
        Typed();
    }

    private void Set(string text, int start, int end)
    {
        _text.TextRope = new Rope.Leaf(text);

        // Setting the cursor collapses the selection onto it, so the cursor goes first.
        _text.CursorPosition = new TextEdit.CursorPos(end, TextEdit.LineBreakBias.Top);
        _text.SelectionStart = new TextEdit.CursorPos(start, TextEdit.LineBreakBias.Top);
    }

    private void Typed()
    {
        // What goes over the limit is cut at once, as a text field does it, and not only when it is saved.
        if (Text.Length > _max)
        {
            var cut = Text.Substring(0, _max);
            Set(cut, _max, _max);
        }

        Count();
        OnTyped?.Invoke(Text);
    }

    private void Count()
    {
        _counter.Text = Loc.GetString("wg-file-letters", ("count", Text.Length), ("max", _max));
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _colors?.Close();
    }
}
