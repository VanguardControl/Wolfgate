using System.Linq;
using System.Numerics;
using System.Text;
using Content.Client._WG.Inspector.Editors;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Inspector;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Reflection;

namespace Content.Client._WG.Inspector;

/// <summary>
/// The Inspector: the components of one entity on the left, the values of the one picked on the right, with the server's
/// and the client's side by side. It asks the server again while it is open and live, for what is shown and no more.
/// </summary>
public sealed partial class WGInspectorWindow : DefaultWindow, IWGInspectorRowOwner
{
    /// <summary>How often a live window asks again.</summary>
    private static readonly TimeSpan LiveInterval = TimeSpan.FromSeconds(1);

    /// <summary>The same with a search or the filter on, which make the server go through every component.</summary>
    private static readonly TimeSpan SearchInterval = TimeSpan.FromSeconds(3);

    /// <summary>How long the search waits for the next letter.</summary>
    private static readonly TimeSpan TypingDelay = TimeSpan.FromSeconds(0.35);

    /// <summary>How long an answer may take before the window asks again anyway.</summary>
    private static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(5);

    [Dependency] private IDynamicTypeFactory _factory = default!;
    [Dependency] private IReflectionManager _reflection = default!;

    private readonly NetEntity _entity;
    private readonly WGInspectorSystem _system;
    private readonly WGInspectorEditors _editors;

    private readonly Label _name = WGInspectorUi.Line(string.Empty, "LabelHeading");
    private readonly Button _panel;
    private readonly Button _live;
    private readonly Button _different;
    private readonly LineEdit _search;
    private readonly BoxContainer _components = MakeList();
    private readonly Button _addComponent;
    private readonly Label _component = WGInspectorUi.Line(string.Empty, "LabelHeading");
    private readonly Button _restore;
    private readonly WGWarnButton _removeComponent;
    private readonly WGInspectorCardControl _card = new();
    private readonly BoxContainer _header;
    private readonly BoxContainer _pins = MakeList();
    private readonly BoxContainer _rows = MakeList();
    private readonly Label _empty = WGInspectorUi.Line(string.Empty, "LabelSubText");
    private readonly BoxContainer _history = MakeList();
    private readonly WGInspectorNote _result = new();

    private readonly Dictionary<string, WGInspectorRowControl> _rowControls = new();
    private readonly Dictionary<string, WGInspectorRowControl> _pinControls = new();
    private readonly Dictionary<string, WGInspectorPath> _open = new();
    private readonly Dictionary<string, WGInspectorPath> _pinned = new();

    private WGInspectorView? _view;
    private WGInspectorManyWindow? _many;
    private string? _picked;
    private string _componentShape = string.Empty;
    private string _historyShape = string.Empty;
    private HashSet<string> _clientComponents = new();
    private List<string> _clientFields = new();
    private string? _clientFieldsOf;
    private int _sequence;
    private bool _waiting;
    private TimeSpan _asked;
    private TimeSpan? _typedAt;
    private TimeSpan _now;

    /// <summary>The values shown, by their path's key, for tests.</summary>
    public IReadOnlyDictionary<string, WGInspectorRowControl> Rows => _rowControls;

    /// <summary>What the window showed last, for tests.</summary>
    public WGInspectorView? Current => _view;

