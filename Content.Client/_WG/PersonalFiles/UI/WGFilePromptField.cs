using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.PersonalFiles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PersonalFiles.UI;

/// <summary>A prompt: its label, a line to answer in and a button that lists the suggestions.</summary>
public sealed class WGFilePromptField : BoxContainer
{
    private const float MaxListHeight = 230f;

    public readonly WGFilePromptPrototype Prompt;
    private readonly LineEdit _edit;
    private readonly Button _open;
    private readonly Popup _popup;
    private readonly ScrollContainer _scroll;
    private readonly BoxContainer _list;

    /// <summary>What can be picked, asked for each time the list opens.</summary>
    private readonly Func<List<string>> _suggestions;

    /// <summary>The player typed an answer or picked one.</summary>
    public event Action<string>? OnAnswered;

    public string Text => _edit.Text;

    /// <summary>The rows of the open list, for tests.</summary>
    public IEnumerable<Control> Rows => _list.Children;

    public WGFilePromptField(WGFilePromptPrototype prompt, Func<List<string>> suggestions)
    {
        Prompt = prompt;
        _suggestions = suggestions;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 2;

        var hint = prompt.Hint is { } id ? Loc.GetString(id) : string.Empty;
        _edit = new LineEdit
        {
            HorizontalExpand = true,
            PlaceHolder = hint,
            ToolTip = hint,
            IsValid = text => text.Length <= prompt.MaxLength,
        };
        _edit.OnTextChanged += args => OnAnswered?.Invoke(args.Text);
        _open = new Button { ToolTip = Loc.GetString("wg-file-suggestions"), Children = { WGFontAwesome.Label("chevron-down", 10) } };
        _open.OnPressed += _ => OpenList();

        AddChild(new Label { Text = Loc.GetString(prompt.Label), StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel } });
        AddChild(new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 4, Children = { _edit, _open } });

        _list = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        _scroll = new ScrollContainer { HScrollEnabled = false, ReturnMeasure = true, MaxHeight = MaxListHeight, Children = { _list } };
        _popup = new Popup { Children = { new PanelContainer { StyleClasses = { "BorderedWindowPanel" }, Children = { _scroll } } } };
        _popup.OnPopupHide += () => _popup.Orphan();
    }

    /// <summary>Shows an answer without raising <see cref="OnAnswered"/>.</summary>
    public void Show(string text)
    {
        if (_edit.Text != text)
            _edit.SetText(text);
    }

    public void SetEditable(bool editable)
    {
        _edit.Editable = editable;
        _open.Disabled = !editable;
    }

    /// <summary>Opens the suggestions under the line, or over it where there is no room below.</summary>
    public void OpenList()
    {
        _list.RemoveAllChildren();
        foreach (var suggestion in _suggestions())
        {
            var row = new Button { Text = suggestion, HorizontalExpand = true, TextAlign = Label.AlignMode.Left, StyleClasses = { StyleWolfgate.StyleClassLinkButton } };
            row.OnPressed += _ => Pick(suggestion);
            _list.AddChild(row);
        }

        if (Root == null || _popup.Parent != null)
            return;

        Root.ModalRoot.AddChild(_popup);
        _scroll.Measure(new Vector2(float.PositiveInfinity, MaxListHeight));
        var size = new Vector2(MathF.Max(Width, _scroll.DesiredSize.X + 16), MathF.Min(MaxListHeight, _scroll.DesiredSize.Y) + 16);

        // A list that goes over the line keeps this left edge, so it has to fit from here either way.
        var left = MathF.Max(0f, MathF.Min(_edit.GlobalPosition.X, Root.Width - size.X));
        var top = _edit.GlobalPosition.Y;
        _popup.Open(UIBox2.FromDimensions(new Vector2(left, top + _edit.Height + 2), size), altPosUp: new Vector2(left, top - 2));
    }

    private void Pick(string suggestion)
    {
        _popup.Close();
        Show(suggestion);
        OnAnswered?.Invoke(suggestion);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _popup.Close();
    }
}
