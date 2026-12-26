using System.Linq;
using Content.Client.Stylesheets;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Network;

namespace Content.Client._WG.PlayerPanel;

/// <summary>What the player list can be narrowed to.</summary>
public enum WGPlayerPanelFilter : byte
{
    Hurt,
    New,
    Antagonist,
    Disconnected,
    Ticket,
}

/// <summary>
/// The Player Panel's list: pinned players and the last few on top, a search and filters. A row is made once and then
/// only changed, and rows only move when one is added, renamed or pinned, so the list stays where it was scrolled to.
/// </summary>
public sealed class WGPlayerPanelList : BoxContainer
{
    private const float ListWidth = 270;

    private readonly WGPlayerPanelClientSystem _memory;
    private readonly Dictionary<NetUserId, WGPlayerPanelListRow> _rows = new();
    private readonly Dictionary<WGPlayerPanelFilter, Button> _filters = new();
    private readonly LineEdit _search;
    private readonly BoxContainer _list;
    private readonly Label _count;
    private readonly Label _pinnedHeading = Heading("wg-player-panel-list-pinned");
    private readonly Label _recentHeading = Heading("wg-player-panel-list-recent");
    private readonly Label _restHeading = Heading("wg-player-panel-list-players");

    /// <summary>
    /// The recent players the list was last put in order for. It follows the real ones when the panel opens and when
    /// the search changes, so a row doesn't jump away from under the pointer that picked it.
    /// </summary>
    private List<NetUserId> _recent;
    private NetUserId? _selected;
    private WGPlayerPanelFilter? _filter;

    /// <summary>Raised when a player is picked.</summary>
    public event Action<NetUserId>? OnPicked;

    /// <summary>The players shown now, in order, for tests.</summary>
    public IEnumerable<NetUserId> Shown => _list.Children.OfType<WGPlayerPanelListRow>().Where(row => row.Visible).Select(row => row.Row.User);

