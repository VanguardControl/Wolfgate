using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Content.Client._WG.FontAwesome;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Surgery;
using JetBrains.Annotations;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Surgery;

/// <summary>
/// Operating computer: patient state and possible operations side by side, plus a resizable,
/// skin-styled operation catalogue and research server selector.
/// </summary>
[UsedImplicitly]
public sealed partial class OperatingComputerBui : BoundUserInterface
{
    private readonly WGSurgeryTheme _theme;
    private readonly SpriteSystem _sprites;

    private OperatingComputerWindow? _window;
    private OperatingComputerState? _state;

    private readonly HashSet<string> _pins = new();
    private int _tab;
    private string _search = string.Empty;
    private string _filterTool = string.Empty;
    private int _sortMode;
    private int _typeFilter; // 0 all, 1 organic, 2 mechanical
    private bool _typeFilterTouched;

    private BoxContainer? _host;
    private BoxContainer? _catalogList;
    private ScrollContainer? _patientScroll;
    private ScrollContainer? _operationsScroll;
    private ScrollContainer? _catalogScroll;
    private WGSurgeryButton? _serverButton;
    private OperatingComputerServerWindow? _serverWindow;
    private WGSurgeryButton? _toolFilterButton;
    private string _catalogSignature = string.Empty;
    private readonly List<(Control Control, bool Mechanic, bool Organic)> _catalogEntries = new();
    private readonly List<(WGSurgeryButton Button, int Index)> _tabButtons = new();
    private readonly List<(WGSurgeryButton Button, int Filter)> _filterButtons = new();

    /// <summary>Last state received, exposed for integration tests.</summary>
    public OperatingComputerState? CurrentState => _state;

    /// <summary>The open window, exposed for integration tests.</summary>
    public OperatingComputerWindow? CurrentWindow => _window;

    public OperatingComputerBui(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _theme = new WGSurgeryTheme();
        _sprites = EntMan.System<SpriteSystem>();
    }

    protected override void Open()
    {
        base.Open();

        if (State is OperatingComputerState initialState)
        {
            _state = initialState;
            UpdateDefaultTypeFilter(initialState);
        }

        _window = new OperatingComputerWindow();
        _window.OnClose += Close;
        ApplyWindowTheme();
        _window.OpenCentered();
        BuildShell();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not OperatingComputerState dynamicState)
            return;

        _state = dynamicState;
        UpdateDefaultTypeFilter(dynamicState);

        if (_window == null)
            return;

        if (_host == null)
        {
            BuildShell();
            return;
        }

