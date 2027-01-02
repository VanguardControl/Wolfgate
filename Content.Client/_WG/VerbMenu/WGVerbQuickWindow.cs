using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.VerbMenu;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;

namespace Content.Client._WG.VerbMenu;

/// <summary>Changes the quick buttons of the right-click menu for each kind of target. Every change is saved at once.</summary>
public sealed class WGVerbQuickWindow : DefaultWindow
{
    /// <summary>As wide as the row is in the menu, so it splits at the same number of buttons.</summary>
    private const float RowWidth = 284;

    private readonly WGVerbMenuSystem _verbs;
    private readonly IConfigurationManager _config;
    private readonly BoxContainer _kindRow;
    private readonly Dictionary<string, Button> _kinds = new();
    private readonly Label _hint;
    private readonly BoxContainer _actions;
    private List<string> _keys = new();
    private int? _picked;
    private bool _listens;

    /// <summary>The kind of target on show.</summary>
    public WGVerbTargetPrototype? Target { get; private set; }

    /// <summary>The row as it will look.</summary>
    public readonly WGVerbQuickButton[] Row = new WGVerbQuickButton[WGVerbMenuSystem.MaxQuick];

    /// <summary>The actions on show, by key. Pressing one puts it on the row.</summary>
    public readonly Dictionary<string, ContainerButton> Actions = new();

    public readonly ContainerButton Left;
    public readonly ContainerButton Right;
    public readonly ContainerButton Remove;
    public readonly LineEdit Search;
    public readonly Button Reset;
    public readonly WGWarnButton ResetAll;

