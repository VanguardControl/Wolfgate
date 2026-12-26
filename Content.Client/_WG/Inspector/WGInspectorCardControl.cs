using System.Text;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Administration.Managers;
using Content.Shared._WG.Inspector;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Inspector;

/// <summary>Draws a component's card from what the server sent. Cards need no code of their own on the client.</summary>
public sealed partial class WGInspectorCardControl : BoxContainer
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly List<Label> _texts = new();
    private readonly Dictionary<string, LineEdit> _numbers = new();
    private string _built = string.Empty;

    /// <summary>Raised when a button is pressed: the button, the prototype picked and the number typed.</summary>
    public event Action<WGInspectorCardButton, string, string>? OnAct;

    public event Action<NetEntity>? OnOpenEntity;

    public WGInspectorCardControl()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        SeparationOverride = 2;
        Margin = new Thickness(0, 0, 0, 8);
    }

    /// <summary>Shows a card, or nothing. Only its texts change while its lines and buttons stay the same.</summary>
    public void Display(WGInspectorCardState? card, bool canChange)
    {
        Visible = card != null;
        if (card == null)
            return;

        var shape = Shape(card, canChange);
        if (shape != _built)
        {
            _built = shape;
            Build(card, canChange);
        }

        for (var i = 0; i < card.Lines.Count; i++)
        {
            _texts[i].Text = card.Lines[i].Text;
            _texts[i].ToolTip = card.Lines[i].Text;
        }
    }

    private void Build(WGInspectorCardState card, bool canChange)
    {
        var typed = new Dictionary<string, string>();
        foreach (var (key, field) in _numbers)
        {
            typed[key] = field.Text;
        }

        RemoveAllChildren();
        _texts.Clear();
        _numbers.Clear();
        AddChild(WGInspectorUi.Heading(card.Title));
        foreach (var line in card.Lines)
        {
            var text = WGInspectorUi.Line(string.Empty);
            text.MouseFilter = MouseFilterMode.Stop;
            _texts.Add(text);
            var row = WGInspectorUi.Row(text);
            row.Margin = new Thickness(line.Depth * 14, 0, 0, 0);
            if (line.Link is { } link)
                row.AddChild(WGInspectorUi.Icon("magnifying-glass", Loc.GetString("wg-inspector-open-entity"), () => OnOpenEntity?.Invoke(link)));

            foreach (var button in line.Buttons)
            {
                AddButton(row, button, canChange, typed);
            }

            AddChild(row);
        }
    }

    private void AddButton(BoxContainer row, WGInspectorCardButton button, bool canChange, Dictionary<string, string> typed)
    {
        LineEdit? number = null;
        if (button.Input is WGInspectorInput.Number or WGInspectorInput.PrototypeAndNumber)
        {
            var key = $"{button.Action}\n{button.Target}";
            number = new LineEdit { Text = typed.GetValueOrDefault(key, button.Number), SetWidth = 80, Editable = canChange };
            _numbers[key] = number;
            row.AddChild(number);
        }

        void Press()
        {
            var typedNumber = number?.Text ?? string.Empty;
            if (button.Input is not (WGInspectorInput.Prototype or WGInspectorInput.PrototypeAndNumber))
            {
                OnAct?.Invoke(button, string.Empty, typedNumber);
                return;
            }

            var choices = WGInspectorPicker.Prototypes(_prototypes, button.ProtoKind ?? string.Empty);
            new WGInspectorPicker(button.Label, choices, id => OnAct?.Invoke(button, id, typedNumber)).OpenCentered();
        }

        Button control;
        if (button.Warning is { } warning)
        {
            var warn = new WGWarnButton { Text = button.Label, Warning = warning };
            warn.OnConfirmed += _ => Press();
            control = warn;
        }
        else
        {
            control = WGInspectorUi.Text(button.Label, Press);
        }

        var allowed = canChange && (button.Needs == 0 || _admin.HasFlag(button.Needs));
        control.Disabled = !allowed;
        if (!allowed)
            control.ToolTip = Loc.GetString("wg-inspector-refuse-needs", ("flag", (canChange ? button.Needs : WGInspectorPermissions.Change).ToString()));

        if (button.Icon is { } icon)
            row.AddChild(WGFontAwesome.Label(icon));

        row.AddChild(control);
    }

    /// <summary>Everything about a card but its texts.</summary>
    private static string Shape(WGInspectorCardState card, bool canChange)
    {
        var shape = new StringBuilder();
        shape.Append(card.Component);
        shape.Append(canChange);
        foreach (var line in card.Lines)
        {
            shape.Append('\n');
            shape.Append(line.Depth);
            shape.Append(' ');
            shape.Append(line.Link?.ToString() ?? string.Empty);
            foreach (var button in line.Buttons)
            {
                shape.Append('\t');
                shape.Append(button.Action);
                shape.Append(' ');
                shape.Append(button.Target);
                shape.Append(' ');
                shape.Append(button.Label);
            }
        }

        return shape.ToString();
    }
}