        RefreshCurrentTab();
        RefreshServerWindow();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            if (_serverWindow is IDisposable serverWindow)
                serverWindow.Dispose();
            if (_window is IDisposable window)
                window.Dispose();
        }
    }

    private void UpdateDefaultTypeFilter(OperatingComputerState state)
    {
        if (_typeFilterTouched || !state.HasPatient)
            return;

        var wanted = state.PatientMechanical ? 2 : 1;
        if (_typeFilter != wanted)
            _typeFilter = wanted;
    }

    private void ApplyWindowTheme()
    {
        if (_window == null)
            return;

        _window.Backdrop.PanelOverride = _theme.WindowBox();
        _window.HeaderPanel.PanelOverride = _theme.HeaderBox();
        _window.HeaderTitle.Text = Loc.GetString("operating-computer-title");
        _window.HeaderTitle.FontOverride = _theme.Display(15);
        _window.HeaderTitle.FontColorOverride = _theme.Accent;
        _window.CloseButton.ModulateSelfOverride = _theme.Text;
    }

    private void BuildShell()
    {
        if (_window == null || _state == null)
            return;

        ApplyWindowTheme();

        var body = _window.Body;
        body.RemoveAllChildren();
        _catalogList = null;
        _tabButtons.Clear();
        _filterButtons.Clear();

        body.AddChild(BuildToolbar());
        body.AddChild(new Control { MinSize = new Vector2(0, 8) });

        _host = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        body.AddChild(_host);
        body.AddChild(BuildFooter());

        ShowTab();
    }

    private Control BuildToolbar()
    {
        var bar = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 6,
        };

        AddTabButton(bar, Loc.GetString("operating-computer-tab-patient"), 0);
        AddTabButton(bar, Loc.GetString("operating-computer-tab-catalog"), 1);

        bar.AddChild(new Control { HorizontalExpand = true });

        _serverButton = new WGSurgeryButton(_theme, string.Empty)
        {
            MinSize = new Vector2(210, 28),
            ToolTip = Loc.GetString("operating-computer-server-tooltip"),
        };
        _serverButton.Label.FontOverride = _theme.Mono(10);
        _serverButton.OnPressed += _ => OpenServerSelector();
        bar.AddChild(_serverButton);
        RefreshServerButton();

        return bar;
    }

    private void AddTabButton(BoxContainer bar, string text, int index)
    {
        var button = new WGSurgeryButton(_theme, text, accent: _tab == index)
        {
            MinSize = new Vector2(160, 28),
        };
        button.Label.FontOverride = _theme.Display(12);
        button.OnPressed += _ =>
        {
            _tab = index;
            ShowTab();
        };
        _tabButtons.Add((button, index));
        bar.AddChild(button);
    }

    private void RefreshServerButton()
    {
        if (_serverButton == null || _state == null)
            return;

        var index = Array.IndexOf(_state.ServerIds, _state.SelectedServerId);
        var name = index >= 0 && index < _state.ServerNames.Length
            ? _state.ServerNames[index]
            : Loc.GetString("operating-computer-server-none");
        _serverButton.Text = Loc.GetString("operating-computer-server-button", ("server", name));
        _serverButton.SetAccent(_state.SelectedServerId >= 0);
    }

    private void OpenServerSelector()
    {
        if (_state == null)
            return;

        if (_serverWindow == null)
        {
            _serverWindow = new OperatingComputerServerWindow();
            _serverWindow.OnServerSelected += serverId =>
            {
                SendMessage(new OperatingComputerSelectServerMessage(serverId));
                _serverWindow?.Close();
            };
        }

        RefreshServerWindow();
        if (_serverWindow.IsOpen)
            _serverWindow.MoveToFront();
        else
            _serverWindow.OpenCentered();
    }

    private void RefreshServerWindow()
    {
        if (_state == null || _serverWindow == null)
            return;

        _serverWindow.Populate(_state.ServerIds, _state.ServerNames, _state.SelectedServerId);
    }

    private void ShowTab()
    {
        if (_window == null || _host == null || _state == null)
            return;

        foreach (var (button, index) in _tabButtons)
            button.SetAccent(_tab == index);

        _host.RemoveAllChildren();
        _catalogEntries.Clear();
        _catalogList = null;
        _catalogScroll = null;
        _patientScroll = null;
        _operationsScroll = null;
        _toolFilterButton = null;
        _filterButtons.Clear();

        if (_tab == 0)
        {
            _host.AddChild(BuildPatient());
        }
        else
        {
            _catalogSignature = CatalogSignature();
            _host.AddChild(BuildCatalog());
        }

        RefreshServerButton();
        RefreshServerWindow();
    }

    private void RefreshCurrentTab()
    {
        if (_host == null)
            return;

        if (_tab == 0)
        {
            var patientScroll = _patientScroll?.VScroll ?? 0f;
            var operationsScroll = _operationsScroll?.VScroll ?? 0f;
            _host.RemoveAllChildren();
            _catalogEntries.Clear();
            _catalogList = null;
            _catalogScroll = null;
            _patientScroll = null;
            _operationsScroll = null;
            _host.AddChild(BuildPatient());
            if (_patientScroll != null)
                RestoreScroll(_patientScroll, patientScroll);
            if (_operationsScroll != null)
                RestoreScroll(_operationsScroll, operationsScroll);
            RefreshServerButton();
            RefreshServerWindow();
            return;
        }

        RefreshCatalogIfChanged();
        RefreshServerButton();
        RefreshServerWindow();
    }

    private void RestoreScroll(ScrollContainer scroll, float value)
    {
        if (value <= 0f)
            return;

        Timer.Spawn(TimeSpan.FromMilliseconds(1), () =>
        {
            if (scroll.Parent != null)
                scroll.VScroll = value;
        });
    }

    private Control BuildPatient()
    {
        if (_state == null)
            return new Control();

        if (!_state.HasTable)
            return NoticeBlock(Loc.GetString("operating-computer-no-table"), _theme.Caution);

        if (!_state.HasPatient)
            return NoticeBlock(Loc.GetString("operating-computer-no-patient"), _theme.Danger);

        var columns = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 10,
        };

        var left = Block(Loc.GetString("operating-computer-tab-patient"), BuildVitals());
        left.MinSize = new Vector2(500, 0);
        left.HorizontalExpand = true;
        left.SizeFlagsStretchRatio = 2f;
        columns.AddChild(left);

        var right = BuildPossibleOperations();
        right.HorizontalExpand = true;
        right.SizeFlagsStretchRatio = 1f;
        columns.AddChild(right);
        return columns;
    }

    private Control BuildVitals()
    {
        if (_state == null)
            return new Control();

        var scroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(0, 0, 4, 0),
        };
        _patientScroll = scroll;

        var stack = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 4,
        };
        scroll.AddChild(stack);

        stack.AddChild(LabeledValue(Loc.GetString("operating-computer-state"), _state.PatientState,
            _theme.StateColor(_state.PatientStateColor)));
        stack.AddChild(LabeledValue(Loc.GetString("operating-computer-blood-type"),
            string.IsNullOrEmpty(_state.BloodType) ? "—" : _state.BloodType, _theme.Text));

        stack.AddChild(Rule());
        stack.AddChild(SectionTitle(Loc.GetString("operating-computer-health")));

        var healthRatio = _state.MaxHealth > 0f ? _state.Health / _state.MaxHealth : 0f;
        var healthColor = healthRatio >= 0.6f ? _theme.Good : healthRatio >= 0.3f ? _theme.Caution : _theme.Danger;
        stack.AddChild(BarRow(Loc.GetString("operating-computer-health"), _state.Health, _state.MaxHealth,
            healthColor, $"{MathF.Round(Math.Clamp(healthRatio, 0f, 1f) * 100f)}%"));

        var bloodRatio = _state.StandardBloodLevel > 0f ? _state.BloodLevel / _state.StandardBloodLevel : 0f;
        var bloodColor = bloodRatio >= 0.7f ? _theme.Good : bloodRatio >= 0.45f ? _theme.Caution : _theme.Danger;
        stack.AddChild(BarRow(Loc.GetString("operating-computer-blood-level"), _state.BloodLevel,
            _state.StandardBloodLevel, bloodColor, $"{MathF.Round(Math.Clamp(bloodRatio, 0f, 1f) * 100f)}%"));

        stack.AddChild(Rule());
        stack.AddChild(SectionTitle(Loc.GetString("operating-computer-damage")));
        stack.AddChild(BarRow(Loc.GetString("operating-computer-brute"), _state.Brute, _state.MaxHealth,
            _theme.Danger, MathF.Round(_state.Brute).ToString()));
        stack.AddChild(BarRow(Loc.GetString("operating-computer-burn"), _state.Burn, _state.MaxHealth,
            _theme.Caution, MathF.Round(_state.Burn).ToString()));
        stack.AddChild(BarRow(Loc.GetString("operating-computer-toxin"), _state.Toxin, _state.MaxHealth,
            _theme.Good, MathF.Round(_state.Toxin).ToString()));
        stack.AddChild(BarRow(Loc.GetString("operating-computer-respiratory"), _state.Oxy, _state.MaxHealth,
            _theme.Accent, MathF.Round(_state.Oxy).ToString()));

        stack.AddChild(Rule());
        stack.AddChild(BuildZoneAndState());
        return scroll;
    }

    private Control BuildZoneAndState()
    {
        if (_state == null)
            return new Control();

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            Margin = new Thickness(0, 4, 0, 0),
            SeparationOverride = 8,
        };

        var selector = new BodyZoneSelectorControl();
        selector.SetSelected((TargetBodyPart) _state.Zone);
        selector.ZoneChosen += zone => SendMessage(new OperatingComputerChangeZoneMessage((int) zone));
        row.AddChild(selector);

        var states = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 2,
        };
        states.AddChild(SectionTitle(Loc.GetString("operating-computer-surgery-state")));
        foreach (var line in _state.SurgeryState)
        {
            var stateRow = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                HorizontalExpand = true,
                SeparationOverride = 4,
            };
            var missing = line.Contains("lacks", StringComparison.OrdinalIgnoreCase) ||
                          line == Loc.GetString("operating-computer-bodypart-missing");
            var mark = WGFontAwesome.Label(missing ? "triangle-exclamation" : "circle-check", 11);
            mark.FontColorOverride = missing ? _theme.Caution : _theme.Good;
            mark.VerticalAlignment = Control.VAlignment.Center;
            stateRow.AddChild(mark);
            var label = WGSurgeryUi.Text(_theme, line, missing ? _theme.Caution : _theme.Text, 11);
            label.HorizontalExpand = true;
            stateRow.AddChild(label);
            states.AddChild(stateRow);
        }

        row.AddChild(states);
        return row;
    }

    private Control BuildPossibleOperations()
    {
        if (_state == null)
            return new Control();

        var tools = new List<string> { string.Empty };
        foreach (var operation in AvailableOperations())
        {
            foreach (var tool in operation.Tool.Split(" / "))
            {
                if (tool.Length > 0 && !tools.Contains(tool))
                    tools.Add(tool);
            }
        }

        if (!tools.Contains(_filterTool))
            _filterTool = tools[0];

        var filter = new WGSurgeryButton(_theme, ToolFilterLabel(tools),
            accent: _filterTool.Length > 0)
        {
            MinSize = new Vector2(128, 24),
            ToolTip = Loc.GetString("operating-computer-filter-tool"),
        };
        filter.Label.FontOverride = _theme.Mono(10);
        filter.OnPressed += _ =>
        {
            var index = tools.IndexOf(_filterTool);
            _filterTool = tools[(index + 1) % tools.Count];
            RefreshCurrentTab();
        };
        _toolFilterButton = filter;

        var block = Block(Loc.GetString("operating-computer-next-operations"), BuildOperationList(tools), filter);
        return block;
    }

    private Control BuildOperationList(List<string> tools)
    {
        var scroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(0, 0, 4, 0),
        };
        _operationsScroll = scroll;

        var list = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 5,
        };
        scroll.AddChild(list);

        var next = AvailableOperations()
            .Where(operation => _filterTool.Length == 0 ||
                                operation.Tool.Contains(_filterTool, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(operation => _pins.Contains(operation.Name))
            .ThenByDescending(operation => operation.Priority)
            .ThenBy(operation => operation.Name)
            .ToList();

        if (next.Count == 0)
            list.AddChild(Notice(Loc.GetString("operating-computer-no-operations"), _theme.Caution));

        foreach (var operation in next)
            list.AddChild(OperationRow(operation));

        return scroll;
    }

    private Control BuildCatalog()
    {
        if (_state == null)
            return new Control();

        var content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 6,
        };

        var header = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 6,
        };

        var search = new LineEdit
        {
            PlaceHolder = Loc.GetString("operating-computer-search"),
            Text = _search,
            MinSize = new Vector2(190, 26),
            HorizontalExpand = true,
            StyleBoxOverride = _theme.InputBox(),
        };
        search.OnTextChanged += args =>
        {
            _search = args.Text;
            RefreshCatalogList();
        };
        header.AddChild(search);

        AddFilterButton(header, Loc.GetString("operating-computer-filter-all"), 0);
        AddFilterButton(header, Loc.GetString("operating-computer-filter-organic"), 1);
        AddFilterButton(header, Loc.GetString("operating-computer-filter-mechanical"), 2);

        var sort = new WGSurgeryButton(_theme, SortLabel())
        {
            MinSize = new Vector2(86, 26),
        };
        sort.Label.FontOverride = _theme.Mono(10);
        sort.OnPressed += _ =>
        {
            _sortMode = (_sortMode + 1) % 3;
            sort.Text = SortLabel();
            RefreshCatalogList();
        };
        header.AddChild(sort);
        content.AddChild(header);

        var scroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(0, 2, 4, 2),
        };
        _catalogScroll = scroll;
        _catalogList = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Margin = new Thickness(0, 0, 6, 0),
        };
        scroll.AddChild(_catalogList);
        content.AddChild(scroll);

        RefreshCatalogList();
        return Block(Loc.GetString("operating-computer-tab-catalog"), content);
    }

    private void AddFilterButton(BoxContainer header, string text, int filter)
    {
        var button = new WGSurgeryButton(_theme, text, accent: _typeFilter == filter)
        {
            MinSize = new Vector2(90, 26),
        };
        button.Label.FontOverride = _theme.Mono(10);
        button.OnPressed += _ =>
        {
            _typeFilter = filter;
            _typeFilterTouched = true;
            ApplyTypeFilter();
            RefreshCatalogList();
        };
        _filterButtons.Add((button, filter));
        header.AddChild(button);
    }

    private void RefreshCatalogList()
    {
        if (_catalogList == null)
            return;

        _catalogList.RemoveAllChildren();
        _catalogEntries.Clear();

        var operations = CatalogOperations()
            .Where(operation => operation.InList)
            .Where(operation => _search.Length == 0 ||
                                operation.Name.Contains(_search, StringComparison.OrdinalIgnoreCase) ||
                                operation.Tool.Contains(_search, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(operation => operation.Name);

        operations = _sortMode switch
        {
            1 => operations.OrderBy(operation => operation.Name),
            2 => operations.OrderBy(operation => operation.Tool),
            _ => operations.OrderByDescending(operation => _pins.Contains(operation.Name))
                .ThenByDescending(operation => operation.ShowAsNext)
                .ThenBy(operation => operation.Name),
        };

        foreach (var operation in operations)
        {
            var entry = CatalogEntry(operation);
            _catalogEntries.Add((entry, operation.Mechanic, operation.Organic));
            _catalogList.AddChild(entry);
        }

        ApplyTypeFilter();
    }

    private void ApplyTypeFilter()
    {
        foreach (var (control, mechanic, organic) in _catalogEntries)
        {
            var visible = _typeFilter switch
            {
                1 => !mechanic,
                2 => !organic,
                _ => true,
            };
            control.Visible = visible;
        }

        foreach (var (button, filter) in _filterButtons)
            button.SetAccent(_typeFilter == filter, positive: true);
    }

    private Control CatalogEntry(OperatingComputerOperationState operation)
    {
        var entry = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
        };

        var header = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 4,
        };

        var pinned = _pins.Contains(operation.Name);
        var pin = new WGSurgeryButton(_theme, Loc.GetString("operating-computer-pin"), accent: pinned)
        {
            MinSize = new Vector2(54, 24),
            ToolTip = Loc.GetString("operating-computer-left-click-pin"),
        };
        pin.Label.FontOverride = _theme.Mono(9);
        pin.OnPressed += _ =>
        {
            if (!_pins.Remove(operation.Name))
                _pins.Add(operation.Name);
            RefreshCatalogList();
        };
        header.AddChild(pin);

        header.AddChild(WGSurgeryUi.Icon(_sprites, operation.Icon, 22));

        var name = WGSurgeryUi.Text(_theme, operation.Name,
            operation.ShowAsNext ? _theme.Text : operation.Locked ? _theme.Muted : _theme.Muted,
            12, bold: true);
        name.HorizontalExpand = true;
        name.ClipText = true;
        header.AddChild(name);

        if (operation.Locked)
        {
            var lockIcon = WGFontAwesome.Label("lock", 12);
            lockIcon.FontColorOverride = _theme.Danger;
            lockIcon.VerticalAlignment = Control.VAlignment.Center;
            lockIcon.ToolTip = Loc.GetString("operating-computer-locked");
            header.AddChild(lockIcon);
        }
        else if (operation.ShowAsNext)
        {
            var check = WGFontAwesome.Label("circle-check", 13);
            check.FontColorOverride = _theme.Good;
            check.VerticalAlignment = Control.VAlignment.Center;
            check.ToolTip = Loc.GetString("operating-computer-available");
            header.AddChild(check);
        }
        else
        {
            var clock = WGFontAwesome.Label("clock", 12);
            clock.FontColorOverride = _theme.Muted;
            clock.VerticalAlignment = Control.VAlignment.Center;
            clock.ToolTip = Loc.GetString("operating-computer-unavailable");
            header.AddChild(clock);
        }

        if (operation.Mechanic || operation.Organic)
        {
            var kind = WGSurgeryUi.Text(_theme,
                Loc.GetString(operation.Mechanic ? "operating-computer-type-mechanical" : "operating-computer-type-organic"),
                operation.Mechanic ? _theme.Accent : _theme.Good, 9);
            kind.MinWidth = 62;
            kind.Align = Label.AlignMode.Right;
            header.AddChild(kind);
        }

        header.AddChild(WGSurgeryUi.Mono(_theme, operation.Tool, _theme.Muted, 10));
        entry.AddChild(header);

        var description = WGSurgeryUi.Text(_theme, Wrap(operation.Description, 88), _theme.Muted, 10);
        description.ClipText = false;
        description.Margin = new Thickness(28, 1, 0, 0);
        entry.AddChild(description);

        var details = new PanelContainer
        {
            PanelOverride = _theme.Flat(_theme.Ink.WithAlpha(0.35f), _theme.EdgeSoft, new Thickness(0, 0, 0, 0),
                new Thickness(8, 4, 6, 4)),
            Margin = new Thickness(28, 3, 0, 0),
            HorizontalExpand = true,
            Visible = pinned,
        };
        var requirements = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 1,
        };
        if (operation.Requirements.Count == 0)
        {
            var none = WGSurgeryUi.Text(_theme,
                Loc.GetString("operating-computer-requirements-none"), _theme.Muted, 10);
            none.HorizontalExpand = true;
            requirements.AddChild(none);
        }
        foreach (var requirement in operation.Requirements)
        {
            if (requirement.Length > 0 && requirement[0] == '!')
            {
                var heading = WGSurgeryUi.Text(_theme, requirement.Substring(1), _theme.Text, 10, bold: true);
                heading.HorizontalExpand = true;
                requirements.AddChild(heading);
            }
            else
            {
                var requiredRow = new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    HorizontalExpand = true,
                    SeparationOverride = 4,
                };
                var dot = WGSurgeryUi.Text(_theme, "•", _theme.AccentDim, 10);
                requiredRow.AddChild(dot);
                var line = WGSurgeryUi.Text(_theme, requirement, _theme.Muted, 10);
                line.HorizontalExpand = true;
                requiredRow.AddChild(line);
                requirements.AddChild(requiredRow);
            }
        }
        details.AddChild(requirements);
        entry.AddChild(details);

        var toggle = new WGSurgeryButton(_theme, Loc.GetString("operating-computer-requirements-toggle"),
            accent: pinned)
        {
            MinSize = new Vector2(112, 22),
            HorizontalAlignment = Control.HAlignment.Left,
            Margin = new Thickness(28, 2, 0, 0),
        };
        toggle.Label.FontOverride = _theme.Mono(9);
        toggle.OnPressed += _ =>
        {
            details.Visible = !details.Visible;
            toggle.SetAccent(details.Visible);
        };
        entry.AddChild(toggle);

        var tile = new PanelContainer
        {
            PanelOverride = _theme.PanelBox(operation.ShowAsNext),
            HorizontalExpand = true,
            Margin = new Thickness(0, 0, 6, 5),
        };
        tile.AddChild(entry);
        return tile;
    }

    private Control BuildFooter()
    {
        return new Label
        {
            Text = Loc.GetString("operating-computer-footer"),
            FontOverride = _theme.Mono(9),
            FontColorOverride = _theme.Disabled,
            HorizontalAlignment = Control.HAlignment.Right,
            Margin = new Thickness(6, 4, 4, 0),
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
    }

    private Control LabeledValue(string label, string value, Color color)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 6,
            Margin = new Thickness(0, 1),
        };
        var name = WGSurgeryUi.Text(_theme, label, _theme.Muted, 11);
        name.MinWidth = 92;
        row.AddChild(name);
        var valueLabel = WGSurgeryUi.Text(_theme, value, color, 11, bold: true);
        valueLabel.HorizontalExpand = true;
        row.AddChild(valueLabel);
        return row;
    }

    private Control BarRow(string label, float value, float max, Color color, string display)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 6,
            Margin = new Thickness(0, 2, 0, 2),
        };
        var name = WGSurgeryUi.Text(_theme, label, _theme.Muted, 11);
        name.MinWidth = 86;
        row.AddChild(name);

        var bar = new WGSurgeryAnimatedBar(_theme, color)
        {
            HorizontalExpand = true,
            VerticalAlignment = Control.VAlignment.Center,
        };
        bar.SetTarget(value, max, color);
        row.AddChild(bar);

        var amount = WGSurgeryUi.Mono(_theme, display, _theme.Text, 10);
        amount.MinWidth = 40;
        amount.Align = Label.AlignMode.Right;
        row.AddChild(amount);
        return row;
    }

    private Label SectionTitle(string text)
    {
        return new Label
        {
            Text = text.ToUpperInvariant(),
            FontOverride = _theme.Display(12),
            FontColorOverride = _theme.Accent,
            Margin = new Thickness(0, 4, 0, 1),
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
    }

    private Control Rule()
    {
        return _theme.Rule(_theme.Edge, 1);
    }

    private PanelContainer Block(string title, Control content, params Control[] actions)
    {
        var panel = new PanelContainer
        {
            PanelOverride = _theme.PanelBox(),
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        panel.AddChild(root);

        var header = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 6,
            Margin = new Thickness(0, 0, 0, 4),
        };
        var titleLabel = new Label
        {
            Text = title,
            FontOverride = _theme.Display(14),
            FontColorOverride = _theme.Accent,
            HorizontalExpand = true,
            VerticalAlignment = Control.VAlignment.Center,
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
        header.AddChild(titleLabel);
        foreach (var action in actions)
            header.AddChild(action);
        root.AddChild(header);
        root.AddChild(_theme.Rule(_theme.AccentDim, 2));
        root.AddChild(new Control { MinSize = new Vector2(0, 5) });
        root.AddChild(content);
        return panel;
    }

    private PanelContainer NoticeBlock(string text, Color color)
    {
        var panel = new PanelContainer
        {
            PanelOverride = _theme.PanelBox(),
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        panel.AddChild(Notice(text, color));
        return panel;
    }

    private Control Notice(string text, Color color)
    {
        var panel = new PanelContainer
        {
            PanelOverride = _theme.Flat(color.WithAlpha(0.25f), color, new Thickness(0, 0, 0, 2),
                new Thickness(8, 6, 8, 6)),
            Margin = new Thickness(0, 4),
        };
        panel.AddChild(new Label
        {
            Text = text,
            FontOverride = _theme.Sans(11),
            FontColorOverride = color,
            HorizontalAlignment = Control.HAlignment.Center,
            MouseFilter = Control.MouseFilterMode.Ignore,
        });
        return panel;
    }

    private Control OperationRow(OperatingComputerOperationState operation)
    {
        var pinned = _pins.Contains(operation.Name);
        var row = new WGSurgeryButton(_theme,
            $"{operation.Name}   ·   {operation.Tool}",
            accent: operation.Priority || pinned)
        {
            EnableAllKeybinds = true,
            LeftAligned = true,
            HorizontalExpand = true,
            MinSize = new Vector2(0, 32),
            ToolTip = $"{operation.Description}\n{Loc.GetString("operating-computer-left-click-pin")}\n{Loc.GetString("operating-computer-right-click-info")}",
        };
        row.SetItemIcon(_sprites.Frame0(operation.Icon ?? new SpriteSpecifier.Rsi(
            new ResPath("/Textures/_Shitmed/Objects/Specific/Medical/Surgery/scalpel.rsi"), "scalpel")));
        row.SetCheckBadge(operation.ShowAsNext, _theme.Good);

        row.OnButtonDown += args =>
        {
            if (args.Event.Function == EngineKeyFunctions.UIRightClick)
            {
                _tab = 1;
                _search = operation.Name;
                ShowTab();
                args.Event.Handle();
                return;
            }

            if (args.Event.Function != EngineKeyFunctions.UIClick)
                return;

            if (!_pins.Remove(operation.Name))
                _pins.Add(operation.Name);
            RefreshCurrentTab();
            args.Event.Handle();
        };

        return row;
    }

    private IEnumerable<OperatingComputerOperationState> CatalogOperations() =>
        _state?.Operations ?? Enumerable.Empty<OperatingComputerOperationState>();

    private IEnumerable<OperatingComputerOperationState> AvailableOperations() =>
        CatalogOperations().Where(operation => operation.ShowAsNext);

    private string CatalogSignature()
    {
        var builder = new StringBuilder();
        builder.Append(_typeFilter).Append('|').Append(_state?.SelectedServerId ?? -1).Append('|');
        foreach (var operation in CatalogOperations())
        {
            builder.Append(operation.Id).Append(operation.Mechanic ? 'm' : 'o')
                .Append(operation.Organic ? 'g' : 'n')
                .Append(operation.ShowAsNext ? 'a' : 'u')
                .Append(operation.Locked ? 'l' : 'k').Append(operation.Name).Append('|');
        }
        return builder.ToString();
    }

    private void RefreshCatalogIfChanged()
    {
        if (_catalogList == null)
            return;

        var signature = CatalogSignature();
        if (signature == _catalogSignature)
            return;

        _catalogSignature = signature;
        var scroll = _catalogScroll?.VScroll ?? 0f;
        RefreshCatalogList();
        if (_catalogScroll != null)
            RestoreScroll(_catalogScroll, scroll);
    }

    private string SortLabel() => _sortMode switch
    {
        1 => Loc.GetString("operating-computer-sort-name"),
        2 => Loc.GetString("operating-computer-sort-tool"),
        _ => Loc.GetString("operating-computer-sort-default"),
    };

    private string ToolFilterLabel(List<string> tools)
    {
        return _filterTool.Length == 0
            ? Loc.GetString("operating-computer-all-tools")
            : Capitalize(_filterTool);
    }

    private static string Capitalize(string text)
    {
        if (text.Length == 0)
            return text;

        var chars = text.ToCharArray();
        chars[0] = char.ToUpperInvariant(chars[0]);
        return new string(chars);
    }

    private static string Wrap(string text, int width)
    {
        if (text.Length <= width)
            return text;

        var builder = new StringBuilder();
        var line = 0;
        foreach (var word in text.Split(' '))
        {
            if (line > 0 && line + word.Length + 1 > width)
            {
                builder.Append('\n');
                line = 0;
            }
            else if (line > 0)
            {
                builder.Append(' ');
                line++;
            }

            builder.Append(word);
            line += word.Length;
        }

        return builder.ToString();
    }
}