    public WGInspectorWindow(NetEntity entity, WGInspectorSystem system)
    {
        IoCManager.InjectDependencies(this);
        _entity = entity;
        _system = system;
        _editors = new WGInspectorEditors(_reflection, _factory);
        Title = Loc.GetString("wg-inspector-title", ("entity", entity.ToString()));
        MinSize = new Vector2(760, 420);
        SetSize = new Vector2(1080, 700);

        _panel = WGInspectorUi.Text(Loc.GetString("wg-inspector-player-panel"), () =>
        {
            if (_view?.Player is { } player)
                _system.OpenPlayerPanel(player);
        });
        _panel.Visible = false;
        _live = Switch("wg-inspector-live", "wg-inspector-live-tooltip", true);
        _different = Switch("wg-inspector-different", "wg-inspector-different-tooltip", false);
        _different.OnPressed += _ => Refresh();
        _search = new LineEdit { PlaceHolder = Loc.GetString("wg-inspector-search"), HorizontalExpand = true };
        _search.OnTextChanged += _ =>
        {
            _typedAt = _now;
            ShowRows();
        };

        var refresh = WGInspectorUi.Icon("arrows-rotate", Loc.GetString("wg-inspector-refresh"), Refresh);
        var engine = WGInspectorUi.Text(Loc.GetString("wg-inspector-engine"), () => _system.OpenEngineWindow(_entity));
        engine.ToolTip = Loc.GetString("wg-inspector-engine-tooltip");

        _addComponent = WGInspectorUi.Text(Loc.GetString("wg-inspector-component-add"), () => _system.Send(new WGInspectorAddableRequest { Entity = _entity }));
        _restore = WGInspectorUi.Text(Loc.GetString("wg-inspector-component-restore"), () => ChangeComponent(true));
        _removeComponent = new WGWarnButton { Text = Loc.GetString("wg-inspector-component-remove"), VerticalAlignment = VAlignment.Center };
        _removeComponent.OnConfirmed += _ => ChangeComponent(false);

        _header = WGInspectorUi.Row(
            new Label { Text = Loc.GetString("wg-inspector-column-field"), StyleClasses = { "LabelKeyText" }, SetWidth = WGInspectorRowControl.NameWidth + 34 },
            WGInspectorUi.Line(Loc.GetString("wg-inspector-column-server"), "LabelKeyText"),
            new Label { Text = Loc.GetString("wg-inspector-column-client"), StyleClasses = { "LabelKeyText" }, SetWidth = WGInspectorRowControl.ClientWidth });

        _card.OnAct += (button, prototype, number) => _system.Send(new WGInspectorCardRequest
        {
            Entity = _entity,
            Component = _picked ?? string.Empty,
            Action = button.Action,
            Target = button.Target,
            Prototype = prototype,
            Number = number,
        });
        _card.OnOpenEntity += OpenEntity;

        var left = WGInspectorUi.Column(Scroll(_components), _addComponent);
        left.HorizontalExpand = false;
        left.SetWidth = 250;
        var right = WGInspectorUi.Column(
            WGInspectorUi.Row(_component, _restore, _removeComponent),
            Scroll(WGInspectorUi.Column(
                _card,
                _header,
                _pins,
                _rows,
                _empty,
                WGInspectorUi.Heading(Loc.GetString("wg-inspector-history")),
                _history)));
        var body = WGInspectorUi.Row(left, right);
        body.VerticalExpand = true;
        body.SeparationOverride = 8;
        Contents.AddChild(WGInspectorUi.Column(
            WGInspectorUi.Row(_name, _panel, engine),
            WGInspectorUi.Row(_search, _different, _live, refresh),
            body,
            _result));

        OnClose += () => _many?.Close();
    }

