using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Eui;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Reflection;
using Robust.Shared.Utility;

namespace Content.Client._WG.PlayerPanel;

/// <summary>
/// The Player Panel's window: the player list on the left; the header, the tabs and the open tab's sections on the
/// right; the result of the last action at the bottom. It knows no section by name.
/// </summary>
public sealed partial class WGPlayerPanelWindow : FancyWindow
{
    [Dependency] private IClipboardManager _clipboard = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IDynamicTypeFactory _factory = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IReflectionManager _reflection = default!;

    private const float TabWidth = 150;

    private readonly WGPlayerPanelClientSystem _memory;
    private readonly Dictionary<string, Holder> _sections = new();
    private readonly Dictionary<string, Button> _tabButtons = new();

    private readonly BoxContainer _subject;
    private readonly Label _nobody;
    private readonly SpriteView _picture;
    private readonly Label _noPicture;
    private readonly Label _name;
    private readonly Label _username;
    private readonly Label _open;
    private readonly Button _pin;
    private readonly BoxContainer _header;
    private readonly BoxContainer _tabs;
    private readonly ScrollContainer _scroll;
    private readonly BoxContainer _page;
    private readonly RichTextLabel _result;

    /// <summary>The client halves by id, made when the first section is shown.</summary>
    private Dictionary<string, WGPlayerPanelSectionControl>? _controls;
    private WGPlayerPanelView? _view;

    /// <summary>Raised with a message for the server.</summary>
    public event Action<EuiMessageBase>? OnMessage;

    /// <summary>The player list.</summary>
    public readonly WGPlayerPanelList Players;

    /// <summary>The id of the open tab.</summary>
    public string Tab { get; private set; } = WGPlayerPanelIds.Overview;

    /// <summary>The ids of the tabs shown, in order, for tests.</summary>
    public IEnumerable<string> TabIds => _view?.Sections.Where(IsTab).Select(section => section.Id) ?? Enumerable.Empty<string>();

    /// <summary>The result line's text, for tests.</summary>
    public string Result { get; private set; } = string.Empty;