    public WGPlayerPanelList(WGPlayerPanelClientSystem memory)
    {
        _memory = memory;
        _recent = memory.Recent.ToList();
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        SetWidth = ListWidth;

        _search = new LineEdit { PlaceHolder = Loc.GetString("wg-player-panel-list-search"), HorizontalExpand = true };
        _search.OnTextChanged += _ =>
        {
            _recent = _memory.Recent.ToList();
            Arrange();
        };
        AddChild(_search);

        var filters = new WrapContainer { SeparationOverride = 3, CrossSeparationOverride = 3, HorizontalExpand = true };
        foreach (var filter in Enum.GetValues<WGPlayerPanelFilter>())
        {
            var button = new Button
            {
                Text = Loc.GetString($"wg-player-panel-filter-{filter.ToString().ToLowerInvariant()}"),
                ToggleMode = true,
                StyleClasses = { "ButtonSmall" },
            };
            button.OnToggled += args => SetFilter(args.Pressed ? filter : null);
            _filters[filter] = button;
            filters.AddChild(button);
        }

        AddChild(filters);

        _list = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2, HorizontalExpand = true };
        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true, Margin = new Thickness(3) };
        scroll.AddChild(_list);
        var panel = new PanelContainer { StyleClasses = { "BackgroundDark" }, VerticalExpand = true, HorizontalExpand = true };
        panel.AddChild(scroll);
        AddChild(panel);

        _count = new Label { StyleClasses = { StyleBase.StyleClassLabelSubText }, ClipText = true };
        AddChild(_count);
    }

    private static Label Heading(string text)
    {
        return new Label { Text = Loc.GetString(text), StyleClasses = { StyleBase.StyleClassLabelSubText }, Margin = new Thickness(2, 4, 0, 0) };
    }

    /// <summary>Takes the whole list, or the rows that changed.</summary>
    public void Update(WGPlayerPanelRosterMessage message)
    {
        var moved = false;
        if (message.Full)
        {
            var listed = message.Rows.Select(row => row.User).ToHashSet();
            foreach (var user in _rows.Keys.Where(user => !listed.Contains(user)).ToList())
            {
                moved |= _rows.Remove(user);
            }
        }

        foreach (var user in message.Gone)
        {
            moved |= _rows.Remove(user);
        }

        foreach (var row in message.Rows)
        {
            if (_rows.TryGetValue(row.User, out var known))
            {
                moved |= known.Title != WGPlayerPanelListRow.TitleOf(row);
                known.Set(row);
                continue;
            }

            var added = new WGPlayerPanelListRow(row);
            added.OnPressed += _ => OnPicked?.Invoke(added.Row.User);
            added.SetSelected(row.User == _selected);
            _rows[row.User] = added;
            moved = true;
        }

        if (moved)
            Arrange();
        else
            Narrow();
    }

    /// <summary>Marks the player the panel is open on.</summary>
    public void Select(NetUserId user)
    {
        if (_selected is { } old && _rows.TryGetValue(old, out var before))
            before.SetSelected(false);

        _selected = user;
        if (_rows.TryGetValue(user, out var row))
            row.SetSelected(true);
    }

    /// <summary>Shows only players the filter fits; null shows all.</summary>
    public void SetFilter(WGPlayerPanelFilter? filter)
    {
        _filter = filter;
        foreach (var (kind, button) in _filters)
        {
            button.Pressed = kind == filter;
        }

        Narrow();
    }

    /// <summary>Searches as if it had been typed.</summary>
    public void Search(string text)
    {
        _search.Text = text;
        Arrange();
    }

    /// <summary>Puts the rows in order. They are only taken out and put back if the order changed.</summary>
    public void Arrange()
    {
        var pinned = _rows.Values.Where(row => _memory.IsPinned(row.Row.User)).OrderBy(row => row.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        var recent = _recent.Where(user => !_memory.IsPinned(user) && _rows.ContainsKey(user)).Select(user => _rows[user]).ToList();
        var rest = _rows.Values.Where(row => !_memory.IsPinned(row.Row.User) && !_recent.Contains(row.Row.User))
            .OrderBy(row => row.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Row.Username, StringComparer.CurrentCultureIgnoreCase);

        var order = new List<Control> { _pinnedHeading };
        order.AddRange(pinned);
        order.Add(_recentHeading);
        order.AddRange(recent);
        order.Add(_restHeading);
        order.AddRange(rest);

        if (!_list.Children.SequenceEqual(order))
        {
            _list.RemoveAllChildren();
            foreach (var control in order)
            {
                _list.AddChild(control);
            }
        }

        Narrow();
    }

    /// <summary>Hides the rows that the search and the filter leave out, and headings with nothing under them.</summary>
    private void Narrow()
    {
        var search = _search.Text.Trim();
        var shown = 0;
        Label? heading = null;
        var any = false;
        foreach (var child in _list.Children)
        {
            if (child is Label label)
            {
                if (heading != null)
                    heading.Visible = any;

                heading = label;
                any = false;
                continue;
            }

            if (child is not WGPlayerPanelListRow row)
                continue;

            row.Visible = Fits(row.Row, search);
            if (!row.Visible)
                continue;

            any = true;
            shown++;
        }

        if (heading != null)
            heading.Visible = any;

        _count.Text = Loc.GetString("wg-player-panel-list-count", ("shown", shown), ("total", _rows.Count));
    }

    private bool Fits(WGPlayerPanelRow row, string search)
    {
        var fits = _filter switch
        {
            WGPlayerPanelFilter.Hurt => row.State is WGPlayerPanelState.Hurt or WGPlayerPanelState.Critical or WGPlayerPanelState.Dead,
            WGPlayerPanelFilter.New => row.Flags.HasFlag(WGPlayerPanelRowFlags.New),
            WGPlayerPanelFilter.Antagonist => row.Flags.HasFlag(WGPlayerPanelRowFlags.Antagonist),
            WGPlayerPanelFilter.Disconnected => row.Flags.HasFlag(WGPlayerPanelRowFlags.Disconnected),
            WGPlayerPanelFilter.Ticket => row.Flags.HasFlag(WGPlayerPanelRowFlags.Ticket),
            _ => true,
        };

        return fits && (search.Length == 0
                        || row.Character.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                        || row.Username.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                        || row.Job.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                        || row.Ship.Contains(search, StringComparison.CurrentCultureIgnoreCase));
    }
}