    private static BoxContainer MakeList()
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 2 };
    }

    private static ScrollContainer Scroll(Control content)
    {
        return new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true, Children = { content } };
    }

    private static Button Switch(string label, string tooltip, bool on)
    {
        return new Button { Text = Loc.GetString(label), ToolTip = Loc.GetString(tooltip), ToggleMode = true, Pressed = on };
    }

    /// <summary>Asks the server for what is shown.</summary>
    public void Refresh()
    {
        _waiting = true;
        _asked = _now;
        _typedAt = null;
        _system.Send(new WGInspectorViewRequest
        {
            Sequence = ++_sequence,
            Entity = _entity,
            Component = _picked,
            Open = _open.Values.Where(path => path.Component == _picked).ToList(),
            Pins = _pinned.Values.ToList(),
            Search = _search.Text,
            OnlyDifferent = _different.Pressed,
        });
    }

    /// <summary>Called every frame: asks again once it is time.</summary>
    public void Tick(TimeSpan now)
    {
        // The first request went out before the window knew the time.
        if (_now == TimeSpan.Zero)
            _asked = now;

        _now = now;
        if (_typedAt is { } typed)
        {
            if (now - typed >= TypingDelay)
                Refresh();

            return;
        }

        if (!_live.Pressed || _view is { Gone: true } || _waiting && now - _asked < AnswerTimeout)
            return;

        var searching = _different.Pressed || _search.Text.Trim().Length > 0;
        if (now - _asked >= (searching ? SearchInterval : LiveInterval))
            Refresh();
    }

    /// <summary>Shows what the server answered, unless a newer request is on its way.</summary>
    public void Apply(WGInspectorView view)
    {
        if (view.Sequence != _sequence)
            return;

        _waiting = false;
        _view = view;
        if (view.Gone)
        {
            _result.Say(Loc.GetString("wg-inspector-refuse-gone"), WGInspectorUi.Skin.Danger);
            _addComponent.Disabled = _removeComponent.Disabled = _restore.Disabled = true;
            return;
        }

        _name.Text = Loc.GetString("wg-inspector-name-line",
            ("name", view.Name),
            ("prototype", view.Prototype ?? Loc.GetString("wg-inspector-none")));
        _panel.Visible = view.Player != null;
        _addComponent.Disabled = !view.CanChange;
        if (!view.CanChange)
            _result.Say(Loc.GetString("wg-inspector-look-only"), WGInspectorUi.Skin.TextMuted);

        _clientComponents = _system.ClientValues.Components(_entity);
        foreach (var component in view.Components)
        {
            _clientComponents.Remove(component.Name);
        }

        ShowComponents(view);
        if (_picked == null && view.Components.FirstOrDefault(component => component.Hit) is { } first)
        {
            Pick(first.Name);
            return;
        }

        ShowRows();
        ShowHistory(view);
    }

    /// <summary>Lists the components that the search and the filter leave, the client's own ones last.</summary>
    private void ShowComponents(WGInspectorView view)
    {
        var search = _search.Text.Trim();
        var clientOnly = _different.Pressed
            ? new List<string>()
            : _clientComponents.Where(name => Matches(name, search)).OrderBy(name => name).ToList();

        var shape = new StringBuilder();
        shape.Append(_picked ?? string.Empty);
        foreach (var component in view.Components)
        {
            if (!component.Hit)
                continue;

            shape.Append('\n');
            shape.Append(component.Name);
            shape.Append((int) component.Origin);
        }

        shape.Append('\t');
        shape.Append(string.Join("\n", clientOnly));
        var built = shape.ToString();
        if (built == _componentShape)
            return;

        _componentShape = built;
        _components.RemoveAllChildren();
        foreach (var component in view.Components.Where(component => component.Hit))
        {
            var note = component.Origin switch
            {
                WGInspectorOrigin.Added => Loc.GetString("wg-inspector-origin-added"),
                WGInspectorOrigin.Missing => Loc.GetString("wg-inspector-origin-missing"),
                _ => component.Fields.ToString(),
            };
            _components.AddChild(MakeComponent(component.Name, note));
        }

        foreach (var name in clientOnly)
        {
            _components.AddChild(MakeComponent(name, Loc.GetString("wg-inspector-origin-client")));
        }

        if (_components.ChildCount == 0)
            _components.AddChild(WGInspectorUi.Line(Loc.GetString("wg-inspector-nothing"), "LabelSubText"));
    }

    private Button MakeComponent(string name, string note)
    {
        var button = new Button
        {
            ToggleMode = true,
            Pressed = name == _picked,
            ToolTip = name,
            HorizontalExpand = true,
            Children =
            {
                WGInspectorUi.Row(
                    WGInspectorUi.Line(WGInspectorFormat.Words(name)),
                    new Label { Text = note, StyleClasses = { "LabelSubText" } }),
            },
        };
        button.OnPressed += _ => Pick(name);
        return button;
    }

    /// <summary>Shows the values of a component.</summary>
    public void Pick(string component)
    {
        _picked = component;
        _componentShape = string.Empty;
        _removeComponent.Disarm();
        if (_view != null)
            ShowComponents(_view);

        Refresh();
    }

    /// <summary>Lists the values that the search and the filter leave.</summary>
    private void ShowRows()
    {
        if (_view is not { Gone: false } view)
            return;

        var row = view.Components.Find(component => component.Name == _picked);
        var onServer = row != null && row.Origin != WGInspectorOrigin.Missing;
        _component.Text = _picked == null ? string.Empty : WGInspectorFormat.Words(_picked);
        _restore.Visible = row is { Origin: WGInspectorOrigin.Missing } && view.CanChange;
        _removeComponent.Visible = onServer && row!.CanRemove && view.CanChange;
        _removeComponent.Warning = Loc.GetString(
            row?.Origin == WGInspectorOrigin.Added ? "wg-inspector-component-warning-added" : "wg-inspector-component-warning",
            ("component", _component.Text ?? string.Empty));

        // An answer from before another component was picked has the wrong values.
        var current = view.Component == _picked;
        _card.Display(current ? view.Card : null, view.CanChange);

        Fill(_pins, _pinControls, view.Pins, true);
        var rows = !current ? new List<WGInspectorRow>() : onServer ? Filter(view.Rows) : ClientRows();
        Fill(_rows, _rowControls, rows, false);
        _header.Visible = rows.Count > 0 || view.Pins.Count > 0;
        _empty.Visible = rows.Count == 0 && _picked != null;
        _empty.Text = Loc.GetString(row?.Origin == WGInspectorOrigin.Missing ? "wg-inspector-component-missing" : "wg-inspector-nothing");
    }

    /// <summary>
    /// Leaves the values the search or the filter asks for, with everything above and below them. A search that finds
    /// the component by its name shows all of it.
    /// </summary>
    private List<WGInspectorRow> Filter(List<WGInspectorRow> rows)
    {
        var search = _search.Text.Trim();
        if (_picked != null && Matches(_picked, search))
            search = string.Empty;

        if (search.Length == 0 && !_different.Pressed)
            return rows;

        var kept = new List<WGInspectorRow>();
        for (var i = 0; i < rows.Count; i++)
        {
            // A field and what is open below it stand or fall together.
            var end = i + 1;
            while (end < rows.Count && rows[end].Depth > 0)
            {
                end++;
            }

            var group = rows.GetRange(i, end - i);
            if ((!_different.Pressed || group[0].Differs)
                && (search.Length == 0 || group.Exists(row => Matches(row.Name, search) || Contains(row.Value.Text, search) || Contains(row.LinkName, search))))
                kept.AddRange(group);

            i = end - 1;
        }

        return kept;
    }

    private static bool Matches(string name, string search)
    {
        return search.Length == 0 || Contains(name, search) || Contains(WGInspectorFormat.Words(name), search);
    }

    private static bool Contains(string? text, string search)
    {
        return text != null && text.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Rows for a component that only the client has: names, with an empty server value.</summary>
    private List<WGInspectorRow> ClientRows()
    {
        if (_picked == null || !_clientComponents.Contains(_picked))
            return new List<WGInspectorRow>();

        if (_clientFieldsOf != _picked)
        {
            _clientFieldsOf = _picked;
            _clientFields = _system.ClientValues.Fields(_entity, _picked);
        }

        var search = Matches(_picked, _search.Text.Trim()) ? string.Empty : _search.Text.Trim();
        return _clientFields
            .Where(name => Matches(name, search))
            .Select(name => new WGInspectorRow
            {
                Path = new WGInspectorPath { Component = _picked, Steps = new[] { name } },
                Name = name,
                Value = new WGInspectorValue { Text = "-", Cut = true },
            })
            .ToList();
    }

    /// <summary>
    /// Puts rows into a list. A value that was there before keeps its control, and with it what is typed in it and the
    /// keyboard; the list is only laid out anew when its values are others than before.
    /// </summary>
    private void Fill(BoxContainer list, Dictionary<string, WGInspectorRowControl> controls, List<WGInspectorRow> rows, bool pins)
    {
        var same = list.ChildCount == rows.Count;
        var wanted = new List<WGInspectorRowControl>();
        var keys = new HashSet<string>();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var key = row.Path.Key;
            if (!keys.Add(key))
                continue;

            if (!controls.TryGetValue(key, out var control))
                controls[key] = control = new WGInspectorRowControl(this, _editors);

            control.Display(row, _system.ClientValues.Read(_entity, row.Path), _pinned.ContainsKey(key), pins);
            wanted.Add(control);
            same = same && list.GetChild(i) == control;
        }

        foreach (var key in controls.Keys.ToList())
        {
            if (!keys.Contains(key))
                controls.Remove(key);
        }

        if (same)
            return;

        var focused = UserInterfaceManager.KeyboardFocused;
        list.RemoveAllChildren();
        foreach (var control in wanted)
        {
            list.AddChild(control);
        }

        if (focused is LineEdit { VisibleInTree: true } field && !field.HasKeyboardFocus() && field.Editable)
            field.GrabKeyboardFocus();
    }

    private void ShowHistory(WGInspectorView view)
    {
        var shape = new StringBuilder();
        shape.Append(view.CanChange);
        foreach (var change in view.History)
        {
            shape.Append(' ');
            shape.Append(change.Id);
        }

        var built = shape.ToString();
        if (built == _historyShape)
            return;

        _historyShape = built;
        _history.RemoveAllChildren();
        foreach (var change in view.History)
        {
            var text = change.Old.Length == 0 && change.New.Length == 0
                ? change.Text
                : Loc.GetString("wg-inspector-history-line", ("field", change.Text), ("old", change.Old), ("new", change.New));
            var line = WGInspectorUi.Line(text);
            line.ToolTip = text;
            line.MouseFilter = MouseFilterMode.Stop;
            var row = WGInspectorUi.Row(line);
            var id = change.Id;
            if (change.CanUndo && view.CanChange)
                row.AddChild(WGInspectorUi.Text(Loc.GetString("wg-inspector-undo"), () => _system.Send(new WGInspectorUndoRequest { Entity = _entity, Id = id })));

            _history.AddChild(row);
        }

        if (view.History.Count == 0)
            _history.AddChild(WGInspectorUi.Line(Loc.GetString("wg-inspector-history-empty"), "LabelSubText"));
    }

    /// <summary>Shows how a request went, on its row if it was about a value.</summary>
    public void ShowResult(WGInspectorResult result)
    {
        var skin = WGInspectorUi.Skin;
        _result.Say(result.Text, result.Ok ? skin.Good : skin.Danger);
        if (result.Path?.Key is { } key)
        {
            if (_rowControls.TryGetValue(key, out var row))
                row.ShowResult(result.Ok, result.Text);

            if (_pinControls.TryGetValue(key, out var pin))
                pin.ShowResult(result.Ok, result.Text);
        }

        Refresh();
    }

    /// <summary>Lets the player pick a component to add.</summary>
    public void PickComponent(string[] components)
    {
        var choices = components.Select(name => new WGInspectorChoice(name, string.Empty)).ToList();
        new WGInspectorPicker(Loc.GetString("wg-inspector-component-add-title"), choices, name =>
        {
            _picked = name;
            _system.Send(new WGInspectorComponentRequest { Entity = _entity, Component = name, Add = true });
        }).OpenCentered();
    }

    /// <summary>Hands the entities a change to many would reach to its window.</summary>
    public void ShowMany(WGInspectorMany many)
    {
        _many?.Display(many);
    }

    private void ChangeComponent(bool add)
    {
        if (_picked != null)
            _system.Send(new WGInspectorComponentRequest { Entity = _entity, Component = _picked, Add = add });
    }

    public void Change(WGInspectorRowControl control, WGInspectorOp op, string? text, string key = "")
    {
        _system.Send(new WGInspectorChangeRequest
        {
            Entity = _entity,
            Path = control.Row.Path,
            Op = op,
            Text = text ?? string.Empty,
            Null = text == null,
            Key = key,
            Expected = control.Expected,
        });
    }

    public void Toggle(WGInspectorRow row)
    {
        var key = row.Path.Key;
        if (!_open.Remove(key))
            _open[key] = row.Path;

        Refresh();
    }

    public void Pin(WGInspectorRow row)
    {
        var key = row.Path.Key;
        if (!_pinned.Remove(key))
            _pinned[key] = row.Path;

        Refresh();
    }

    public void AskMany(WGInspectorRow row)
    {
        _many?.Close();
        var window = new WGInspectorManyWindow(_entity, row, _system);
        window.OnClose += () =>
        {
            if (_many == window)
                _many = null;
        };
        _many = window;
        window.OpenCentered();
    }

    public void OpenEntity(NetEntity entity)
    {
        _system.Open(entity);
    }
}