    public WGPlayerPanelWindow()
    {
        IoCManager.InjectDependencies(this);
        _memory = _entMan.System<WGPlayerPanelClientSystem>();
        Title = Loc.GetString("wg-player-panel-title");
        MinSize = new Vector2(760, 440);
        SetSize = new Vector2(1060, 700);

        Players = new WGPlayerPanelList(_memory);
        Players.OnPicked += user => OnMessage?.Invoke(new WGPlayerPanelSelectMessage(user));

        _picture = new SpriteView
        {
            OverrideDirection = Direction.South,
            Scale = new Vector2(2.5f, 2.5f),
            Stretch = SpriteView.StretchMode.Fit,
            SetSize = new Vector2(96, 104),
        };
        _noPicture = new Label
        {
            Text = Loc.GetString("wg-player-panel-no-picture"),
            StyleClasses = { StyleBase.StyleClassLabelSubText },
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        var frame = new PanelContainer { StyleClasses = { "BackgroundDark" }, SetSize = new Vector2(100, 108), VerticalAlignment = VAlignment.Top };
        frame.AddChild(_picture);
        frame.AddChild(_noPicture);

        _name = new Label { StyleClasses = { StyleBase.StyleClassLabelHeading } };
        _username = new Label { StyleClasses = { StyleBase.StyleClassLabelSubText } };
        _open = new Label { StyleClasses = { StyleBase.StyleClassLabelSubText }, HorizontalExpand = true, Align = Label.AlignMode.Right, ClipText = true };
        var copy = SmallButton("copy", "wg-player-panel-copy", () =>
        {
            if (_view != null)
                _clipboard.SetText(_view.Username);
        });
        _pin = SmallButton("thumbtack", "wg-player-panel-pin", () =>
        {
            if (_view == null)
                return;

            _memory.TogglePin(_view.User);
            ShowPin();
            Players.Arrange();
        });
        var names = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6, HorizontalExpand = true };
        names.AddChild(_name);
        names.AddChild(_username);
        names.AddChild(copy);
        names.AddChild(_pin);
        names.AddChild(_open);

        _header = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4, HorizontalExpand = true };
        var headerLines = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4, HorizontalExpand = true };
        headerLines.AddChild(names);
        headerLines.AddChild(_header);
        var header = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        header.AddChild(frame);
        header.AddChild(headerLines);

        _tabs = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2, HorizontalExpand = true };
        var tabScroll = new ScrollContainer { HScrollEnabled = false, SetWidth = TabWidth, VerticalExpand = true };
        tabScroll.AddChild(_tabs);
        _page = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8, HorizontalExpand = true, Margin = new Thickness(8, 4) };
        _scroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        _scroll.AddChild(_page);
        var body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6, VerticalExpand = true };
        body.AddChild(tabScroll);
        body.AddChild(_scroll);

        _result = new RichTextLabel { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
        var refresh = SmallButton("rotate", "wg-player-panel-refresh", () => OnMessage?.Invoke(new WGPlayerPanelTabMessage(Tab)));
        var bottom = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        bottom.AddChild(_result);
        bottom.AddChild(refresh);

        _subject = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, HorizontalExpand = true, VerticalExpand = true, Visible = false };
        _subject.AddChild(header);
        _subject.AddChild(new PanelContainer { StyleClasses = { StyleBase.ClassLowDivider } });
        _subject.AddChild(body);
        _nobody = new Label
        {
            Text = Loc.GetString("wg-player-panel-nobody"),
            StyleClasses = { StyleBase.StyleClassLabelSubText },
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            VerticalExpand = true,
        };

        var right = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, HorizontalExpand = true };
        right.AddChild(_subject);
        right.AddChild(_nobody);
        right.AddChild(new PanelContainer { StyleClasses = { StyleBase.ClassLowDivider } });
        right.AddChild(bottom);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8, Margin = new Thickness(8, 6) };
        root.AddChild(Players);
        root.AddChild(right);
        ContentsContainer.AddChild(root);
        SetResult(true, Loc.GetString("wg-player-panel-ready"));
    }

    private static bool IsTab(WGPlayerPanelSectionInfo section) => WGPlayerPanelIds.IsTab(section.Id, section.Tab);

    /// <summary>Every client half there is, by reflection. Also how a test finds a section without one.</summary>
    public static IEnumerable<Type> FindControls(IReflectionManager reflection)
    {
        return reflection.GetAllChildren<WGPlayerPanelSectionControl>();
    }

    /// <summary>Shows whom the panel is open on, and the sections the viewer may see there.</summary>
    public void SetView(WGPlayerPanelView view)
    {
        var other = _view == null || _view.User != view.User || _view.Slot != view.Slot;
        _view = view;
        if (other)
        {
            foreach (var holder in _sections.Values)
            {
                holder.Clear();
            }

            _memory.Opened(view.User);
            Players.Select(view.User);
            SetResult(true, string.Empty);
        }

        _subject.Visible = true;
        _nobody.Visible = false;
        _name.Text = view.Character.Length > 0 ? view.Character : view.Username;
        _username.Text = view.Username;
        _open.Text = Loc.GetString(view.Slot != null ? "wg-player-panel-open-saved"
            : view.Body == null ? "wg-player-panel-open-none"
            : view.Connected ? "wg-player-panel-open-round"
            : "wg-player-panel-open-left");
        ShowPin();

        // The server sends this body from wherever it is; the picture appears once it has arrived.
        if (view.Body is { } body)
            _picture.SetEntity(body);
        else
            _picture.SetEntity((EntityUid?) null);

        _picture.Visible = view.Body != null;
        _noPicture.Visible = view.Body == null;

        BuildTabs(view);
        foreach (var info in view.Sections)
        {
            Hold(info).SetView(view, info);
        }

        Lay(_header, view.Sections.Where(section => section.Tab == WGPlayerPanelIds.Header));
        Lay(_page, view.Sections.Where(section => section.Tab == Tab));
    }

    /// <summary>Gives a section what the server sent for it.</summary>
    public void SetSection(WGPlayerPanelSectionMessage message)
    {
        // Sent for a player who isn't open any more.
        if (_view == null || message.User != _view.User || message.Slot != _view.Slot)
            return;

        if (_sections.TryGetValue(message.Section, out var holder))
            holder.SetData(message.Data);
    }

    /// <summary>Shows how an action went.</summary>
    public void SetResult(bool done, string text)
    {
        Result = text;
        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        _result.SetMessage(FormattedMessage.FromUnformatted(text), done ? skin.Text : skin.Danger);
    }

    /// <summary>Shows a tab and asks the server for it.</summary>
    public void OpenTab(string tab)
    {
        if (_view == null || !_view.Sections.Any(section => IsTab(section) && section.Id == tab))
            return;

        if (Tab != tab)
        {
            Tab = tab;
            _scroll.SetScrollValue(Vector2.Zero);
            Lay(_page, _view.Sections.Where(section => section.Tab == tab));
        }

        foreach (var (id, button) in _tabButtons)
        {
            button.Pressed = id == tab;
        }

        OnMessage?.Invoke(new WGPlayerPanelTabMessage(tab));
    }

    /// <summary>The panel was asked for again: comes to the front, on a tab if one is named.</summary>
    public void BringTab(string tab)
    {
        MoveToFront();
        if (tab.Length == 0 || tab == Tab)
            return;

        // The view that follows lays the tab out; the server is sending it already.
        Tab = tab;
        _scroll.SetScrollValue(Vector2.Zero);
    }

    private void BuildTabs(WGPlayerPanelView view)
    {
        var tabs = view.Sections.Where(IsTab).ToList();
        if (tabs.Count > 0 && tabs.All(tab => tab.Id != Tab))
        {
            // The open tab is one the viewer can't see here, such as after losing a flag.
            Tab = tabs[0].Id;
            OnMessage?.Invoke(new WGPlayerPanelTabMessage(Tab));
        }

        if (!tabs.Select(tab => tab.Id).SequenceEqual(_tabButtons.Keys))
        {
            _tabs.RemoveAllChildren();
            _tabButtons.Clear();
            foreach (var tab in tabs)
            {
                var id = tab.Id;
                var button = new Button
                {
                    Text = Loc.GetString(tab.Name),
                    TextAlign = Label.AlignMode.Left,
                    ClipText = true,
                    HorizontalExpand = true,
                };
                button.AddStyleClass(StyleBase.ButtonSquare);
                WGPlayerPanelSectionControl.AddIcon(button, tab.Icon);
                button.OnPressed += _ => OpenTab(id);
                _tabButtons[id] = button;
                _tabs.AddChild(button);
            }
        }

        foreach (var (id, button) in _tabButtons)
        {
            button.Pressed = id == Tab;
        }
    }

    /// <summary>Puts the sections of a tab into a box, leaving it alone when they are in it already.</summary>
    private void Lay(BoxContainer box, IEnumerable<WGPlayerPanelSectionInfo> sections)
    {
        var holders = sections.Select(section => (Control) Hold(section)).ToList();
        if (box.Children.SequenceEqual(holders))
            return;

        box.RemoveAllChildren();
        foreach (var holder in holders)
        {
            box.AddChild(holder);
        }
    }

    private Holder Hold(WGPlayerPanelSectionInfo info)
    {
        if (_sections.TryGetValue(info.Id, out var holder))
            return holder;

        if (_controls == null)
        {
            _controls = new Dictionary<string, WGPlayerPanelSectionControl>();
            foreach (var type in FindControls(_reflection))
            {
                var found = (WGPlayerPanelSectionControl) _factory.CreateInstance(type);
                _controls[found.Id] = found;
            }
        }

        var control = _controls.GetValueOrDefault(info.Id);
        if (control == null)
            _log.GetSawmill("wg.player_panel").Error($"The Player Panel section {info.Id} has no control on the client.");

        return Register(info.Id, control);
    }

    /// <summary>
    /// Uses this control for a section. Those in the game's own assemblies are found by themselves; this is for a test,
    /// whose classes aren't looked through.
    /// </summary>
    public void Register(WGPlayerPanelSectionControl control)
    {
        Register(control.Id, control);
    }

    private Holder Register(string id, WGPlayerPanelSectionControl? control)
    {
        if (control != null)
        {
            control.OnMessage += message => OnMessage?.Invoke(message);
            control.OnTab += OpenTab;
        }

        var holder = new Holder(control);
        _sections[id] = holder;
        return holder;
    }

    private void ShowPin()
    {
        if (_view == null)
            return;

        var pinned = _memory.IsPinned(_view.User);
        _pin.Pressed = pinned;
        _pin.ToolTip = Loc.GetString(pinned ? "wg-player-panel-unpin" : "wg-player-panel-pin");
    }

    private static Button SmallButton(string icon, string toolTip, Action pressed)
    {
        var button = new Button { ToolTip = Loc.GetString(toolTip), VerticalAlignment = VAlignment.Center };
        button.AddStyleClass(StyleBase.ButtonSquare);
        WGFontAwesome.SetIcon(button.Label, icon, 11);
        button.OnPressed += _ => pressed();
        return button;
    }

    /// <summary>
    /// A section's place in a tab. It shows the control once there is something for the player that is open, and what
    /// is missing when the section doesn't fit them.
    /// </summary>
    private sealed class Holder : BoxContainer
    {
        private readonly WGPlayerPanelSectionControl? _control;
        private readonly Label _note = new() { StyleClasses = { StyleBase.StyleClassLabelSubText } };
        private LocId? _blocked;
        private bool _arrived;

        public Holder(WGPlayerPanelSectionControl? control)
        {
            Orientation = LayoutOrientation.Vertical;
            HorizontalExpand = true;
            _control = control;
            AddChild(_note);
            if (control != null)
                AddChild(control);

            Look();
        }

        public void SetView(WGPlayerPanelView view, WGPlayerPanelSectionInfo info)
        {
            _blocked = info.Blocked;
            _control?.SetView(view, info);
            Look();
        }

        public void SetData(WGPlayerPanelData? data)
        {
            _arrived = true;
            if (data != null)
                _control?.SetData(data);

            Look();
        }

        /// <summary>Forgets what it showed, which was somebody else's.</summary>
        public void Clear()
        {
            _arrived = false;
            Look();
        }

        private void Look()
        {
            var ready = _arrived && _blocked == null && _control != null;
            if (_control != null)
                _control.Visible = ready;

            _note.Visible = !ready;
            _note.Text = Loc.GetString(_blocked ?? "wg-player-panel-loading");
        }
    }
}