    public WGVerbQuickWindow(WGVerbMenuSystem verbs, IConfigurationManager config)
    {
        _verbs = verbs;
        _config = config;
        Title = Loc.GetString("wg-verb-menu-window-title");
        MinSize = new Vector2(420, 380);
        SetSize = new Vector2(460, 560);

        _kindRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        var row = new WGVerbQuickRow { SetWidth = RowWidth, HorizontalAlignment = HAlignment.Center };
        for (var i = 0; i < Row.Length; i++)
        {
            var button = new WGVerbQuickButton(i);
            button.OnPressed += _ => Pick(button.Slot);
            Row[i] = button;
            row.AddChild(button);
        }

        _hint = new Label { HorizontalExpand = true, ClipText = true, StyleClasses = { WGVerbMenuTop.StyleClassSmall } };
        Left = WGVerbMenuTop.IconButton("arrow-left", "wg-verb-menu-edit-left", () => Move(-1));
        Right = WGVerbMenuTop.IconButton("arrow-right", "wg-verb-menu-edit-right", () => Move(1));
        Remove = WGVerbMenuTop.IconButton("trash", "wg-verb-menu-window-remove", RemovePicked);
        Search = new LineEdit { PlaceHolder = Loc.GetString("wg-verb-menu-window-search") };
        Search.OnTextChanged += _ => ListActions();
        _actions = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        Reset = new Button { Text = Loc.GetString("wg-verb-menu-window-reset"), HorizontalExpand = true };
        Reset.OnPressed += _ => Save(null);
        ResetAll = new WGWarnButton
        {
            Text = Loc.GetString("wg-verb-menu-window-reset-all"),
            Warning = Loc.GetString("wg-verb-menu-window-reset-all-warning"),
            HorizontalExpand = true,
        };
        ResetAll.OnConfirmed += _ =>
        {
            _picked = null;
            _verbs.ResetQuickRows();
            Refresh();
        };

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(6),
            Children =
            {
                _kindRow,
                row,
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    Children = { _hint, Left, Right, Remove },
                },
                Search,
                new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _actions } },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 6,
                    Children = { Reset, ResetAll },
                },
            },
        });

        OnOpen += () => Listen(true);
        OnClose += () => Listen(false);
    }

    /// <summary>Follows changes made in the menu while the window is open.</summary>
    private void Listen(bool on)
    {
        if (on == _listens)
            return;

        _listens = on;
        if (on)
            _config.OnValueChanged(WGVerbMenuCVars.QuickRows, OnRowsChanged);
        else
            _config.UnsubValueChanged(WGVerbMenuCVars.QuickRows, OnRowsChanged);
    }

    private void OnRowsChanged(string saved)
    {
        Refresh();
    }

    /// <summary>Shows the row of a kind of target.</summary>
    public void ShowTarget(WGVerbTargetPrototype target)
    {
        Target = target;
        _picked = null;
        FillKinds();
        Refresh();
    }

    private void FillKinds()
    {
        if (_kinds.Count == 0)
        {
            var group = new ButtonGroup();
            foreach (var target in _verbs.Targets)
            {
                var button = new Button { Text = Loc.GetString(target.Name), ToggleMode = true, Group = group, HorizontalExpand = true };
                button.OnPressed += _ => ShowTarget(target);
                _kinds[target.ID] = button;
                _kindRow.AddChild(button);
            }
        }

        if (Target != null && _kinds.TryGetValue(Target.ID, out var shown))
            shown.Pressed = true;
    }

    private void Refresh()
    {
        if (Target == null)
            return;

        _keys = _verbs.QuickRow(Target);
        if (_picked >= _keys.Count)
            _picked = null;

        var looks = _verbs.LooksOf(_keys);
        for (var i = 0; i < Row.Length; i++)
        {
            Row[i].Visible = i < _keys.Count;
            Row[i].SetPicked(i == _picked);
            if (i < _keys.Count)
                Row[i].Display(looks[i], _verbs.Describe(_keys[i]).Name, null, false);
        }

        _hint.Text = _picked is { } slot
            ? _verbs.Describe(_keys[slot]).Name
            : Loc.GetString(_keys.Count < WGVerbMenuSystem.MaxQuick ? "wg-verb-menu-window-hint" : "wg-verb-menu-window-full");
        SetOn(Left, _picked > 0);
        SetOn(Right, _picked < _keys.Count - 1);
        SetOn(Remove, _picked != null && _keys.Count > 1);
        ListActions();
    }

    private static void SetOn(ContainerButton button, bool on)
    {
        button.Disabled = !on;
        button.Modulate = on ? Color.White : Color.White.WithAlpha(0.45f);
    }

    private void ListActions()
    {
        _actions.RemoveAllChildren();
        Actions.Clear();
        var wanted = Search.Text.Trim();
        foreach (var (key, name) in _verbs.KnownActions())
        {
            if (!name.Contains(wanted, StringComparison.CurrentCultureIgnoreCase))
                continue;

            var taken = _keys.Contains(key);
            var row = MakeAction(key, name, taken);
            SetOn(row, taken || _keys.Count < WGVerbMenuSystem.MaxQuick);
            Actions[key] = row;
            _actions.AddChild(row);
        }

        if (Actions.Count == 0)
            _actions.AddChild(new Label { Text = Loc.GetString("wg-verb-menu-no-results"), StyleClasses = { WGVerbMenuTop.StyleClassSmall } });
    }

    private ContainerButton MakeAction(string key, string name, bool taken)
    {
        var content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Children =
            {
                new Control { SetWidth = 34, Children = { WGVerbQuickButton.MakeIcon(_verbs.LookOf(key), 13) } },
                new Label { Text = name, HorizontalExpand = true, ClipText = true, VerticalAlignment = VAlignment.Center },
            },
        };
        if (taken)
            content.AddChild(new Control { SetWidth = 28, Children = { WGVerbQuickButton.MakeIcon(new WGVerbLook("check", null), 11) } });

        var button = new ContainerButton { MinHeight = 30, Margin = new Thickness(0, 1), Children = { content } };
        button.SetOnlyStyleClass(WGVerbQuickButton.StyleClassQuick);
        button.OnPressed += _ => Choose(key);
        return button;
    }

    /// <summary>Puts an action at the end of the row. One that is there already is picked instead.</summary>
    private void Choose(string key)
    {
        var at = _keys.IndexOf(key);
        if (at >= 0)
        {
            Pick(at);
            return;
        }

        if (_keys.Count >= WGVerbMenuSystem.MaxQuick)
            return;

        _picked = _keys.Count;
        Save(_keys.Append(key).ToList());
    }

    private void Pick(int slot)
    {
        _picked = _picked == slot ? null : slot;
        Refresh();
    }

    private void Move(int by)
    {
        if (_picked is not { } slot || slot + by < 0 || slot + by >= _keys.Count)
            return;

        var keys = _keys.ToList();
        (keys[slot], keys[slot + by]) = (keys[slot + by], keys[slot]);
        _picked = slot + by;
        Save(keys);
    }

    private void RemovePicked()
    {
        if (_picked is not { } slot || _keys.Count <= 1)
            return;

        var keys = _keys.ToList();
        keys.RemoveAt(slot);
        _picked = null;
        Save(keys);
    }

    private void Save(List<string>? keys)
    {
        if (Target == null)
            return;

        if (keys == null)
            _picked = null;

        // The row can end up as it was saved, and then nothing says that it changed.
        _verbs.SetQuickRow(Target, keys);
        Refresh();
    }
}
