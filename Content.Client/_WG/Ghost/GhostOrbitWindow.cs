using System.Linq;
using System.Numerics;
using Content.Client._WG.Branding;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._WG.Ghost;

/// <summary>
/// The ghost menu: a slim dock at the left edge with a tab for people and ships, listed by ship, faction or status, and one
/// for the sector's places. Both share one search box and the filter buttons. The Now Watching bar sits on top of it.
/// </summary>
public sealed partial class GhostOrbitWindow : BaseWindow
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);

    /// <summary>How long after the last key a search asks for the NPCs.</summary>
    private static readonly TimeSpan SearchPause = TimeSpan.FromSeconds(0.4);

    /// <summary>A search this short would fetch every NPC for nothing.</summary>
    private const int NpcSearchLength = 3;

    /// <summary>The dock's width, and its place beside the action buttons.</summary>
    private const float DockWidth = 348;
    private const float DockLeft = 74;
    private const float MinDockHeight = 320;
    private const float WideWidth = 900;
    private const float EdgeSize = 6;

    /// <summary>The statuses there are filter buttons for.</summary>
    private static readonly GhostOrbitCategory[] Statuses =
    {
        GhostOrbitCategory.Alive, GhostOrbitCategory.Critical, GhostOrbitCategory.Disconnected, GhostOrbitCategory.Dead,
        GhostOrbitCategory.Xenonid,
    };

    private GhostOrbitLook? _look;
    private GhostOrbitSystem? _orbit;

    private GhostOrbitBar _bar = default!;
    private Control _casing = default!;
    private Control _plate = default!;
    private Label _alive = default!;
    private ContainerButton _keepOpen = default!;
    private LineEdit _search = default!;
    private readonly Dictionary<GhostMenuGrouping, Button> _groupings = new();
    private readonly Dictionary<GhostMenuTab, GhostOrbitTabButton> _tabs = new();
    private Button _hideGone = default!;
    private Button _filters = default!;
    private WrapContainer _filterKeys = default!;
    private Control _settings = default!;
    private GhostOrbitList _list = default!;
    private GhostOrbitTable _table = default!;

    private readonly List<(Button Key, Func<bool> On)> _filterStates = new();
    private string? _filterSignature;
    private float _dockHeight = MinDockHeight;
    private Vector2? _grabbed;

    /// <summary>The screen and the space on it the dock was last fitted to, once it has been docked.</summary>
    private (Vector2 Room, float Top, float Bottom)? _fitted;

    /// <summary>The size the player pulled the dock to since it was opened, if they did.</summary>
    private Vector2? _pulled;

    /// <summary>The size the menu had when it was grabbed.</summary>
    private Vector2 _grabbedSize;

    /// <summary>The player moved the table since it was opened up.</summary>
    private bool _wideMoved;

    private readonly GhostOrbitVotes _votes;

    /// <summary>Whether the player put the menu where it is. It stays there, whatever comes up beside it.</summary>
    private bool Dragged => _cfg.GetCVar(WGGhostMenuCVars.DockX) >= 0f && _cfg.GetCVar(WGGhostMenuCVars.DockY) >= 0f;

    private bool _folded;
    private bool _wide;
    private bool _dirty;
    private bool _settle;
    private TimeSpan _nextRefresh;

    /// <summary>Raised by the button that warps to whatever most ghosts follow.</summary>
    public event Action? OnGhostnadoClicked;

    /// <summary>Whether the menu is folded up into its bar.</summary>
    public bool Folded => _folded;

    /// <summary>The list, once the menu has been opened.</summary>
    public GhostOrbitList List => _list;

    /// <summary>The table of the Wide view, once the menu has been opened.</summary>
    public GhostOrbitTable Table => _table;

    /// <summary>The bar on top of the dock, once the menu has been opened.</summary>
    public GhostOrbitBar Bar => _bar;

    public LineEdit SearchBar => _search;

    public GhostOrbitTabButton TabButton(GhostMenuTab tab) => _tabs[tab];

    public GhostOrbitWindow()
    {
        IoCManager.InjectDependencies(this);
        _votes = new GhostOrbitVotes(UserInterfaceManager);
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(280, 40);
        SetSize = new Vector2(DockWidth, _dockHeight);
    }

    /// <summary>Kept for the GhostGui and GhostUIController call sites; the menu asks for its own list.</summary>
    public void Populate()
    {
    }

    /// <summary>Opens the menu where the player left it, or unfolds it.</summary>
    public void OpenDocked()
    {
        if (IsOpen)
        {
            Fold(false);
            MoveToFront();
            return;
        }

        Open();
        _pulled = null;
        Place();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        _orbit = _entMan.System<GhostOrbitSystem>();
        _orbit.TargetsReceived += OnTargetsReceived;
        _orbit.Changed += OnChanged;
        _orbit.OrbitStarted += OnOrbitStarted;
        _cfg.OnValueChanged(WGGhostMenuCVars.AfterWarp, OnSettingChanged);
        _cfg.OnValueChanged(WGGhostMenuCVars.KeepOpen, OnKeepOpenChanged);
        _cfg.OnValueChanged(WolfgateCVars.UiStyle, OnSkinChanged);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        _votes.Lower();

        if (_orbit is not { } orbit)
            return;

        orbit.TargetsReceived -= OnTargetsReceived;
        orbit.Changed -= OnChanged;
        orbit.OrbitStarted -= OnOrbitStarted;
        _cfg.UnsubValueChanged(WGGhostMenuCVars.AfterWarp, OnSettingChanged);
        _cfg.UnsubValueChanged(WGGhostMenuCVars.KeepOpen, OnKeepOpenChanged);
        _cfg.UnsubValueChanged(WolfgateCVars.UiStyle, OnSkinChanged);
    }

    protected override void Opened()
    {
        base.Opened();

        if (_look == null || _look.Skin != WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle)))
            BuildContents();

        Fold(false);
        _orbit?.Measure();
        _settle = true;
        _dirty = true;
        RequestTargets();
        _search.GrabKeyboardFocus();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // Folded up, the bar asks about the one target it shows and nobody needs the list.
        if (!_folded && _timing.RealTime >= _nextRefresh)
            RequestTargets();

        if (_fitted is { } fitted && _grabbed == null)
            Refit(fitted);
        KeepVotesClear();

        if (_dirty)
            Render();
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        if (_folded)
            return DragMode.Move;

        var mode = DragMode.None;
        if (relativeMousePos.Y > Size.Y - EdgeSize)
            mode |= DragMode.Bottom;
        if (relativeMousePos.X > Size.X - EdgeSize)
            mode |= DragMode.Right;
        return mode == DragMode.None ? DragMode.Move : mode;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function == EngineKeyFunctions.UIClick)
            (_grabbed, _grabbedSize) = (Position, Size);
    }

    /// <summary>Remembers where the dock was let go of.</summary>
    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (args.Function != EngineKeyFunctions.UIClick || _grabbed is not { } from)
            return;

        _grabbed = null;
        if (!_folded && !_wide && Vector2.Distance(Size, _grabbedSize) >= 1f)
        {
            _pulled = Size;
            _dockHeight = Size.Y;
        }

        if (Vector2.Distance(Position, from) < 1f)
            return;

        // Only the dock has a place of its own to go back to.
        _wideMoved |= _wide;
        if (_wide)
            return;

        _cfg.SetCVar(WGGhostMenuCVars.DockX, MathF.Max(0f, Position.X));
        _cfg.SetCVar(WGGhostMenuCVars.DockY, MathF.Max(0f, Position.Y));
        _cfg.SaveToFile();
    }

    /// <summary>Puts the dock where it was dragged to, or at the left edge, as tall as there is room for.</summary>
    private void Place()
    {
        if (_wide)
        {
            SetWide(false);
            return;
        }

        var room = UserInterfaceManager.WindowRoot.Size;
        var width = _pulled?.X ?? DockWidth;
        var dragged = Dragged;

        // A place saved on a bigger screen still has to be on this one.
        var left = Math.Clamp(dragged ? _cfg.GetCVar(WGGhostMenuCVars.DockX) : DockLeft, 0f, MathF.Max(0f, room.X - width));
        var (top, bottom) = Fit(left, width);
        if (dragged)
            top = Math.Clamp(_cfg.GetCVar(WGGhostMenuCVars.DockY), 0f, MathF.Max(0f, room.Y - MinDockHeight));

        _dockHeight = MathF.Max(MinDockHeight, MathF.Min(_pulled?.Y ?? float.MaxValue, bottom - top));
        SetSize = new Vector2(width, _folded ? float.NaN : _dockHeight);
        LayoutContainer.SetPosition(this, new Vector2(left, top));
    }

    /// <summary>Makes room for the table, off the top bar, the votes and the ghost buttons it now reaches.</summary>
    private void Widen()
    {
        var room = UserInterfaceManager.WindowRoot.Size;
        var width = MathF.Max(DockWidth, MathF.Min(WideWidth, room.X));
        var left = Math.Clamp(Position.X, 0f, MathF.Max(0f, room.X - width));
        var (top, bottom) = Fit(left, width);
        if (_wideMoved)
            top = Math.Clamp(Position.Y, 0f, MathF.Max(0f, room.Y - MinDockHeight));
        else if (Dragged)
            top = Math.Clamp(_cfg.GetCVar(WGGhostMenuCVars.DockY), top, MathF.Max(top, room.Y - MinDockHeight));

        SetSize = new Vector2(width, MathF.Max(MinDockHeight, bottom - top));
        LayoutContainer.SetPosition(this, new Vector2(left, top));
    }

    /// <summary>The space for a menu of some width at some place across, which it then keeps to.</summary>
    private (float Top, float Bottom) Fit(float left, float width)
    {
        var (room, top, bottom) = Space(left, width);
        _fitted = (room, top, bottom);
        return (top, bottom);
    }

    private (Vector2 Room, float Top, float Bottom) Space(float left, float width)
    {
        var room = UserInterfaceManager.WindowRoot.Size;
        var ui = UserInterfaceManager;

        // A menu the player put somewhere makes no way for a vote.
        var votes = Dragged || _wide && _wideMoved ? null : _votes.Space();
        var (top, bottom) = GhostOrbitRoom.Between(GhostOrbitRoom.TopBar(ui), GhostOrbitRoom.Buttons(ui), room.Y, left, width, votes, MinDockHeight);
        return (room, top, bottom);
    }

    /// <summary>
    /// Fits the menu again when the game window changed, or when a vote or anything else came up where it stands or went away
    /// over it. It doesn't grow downwards: the countdown on the Respawn button makes the row of ghost buttons wider and
    /// narrower all the time.
    /// </summary>
    private void Refit((Vector2 Room, float Top, float Bottom) fitted)
    {
        var now = Space(Position.X, SetWidth);
        var moved = MathF.Abs(now.Top - fitted.Top) > 0.5f;
        if (now.Room == fitted.Room && !moved && now.Bottom >= fitted.Bottom - 0.5f)
            return;

        if (_wide)
            Widen();
        else if (now.Room != fitted.Room || moved && !Dragged)
            Place();
        else
        {
            _fitted = now;
            _dockHeight = MathF.Max(MinDockHeight, MathF.Min(_dockHeight, now.Bottom - Position.Y));
            if (!_folded)
                SetHeight = _dockHeight;
        }
    }

    /// <summary>A vote the menu covers, because the player put it there or there is no room under it, goes over the menu.</summary>
    private void KeepVotesClear()
    {
        if (_votes.Space() is { } votes && votes.Intersects(new UIBox2(Position, Position + Size)))
            _votes.Lift();
        else if (_votes.Lifted)
            _votes.Lower();
    }
    /// <summary>Folds the menu up into its bar, or opens it out again.</summary>
    private void Fold(bool folded)
    {
        if (_folded == folded)
            return;

        // The bar on its own is as wide as the dock.
        if (folded)
            SetWide(false);

        _folded = folded;
        _casing.Visible = !folded;
        // The window branding draws its mark over this row whether or not the casing shows.
        _plate.Visible = !folded;
        SetHeight = folded ? float.NaN : _dockHeight;
        _dirty = true;
        if (folded)
            return;

        _orbit?.Measure();
        _settle = true;
        RequestTargets();
    }

    /// <summary>Widens the dock into the table, or takes it back to its place.</summary>
    public void SetWide(bool wide)
    {
        if (_wide == wide)
            return;

        _wide = wide;
        _wideMoved = false;
        Narrow();
        if (!wide)
        {
            Place();
            return;
        }

        Widen();
    }

    /// <summary>Whether the table shows: it is of people, so the places keep their list however wide the menu is.</summary>
    private bool TableShown => _wide && _orbit?.Model.Tab != GhostMenuTab.Places;

    /// <summary>Goes to a tab. The search and the filters go with it.</summary>
    public void SetTab(GhostMenuTab tab)
    {
        if (_orbit is not { } orbit || orbit.Model.Tab == tab)
            return;

        orbit.Model.Tab = tab;
        Narrow();
    }

    private GhostMenuAfterWarp AfterWarp => (GhostMenuAfterWarp) _cfg.GetCVar(WGGhostMenuCVars.AfterWarp);

    private void OnOrbitStarted()
    {
        if (AfterWarp == GhostMenuAfterWarp.FoldUp && !_cfg.GetCVar(WGGhostMenuCVars.KeepOpen))
            Fold(true);
    }

    private void OnSettingChanged(int value)
    {
        if (AfterWarp != GhostMenuAfterWarp.FoldUp)
            Fold(false);

        _dirty = true;
    }

    private void OnKeepOpenChanged(bool value) => _dirty = true;

    private void OnSkinChanged(string skin)
    {
        BuildContents();
        _settle = true;
        _dirty = true;
    }

    private void OnTargetsReceived(GhostOrbitTargetsEvent ev)
    {
        _entMan.System<Content.Client._WG.NpcCrew.WGCrewUiDiagnosticsSystem>().DisplayGhost(ev.Targets.Count, IsOpen);
    }

    private void OnChanged() => _dirty = true;

    private void RequestTargets()
    {
        _nextRefresh = _timing.RealTime + RefreshInterval;
        _orbit?.RequestTargets(WantsNpcs());
    }

    /// <summary>NPCs come when their group is open or a search might mean one.</summary>
    private bool WantsNpcs() => GhostOrbitList.NpcsOpen || _search.Text.Trim().Length >= NpcSearchLength;

    /// <summary>Shows what is known now, in place.</summary>
    public void Render()
    {
        if (_orbit is not { } orbit || _look is not { } look)
            return;

        _dirty = false;
        var model = orbit.Model;
        var separate = AfterWarp == GhostMenuAfterWarp.SeparateBar;
        _bar.Visible = !separate && orbit.Watched.Valid;
        _bar.ListShown = !_folded;
        if (_bar.Visible)
            _bar.Refresh(_folded ? Loc.GetString("wg-ghost-orbit-open-list")
                : AfterWarp == GhostMenuAfterWarp.FoldUp ? Loc.GetString("wg-ghost-orbit-fold")
                : null);

        // The round ended under a folded menu, or its target went.
        if (_folded && !_bar.Visible)
            Fold(false);
        if (_folded)
            return;

        GhostOrbitLook.Set(_alive, Loc.GetString("wg-ghost-orbit-alive", ("count", model.Targets.Count(GhostOrbitModel.IsAlive))));
        _search.PlaceHolder = Loc.GetString(model.Admin ? "wg-ghost-orbit-search-admin" : "wg-ghost-orbit-search");
        _keepOpen.Visible = AfterWarp == GhostMenuAfterWarp.FoldUp;
        ShowKeepOpen(look);
        ShowTabs(model);
        var places = model.Tab == GhostMenuTab.Places;
        foreach (var (grouping, key) in _groupings)
        {
            key.Visible = !places;
            key.Pressed = model.Grouping == grouping;
        }

        // One key of the worn casing came off some other machine.
        if (look.Worn)
            _groupings[GhostMenuGrouping.Faction].ModulateSelfOverride = model.Grouping == GhostMenuGrouping.Faction ? null : look.OddKey;

        _hideGone.Visible = !places;
        _hideGone.Pressed = model.Filter.HideGone;
        ShowFilters(model);

        var empty = Empty(model);
        _list.Visible = !TableShown;
        _table.Visible = TableShown;
        if (TableShown)
            _table.Show(_settle, empty);
        else
            _list.Show(model.Build(), model.Filter.Searching, _settle, empty);
        _settle = model.Targets.Count == 0 && _settle;
    }

    private static GhostMenuTab Other(GhostMenuTab tab) => tab == GhostMenuTab.Places ? GhostMenuTab.People : GhostMenuTab.Places;

    private static string TabName(GhostMenuTab tab) => Loc.GetString($"wg-ghost-orbit-tab-{tab.ToString().ToLowerInvariant()}");

    /// <summary>The tabs, each with what a search found in it.</summary>
    private void ShowTabs(GhostOrbitModel model)
    {
        foreach (var (tab, key) in _tabs)
        {
            key.Set(model.Filter.Searching
                ? Loc.GetString("wg-ghost-orbit-tab-hits", ("tab", TabName(tab)), ("count", model.Hits(tab)))
                : TabName(tab), model.Tab == tab);
        }
    }

    /// <summary>What an empty list says: what it waits for, or that the search found something in the other tab.</summary>
    private static string Empty(GhostOrbitModel model)
    {
        if (model.Targets.Count == 0)
            return Loc.GetString("wg-ghost-orbit-waiting");

        var other = Other(model.Tab);
        return model.Filter.Searching && model.Hits(other) is var hits and > 0
            ? Loc.GetString("wg-ghost-orbit-other-tab", ("tab", TabName(other)), ("count", hits))
            : Loc.GetString("wg-ghost-orbit-nobody");
    }

    /// <summary>The filter buttons for the factions, statuses and places there are, made anew only when those change.</summary>
    private void ShowFilters(GhostOrbitModel model)
    {
        var filter = model.Filter;
        var open = _cfg.GetCVar(WGGhostMenuCVars.ShowFilters);
        _filters.Pressed = open;
        GhostOrbitLook.Set(_filters.Label, filter.Count > 0
            ? Loc.GetString("wg-ghost-orbit-filters-on", ("count", filter.Count))
            : Loc.GetString("wg-ghost-orbit-filters"));
        _filterKeys.Visible = open;
        if (!open)
            return;

        // A filter that is on stays on show when the last of its kind is gone, or nobody could turn it off.
        var tags = new SortedSet<string>(filter.Factions, StringComparer.CurrentCultureIgnoreCase);
        var places = new SortedSet<string>(filter.Places, StringComparer.CurrentCultureIgnoreCase);
        foreach (var target in model.Targets)
        {
            if (model.Tab == GhostMenuTab.Places ? !GhostOrbitModel.IsPlace(target) : !GhostOrbitModel.IsPerson(target) && target.Category != GhostOrbitCategory.Ship)
                continue;

            tags.Add(GhostOrbitModel.Tag(target));
            places.Add(GhostOrbitModel.WorldOf(target));
        }

        var statuses = model.Tab == GhostMenuTab.Places ? filter.Statuses.ToArray() : Statuses;
        var signature = string.Join("\n", tags.Concat(places).Append(string.Join(" ", statuses)).Append(filter.Count > 0 ? "clear" : string.Empty));
        if (signature != _filterSignature)
        {
            _filterSignature = signature;
            _filterKeys.RemoveAllChildren();
            _filterStates.Clear();
            foreach (var tag in tags)
            {
                AddFilter(tag, filter.Factions, tag);
            }

            foreach (var status in statuses)
            {
                AddFilter(Loc.GetString($"wg-ghost-orbit-status-{status.ToString().ToLowerInvariant()}"), filter.Statuses, status);
            }

            foreach (var place in places)
            {
                AddFilter(place, filter.Places, place);
            }

            if (filter.Count > 0)
                _filterKeys.AddChild(GhostOrbitLook.Key(Loc.GetString("wg-ghost-orbit-filters-clear"), () =>
                {
                    filter.ClearButtons();
                    Narrow();
                }));
        }

        foreach (var (key, on) in _filterStates)
        {
            key.Pressed = on();
        }
    }

    private void AddFilter<T>(string caption, HashSet<T> set, T value)
    {
        var key = GhostOrbitLook.Key(caption, () =>
        {
            if (!set.Remove(value))
                set.Add(value);
            Narrow();
        }, toggle: true);
        _filterKeys.AddChild(key);
        _filterStates.Add((key, () => set.Contains(value)));
    }

    /// <summary>The search or a filter changed: show the new list from its top.</summary>
    private void Narrow()
    {
        _settle = true;
        _dirty = true;
        _list.Unpick();
        _list.SetScrollValue(Vector2.Zero);
        _table.Unpick();
        _table.ScrollToTop();
    }

    private void MovePicked(int step)
    {
        if (TableShown)
            _table.Move(step);
        else
            _list.Move(step);
    }

    private void SetGrouping(GhostMenuGrouping grouping)
    {
        _cfg.SetCVar(WGGhostMenuCVars.Grouping, (int) grouping);
        _orbit?.Measure();
        Narrow();
    }

    private void OnSearch(string text)
    {
        if (_orbit is not { } orbit)
            return;

        orbit.Model.Filter.SetSearch(text);
        Narrow();
        if (WantsNpcs() && !orbit.Model.NpcsListed)
            _nextRefresh = _timing.RealTime + SearchPause;
    }

    private void OnSearchKey(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.TextReleaseFocus)
        {
            args.Handle();
            Close();
        }
        else if (args.Function == EngineKeyFunctions.TextHistoryPrev)
        {
            args.Handle();
            MovePicked(-1);
        }
        else if (args.Function == EngineKeyFunctions.TextHistoryNext)
        {
            args.Handle();
            MovePicked(1);
        }
    }

    /// <summary>Enter goes to the row the arrow keys are on, else to what the search most likely means.</summary>
    private void OnSearchEntered()
    {
        if (_orbit is not { } orbit)
            return;

        // With nothing in this tab, what the other one has is what was meant.
        var model = orbit.Model;
        var target = (TableShown ? _table.Picked : _list.Picked)
            ?? (model.Filter.Searching ? model.BestMatch(model.Build()) ?? model.BestMatch(model.Build(Other(model.Tab))) : null);
        if (target is not { } found)
            return;

        model.TourGroup = TableShown ? null : _list.PickedGroup;
        orbit.Orbit(found.Entity);
    }

    private void Refresh()
    {
        _orbit?.Measure();
        _settle = true;
        RequestTargets();
    }

    private void BuildContents()
    {
        var orbit = _entMan.System<GhostOrbitSystem>();
        var look = new GhostOrbitLook(_entMan);
        var search = _look == null ? string.Empty : _search.Text;
        _look = look;
        _folded = false;
        SetHeight = _dockHeight;
        _filterSignature = null;
        _groupings.Clear();
        _tabs.Clear();
        RemoveAllChildren();

        var stack = GhostOrbitLook.Down(3);
        AddChild(stack);

        _bar = new GhostOrbitBar(look, orbit) { Margin = new Thickness(6, 0), Visible = false };
        _bar.Folded += () => Fold(!_folded);
        stack.AddChild(_bar);

        var casing = new PanelContainer { PanelOverride = look.Casing, VerticalExpand = true };
        _casing = casing;
        stack.AddChild(casing);
        AddChild(new GhostOrbitClamps(look, _bar, casing));

        var column = GhostOrbitLook.Down();
        casing.AddChild(column);
        BuildPlate(look, column);
        BuildTools(look, column);
        BuildTabs(look, column);

        var readout = new PanelContainer { PanelOverride = look.Readout, VerticalExpand = true, Margin = new Thickness(2, 0) };
        column.AddChild(readout);
        _list = new GhostOrbitList(look, orbit);
        _list.Chosen += target => orbit.Orbit(target);
        _list.NpcsWanted += RequestTargets;
        readout.AddChild(_list);
        _table = new GhostOrbitTable(look, orbit) { Visible = TableShown };
        _table.Chosen += target =>
        {
            orbit.Model.TourGroup = null;
            orbit.Orbit(target);
        };
        _list.Visible = !TableShown;
        readout.AddChild(_table);

        _search.Text = search;
        orbit.Model.Filter.SetSearch(search);
    }

    /// <summary>The tabs stand on the readout, and the one in use is part of it.</summary>
    private void BuildTabs(GhostOrbitLook look, BoxContainer column)
    {
        var row = GhostOrbitLook.Across(3);
        row.Margin = new Thickness(2, 0);
        column.AddChild(row);
        foreach (var (tab, icon) in new[] { (GhostMenuTab.People, "users"), (GhostMenuTab.Places, "map-location-dot") })
        {
            var key = new GhostOrbitTabButton(look, icon) { ToolTip = Loc.GetString($"wg-ghost-orbit-tab-{tab.ToString().ToLowerInvariant()}-tooltip") };
            key.OnPressed += _ => SetTab(tab);
            _tabs[tab] = key;
            row.AddChild(key);
        }
    }

    private void BuildPlate(GhostOrbitLook look, BoxContainer column)
    {
        var plate = new PanelContainer { PanelOverride = look.Plate };
        column.AddChild(plate);
        var row = GhostOrbitLook.Across(2);
        _plate = row;
        plate.AddChild(row);

        var title = GhostOrbitLook.Fitted(look.Skin.Accent, look.Title);
        title.Text = Loc.GetString("wg-ghost-orbit-title");
        row.AddChild(title);
        _alive = GhostOrbitLook.Text(look.Skin.TextMuted, look.Mono);
        _alive.Margin = new Thickness(0, 0, 4, 0);
        row.AddChild(_alive);

        row.AddChild(look.IconKey("eye", Loc.GetString("wg-ghost-orbit-most-watched-tooltip"), () => OnGhostnadoClicked?.Invoke()));
        row.AddChild(look.IconKey("rotate", Loc.GetString("wg-ghost-orbit-refresh-tooltip"), Refresh));
        row.AddChild(look.IconKey("table", Loc.GetString("wg-ghost-orbit-wide-tooltip"), () => SetWide(!_wide)));
        _keepOpen = look.IconKey("thumbtack", Loc.GetString("wg-ghost-orbit-keep-open-tooltip"), ToggleKeepOpen);
        row.AddChild(_keepOpen);
        row.AddChild(look.IconKey("gear", Loc.GetString("wg-ghost-orbit-settings-tooltip"), ToggleSettings));

        var close = new TextureButton { VerticalAlignment = VAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        close.AddStyleClass(DefaultWindow.StyleClassWindowCloseButton);
        close.OnPressed += _ => Close();
        row.AddChild(close);

        // The logo's washed-out spectrum under the retro plate, one clean line under the futurist one.
        if (look.Worn)
            column.AddChild(new WGBrandBars { Rule = true, Alpha = 0.7f, SetHeight = 2, HorizontalExpand = true });
        else
            column.AddChild(new PanelContainer { PanelOverride = new Robust.Client.Graphics.StyleBoxFlat(look.Skin.AccentDim), SetHeight = 1 });
    }

    /// <summary>Opens the settings with what they are now, or puts them away.</summary>
    private void ToggleSettings()
    {
        if (_settings.ChildCount > 0 || _look is not { } look)
        {
            _settings.RemoveAllChildren();
            return;
        }

        _settings.AddChild(new GhostOrbitSettings(look, _cfg, () =>
        {
            _cfg.SetCVar(WGGhostMenuCVars.DockX, -1f);
            _cfg.SetCVar(WGGhostMenuCVars.DockY, -1f);
            _cfg.SaveToFile();
            _pulled = null;
            Place();
        }));
    }

    private void ToggleKeepOpen()
    {
        _cfg.SetCVar(WGGhostMenuCVars.KeepOpen, !_cfg.GetCVar(WGGhostMenuCVars.KeepOpen));
        _cfg.SaveToFile();
    }

    private void ShowKeepOpen(GhostOrbitLook look)
    {
        _keepOpen.StyleBoxOverride = _cfg.GetCVar(WGGhostMenuCVars.KeepOpen) ? look.KeyOn : look.KeyOff;
    }

    private void BuildTools(GhostOrbitLook look, BoxContainer column)
    {
        var tools = GhostOrbitLook.Down(5);
        tools.Margin = new Thickness(6);
        column.AddChild(tools);

        _search = new LineEdit { HorizontalExpand = true };
        _search.OnTextChanged += args => OnSearch(args.Text);
        _search.OnTextEntered += _ => OnSearchEntered();
        _search.OnKeyBindDown += OnSearchKey;
        tools.AddChild(_search);

        var keys = GhostOrbitLook.Wrap();
        tools.AddChild(keys);
        foreach (var grouping in new[] { GhostMenuGrouping.Hull, GhostMenuGrouping.Faction, GhostMenuGrouping.Status })
        {
            var key = GhostOrbitLook.Key(Loc.GetString($"wg-ghost-orbit-by-{grouping.ToString().ToLowerInvariant()}"), () => SetGrouping(grouping), toggle: true);
            _groupings[grouping] = key;
            keys.AddChild(key);
        }

        _hideGone = GhostOrbitLook.Key(Loc.GetString("wg-ghost-orbit-hide-gone"), () =>
        {
            if (_orbit is not { } orbit)
                return;

            orbit.Model.Filter.HideGone = !orbit.Model.Filter.HideGone;
            Narrow();
        }, toggle: true);
        keys.AddChild(_hideGone);
        _filters = GhostOrbitLook.Key(Loc.GetString("wg-ghost-orbit-filters"), () =>
        {
            _cfg.SetCVar(WGGhostMenuCVars.ShowFilters, !_cfg.GetCVar(WGGhostMenuCVars.ShowFilters));
            _dirty = true;
        }, toggle: true);
        keys.AddChild(_filters);

        _filterKeys = GhostOrbitLook.Wrap();
        tools.AddChild(_filterKeys);

        _settings = GhostOrbitLook.Down();
        tools.AddChild(_settings);
    }
}
