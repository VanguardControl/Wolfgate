using System.Numerics;
using Content.Shared._WG.Psionics.Counters;
using Content.Shared._WG.Psionics.Lab;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Deck = Content.Client._WG.CombatConsole.WGInstrumentTheme;

namespace Content.Client._WG.Psionics.Counters;

/// <summary>The collar controller's window.</summary>
[UsedImplicitly]
public sealed class WGCollarControllerBoundUserInterface(EntityUid owner, Enum key) : BoundUserInterface(owner, key)
{
    [ViewVariables]
    private WGCollarControllerWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGCollarControllerWindow>();
        _window.OnSend += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGCollarControllerState collars)
            _window?.UpdateState(collars);
    }
}

/// <summary>A housing for each linked collar: who wears it, its four settings, its lock, and a way to let it go.</summary>
public sealed class WGCollarControllerWindow : DefaultWindow
{
    public event Action<BoundUserInterfaceMessage>? OnSend;

    private readonly Label _count = new();
    private readonly Label _empty = new() { Margin = new Thickness(4, 10) };
    private readonly BoxContainer _list = Deck.Column();
    private readonly Dictionary<NetEntity, Row> _rows = new();

    public WGCollarControllerWindow()
    {
        Title = Loc.GetString("wg-collar-window-title");
        MinSize = new Vector2(460, 220);
        Deck.FitWindow(this, new Vector2(500, 380));
        Resizable = true;
        _count.FontColorOverride = Deck.Accent;
        _empty.Text = Loc.GetString("wg-collar-window-empty");
        _empty.FontColorOverride = Deck.Muted;
        _list.HorizontalExpand = true;
        var root = Deck.Column(_count, _empty, Deck.Scroll(_list));
        root.VerticalExpand = true;
        root.Margin = new Thickness(7);
        Deck.Install(root);
        Contents.AddChild(root);
    }

    public void UpdateState(WGCollarControllerState state)
    {
        _count.Text = Loc.GetString("wg-collar-window-count", ("n", state.Collars.Length), ("max", state.Max));
        _empty.Visible = state.Collars.Length == 0;

        // Housings stay as they are while the list does, so a press is never lost to the once-a-second update.
        var same = state.Collars.Length == _rows.Count;
        foreach (var entry in state.Collars)
        {
            same &= _rows.ContainsKey(entry.Collar);
        }

        if (!same)
        {
            _list.RemoveAllChildren();
            _rows.Clear();
            foreach (var entry in state.Collars)
            {
                var row = new Row(entry.Collar, message => OnSend?.Invoke(message));
                _rows[entry.Collar] = row;
                _list.AddChild(row.Housing);
            }
        }

        for (var i = 0; i < state.Collars.Length; i++)
        {
            _rows[state.Collars[i].Collar].Show(state.Collars[i], i + 1);
        }
    }

    private sealed class Row
    {
        public readonly Control Housing;
        private readonly Label _name = new() { HorizontalExpand = true, ClipText = true };
        private readonly Label _status = new();
        private readonly Dictionary<WGEsperInterferenceLevel, Button> _levels = new();
        private readonly Button _lock = new() { HorizontalExpand = true };
        private bool _locked;

        public Row(NetEntity collar, Action<BoundUserInterfaceMessage> send)
        {
            _name.FontColorOverride = Deck.Cream;
            var levels = Deck.Row();
            var group = new ButtonGroup();
            foreach (var level in Enum.GetValues<WGEsperInterferenceLevel>())
            {
                var key = WGEsperInterference.Key(level);
                var button = new Button
                {
                    Text = Loc.GetString($"wg-esper-interference-name-{key}"),
                    ToolTip = Loc.GetString($"wg-collar-tip-{key}"),
                    ToggleMode = true,
                    Group = group,
                    HorizontalExpand = true,
                };
                button.OnPressed += _ => send(new WGCollarSetLevelMessage(collar, level));
                _levels[level] = button;
                levels.AddChild(button);
            }

            _lock.OnPressed += _ => send(new WGCollarSetLockMessage(collar, !_locked));
            var unlink = new Button { Text = Loc.GetString("wg-collar-window-unlink"), HorizontalExpand = true };
            unlink.OnPressed += _ => send(new WGCollarUnlinkMessage(collar));

            var body = Deck.Column(Deck.Row(_name, _status), levels, Deck.Row(_lock, unlink));
            body.HorizontalExpand = true;
            var housing = new Content.Client._WG.CombatConsole.WGInstrumentPanel(10) { HorizontalExpand = true };
            housing.AddChild(body);
            Housing = housing;
        }

        public void Show(WGCollarEntry entry, int number)
        {
            _locked = entry.Locked;
            _name.Text = entry.Wearer ?? Loc.GetString("wg-collar-window-number", ("n", number));
            _status.Text = Loc.GetString(!entry.InRange ? "wg-collar-window-far"
                : entry.Wearer == null ? "wg-collar-window-unworn"
                : entry.Locked ? "wg-collar-window-locked" : "wg-collar-window-unlocked");
            _status.FontColorOverride = !entry.InRange ? Deck.Red : entry.Wearer == null ? Deck.Muted : entry.Locked ? Deck.Green : Deck.Accent;
            foreach (var (level, button) in _levels)
            {
                button.Pressed = entry.InRange && level == entry.Level;
                button.Disabled = !entry.InRange;
            }

            _lock.Text = Loc.GetString(entry.Locked ? "wg-collar-verb-unlock" : "wg-collar-verb-lock");
            _lock.Disabled = !entry.InRange;
        }
    }
}