/// <summary>One player in the list: character and state, then username and job, with the company's colour on the edge.</summary>
public sealed class WGPlayerPanelListRow : ContainerButton
{
    private readonly StyleBoxFlat _edge = new() { ContentMarginLeftOverride = 3 };
    private readonly PanelContainer _edgePanel;
    private readonly Label _title = new() { ClipText = true, HorizontalExpand = true };
    private readonly Label _state = new();
    private readonly Label _username = new() { ClipText = true, HorizontalExpand = true, StyleClasses = { StyleBase.StyleClassLabelSubText } };
    private readonly Label _job = new() { ClipText = true, HorizontalExpand = true, Align = Label.AlignMode.Right, StyleClasses = { StyleBase.StyleClassLabelSubText } };

    public WGPlayerPanelRow Row { get; private set; }

    /// <summary>The name the row is sorted by.</summary>
    public string Title => TitleOf(Row);

    public WGPlayerPanelListRow(WGPlayerPanelRow row)
    {
        Row = row;
        HorizontalExpand = true;
        AddStyleClass(StyleClassButton);
        AddStyleClass(StyleBase.ButtonSquare);

        _edgePanel = new PanelContainer { PanelOverride = _edge, MinWidth = 3, Margin = new Thickness(0, 0, 6, 0) };
        var top = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        top.AddChild(_title);
        top.AddChild(_state);
        var bottom = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        bottom.AddChild(_username);
        bottom.AddChild(_job);
        var lines = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        lines.AddChild(top);
        lines.AddChild(bottom);
        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };
        box.AddChild(_edgePanel);
        box.AddChild(lines);
        AddChild(box);
        Set(row);
    }

    /// <summary>The character's name, or the username of somebody without one.</summary>
    public static string TitleOf(WGPlayerPanelRow row)
    {
        return row.Character.Length > 0 ? row.Character : row.Username;
    }

    public void Set(WGPlayerPanelRow row)
    {
        Row = row;
        _title.Text = TitleOf(row);
        _username.Text = row.Username;
        _job.Text = row.Job;
        _edge.BackgroundColor = row.CompanyColor ?? Color.Transparent;

        var left = row.Flags.HasFlag(WGPlayerPanelRowFlags.Disconnected);
        _state.Text = left ? Loc.GetString("wg-player-panel-state-left")
            : row.State == WGPlayerPanelState.Alive ? string.Empty
            : Loc.GetString($"wg-player-panel-state-{row.State.ToString().ToLowerInvariant()}");
        _state.SetOnlyStyleClass(!left && row.State is WGPlayerPanelState.Hurt or WGPlayerPanelState.Critical or WGPlayerPanelState.Dead
            ? "Danger"
            : StyleBase.StyleClassLabelSubText);

        ToolTip = Details(row);
    }

    public void SetSelected(bool selected)
    {
        // Only the look: the button isn't a toggle, so a click never changes it.
        Pressed = selected;
    }

    /// <summary>What the row has no room for.</summary>
    private static string Details(WGPlayerPanelRow row)
    {
        var lines = new List<string>();
        if (row.Company.Length > 0)
            lines.Add(row.Company);

        if (row.Ship.Length > 0)
            lines.Add(Loc.GetString("wg-player-panel-list-aboard", ("ship", row.Ship)));

        foreach (var flag in Enum.GetValues<WGPlayerPanelRowFlags>())
        {
            if (flag != WGPlayerPanelRowFlags.None && row.Flags.HasFlag(flag))
                lines.Add(Loc.GetString($"wg-player-panel-flag-{flag.ToString().ToLowerInvariant()}"));
        }

        return string.Join("\n", lines);
    }
}
